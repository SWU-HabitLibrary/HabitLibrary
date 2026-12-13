using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class ExplorationDailyLimitTests
    {
        private GameObject host;
        private object manager;
        private object character;
        private JSONManager storage;
        private FailingWriter writer;
        private string directory;
        private ScriptableObject endingObject;

        [Test]
        public void EnergyGrantOverflow_DoesNotConsumeGrantIdOrChangeBalance()
        {
            Set(character, "explorationEnergy", int.MaxValue - 1);
            Assert.That(Call(manager, "TryGrantExplorationEnergy", 3, "overflow-grant", 1), Is.False);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(int.MaxValue - 1));
            Assert.That(((IList)Get(character, "processedEnergyGrantIds")).Contains("overflow-grant"), Is.False);
            Assert.That(Call(manager, "TryGrantExplorationEnergy", 1, "overflow-grant", 1), Is.True);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(int.MaxValue));
            Assert.That(Call(manager, "TryGrantExplorationEnergy", 1, "overflow-grant", 1), Is.True);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(int.MaxValue));
        }

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryDailyLimitTests", Guid.NewGuid().ToString("N"));
            writer = new FailingWriter();
            storage = new JSONManager(directory, writer);
            character = New("Character");
            Set(character, "id", 1);
            host = new GameObject("Daily exploration tests");
            host.SetActive(false);
            manager = host.AddComponent(RuntimeType("GameManager"));
            RuntimeType("GameManager").GetProperty("Instance").SetValue(null, manager);
            Set(manager, "jsonManager", storage);
            Set(manager, "curCharacter", character);
            IList characters = NewList("Character");
            characters.Add(character);
            manager.GetType().GetProperty("CharacterDatas").SetValue(manager, characters);
            manager.GetType().GetProperty("CombatItemDatas").SetValue(manager, NewList("ItemData"));
            manager.GetType().GetProperty("EndingDatas").SetValue(manager, NewList("ItemData"));
            Set(character, "lastEnergyRefreshDayKey", Today());
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (endingObject != null) UnityEngine.Object.DestroyImmediate(endingObject);
            RuntimeType("GameManager").GetProperty("Instance").SetValue(null, null);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void OverflowEnergy_AllowsSixRunsButSeventhKeepsRemainingEnergy()
        {
            Set(character, "explorationEnergy", 10);
            for (int i = 0; i < 6; i++) Assert.That(Consume(out _), Is.True);
            Assert.That(Consume(out string message), Is.False);
            StringAssert.Contains("6회", message);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(4));
            Assert.That(Call(manager, "GetRemainingDailyExplorations"), Is.Zero);
            Assert.That(Call(manager, "GetExplorationEnergyDisplay"), Is.EqualTo("4/3"));

            object persisted = LoadData("PlayerProgress", "PlayerProgress");
            Assert.That(Get(persisted, "explorationsToday"), Is.EqualTo(6));
        }

        [Test]
        public void CreatingNewCharacter_DoesNotBypassGlobalDailyLimit()
        {
            Set(character, "explorationEnergy", 6);
            for (int i = 0; i < 6; i++) Assert.That(Consume(out _), Is.True);
            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 10), Is.True);
            Assert.That(Consume(out _), Is.False);
            Assert.That(Get(Get(manager, "curCharacter"), "explorationEnergy"), Is.Zero);
            Assert.That(Call(manager, "GetRemainingDailyExplorations"), Is.Zero);
        }

        [Test]
        public void FailedJournal_RestoresEnergyAndDailyCounter_RetryConsumesOnce()
        {
            Set(character, "explorationEnergy", 3);
            writer.FailedName = "__pending_transaction.json";
            Assert.That(Consume(out _), Is.False);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(3));
            Assert.That(Call(manager, "GetRemainingDailyExplorations"), Is.EqualTo(6));
            writer.FailedName = null;
            Assert.That(Consume(out _), Is.True);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(2));
            Assert.That(Call(manager, "GetRemainingDailyExplorations"), Is.EqualTo(5));
        }

        [Test]
        public void NewGeneration_InheritsSurplusAndDelayedPurchase_WithStableOriginalTransactionOwner()
        {
            Set(character, "explorationEnergy", 5);
            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 10), Is.True);
            object next = Get(manager, "curCharacter");
            Assert.That(Get(next, "explorationEnergy"), Is.EqualTo(5));
            Assert.That(Get(character, "explorationEnergy"), Is.Zero);
            Assert.That(Call(manager, "TryGrantExplorationEnergy", 3, "delayed-purchase", 1), Is.True);
            Assert.That(Call(manager, "TryGrantExplorationEnergy", 3, "delayed-purchase", 2), Is.True);
            Assert.That(Get(next, "explorationEnergy"), Is.EqualTo(8));
            Assert.That(((IList)Get(character, "processedEnergyGrantIds")).Count, Is.EqualTo(1));
            Assert.That(Call(manager, "GetExplorationEnergyDisplay"), Is.EqualTo("8/3"));
        }

        [Test]
        public void NewGenerationSaveFailure_PreservesSurplusAndNoSuccessor_ThenTransfersOnce()
        {
            Set(character, "explorationEnergy", 5);
            writer.FailedName = "__pending_transaction.json";
            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 10), Is.False);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(5));
            Assert.That(Get(character, "energySuccessorId"), Is.Zero);
            writer.FailedName = null;
            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 10), Is.True);
            Assert.That(Get(Get(manager, "curCharacter"), "explorationEnergy"), Is.EqualTo(5));
            Assert.That(Get(character, "explorationEnergy"), Is.Zero);
        }

        [TestCase(1, 3)]
        [TestCase(5, 5)]
        public void NextDay_RefillsOnlyToThreeAndResetsSixRunAllowance(int remainingEnergy, int expected)
        {
            Set(character, "explorationEnergy", remainingEnergy);
            Set(character, "lastEnergyRefreshDayKey", "20000101");
            object progress = manager.GetType().GetProperty("Progress").GetValue(manager);
            Set(progress, "explorationDayKey", "20000101");
            Set(progress, "explorationsToday", 6);
            Assert.That(Call(manager, "RefreshDailyEnergy"), Is.True);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(expected));
            Assert.That(Call(manager, "GetRemainingDailyExplorations"), Is.EqualTo(6));
            Assert.That(Call(manager, "RefreshDailyEnergy"), Is.False);
        }

        [Test]
        public void Companion_FreezesGrowthAndRejectsExplorationRewards()
        {
            Set(character, "endingAchieved", true);
            Set(character, "lifeMode", Enum.Parse(RuntimeType("CharacterLifeMode"), "Companion"));
            Set(character, "growthDays", 30);
            ((IList)Get(character, "successfulTodoDayKeys")).Add("20000101");
            object growth = host.AddComponent(RuntimeType("GrowUp"));
            Call(growth, "ProcessElapsedGrowth");
            Assert.That(Get(character, "growthDays"), Is.EqualTo(30));
            Assert.That(Get(character, "careerEndingId"), Is.Zero);
            Assert.That(((IList)Get(character, "processedActivityDayKeys")).Count, Is.Zero);
            Assert.That(Consume(out _), Is.False);
            object definition = New("ExplorationEventDefinition");
            Set(definition, "id", "companion_event");
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "statName", "hp");
            Set(choice, "statAmount", 5);
            object[] args = { definition, choice, "companion_reward", null };
            Assert.That(Call(manager, "ApplyExplorationChoice", args), Is.False);
            Assert.That(((IList)Get(character, "processedExplorationRewardIds")).Count, Is.Zero);
        }

        [Test]
        public void ThirtyCompletedActivityDays_WithCalendarGaps_EndAndContinueOrRestartWithoutLosingTodos()
        {
            IList history = NewList("Schedule");
            DateTime today = (DateTime)RuntimeType("GameDay").GetMethod("GetDate").Invoke(null, new object[] { DateTime.Now });
            for (int i = 0; i < 30; i++)
            {
                string day = today.AddDays(-60 + i * 2).ToString("yyyyMMdd");
                object row = New("Schedule");
                Set(row, "id", (long)(i + 1));
                Set(row, "date", day);
                Set(row, "rewardOwnerId", 1);
                Set(row, "progressType", Enum.Parse(RuntimeType("ProgressType"), "Successful"));
                Set(row, "rewardStats", new List<string> { "hp", "swordsmanship" });
                history.Add(row);
                ((IList)Get(character, "successfulTodoDayKeys")).Add(day);
            }
            SaveList("Schedule", "ScheduleLog", history);
            IList todos = NewList("Schedule");
            object todo = New("Schedule");
            Set(todo, "id", 77L);
            Set(todo, "content", "내일 산책");
            todos.Add(todo);
            SaveList("Schedule", "Schedule", todos);
            endingObject = ScriptableObject.CreateInstance(RuntimeType("EndingObject"));
            object career = New("Ending");
            Set(career, "id", 5001);
            Set(career, "category", "Career");
            Set(career, "primaryStat", "swordsmanship");
            Set(career, "minPrimaryGrowth", 20);
            Set(career, "minimumActivityDays", 30);
            ((IList)Get(endingObject, "dataList")).Add(career);
            Set(manager, "endingObject", endingObject);
            object growth = host.AddComponent(RuntimeType("GrowUp"));

            Call(growth, "ProcessElapsedGrowth");
            Call(growth, "ProcessElapsedGrowth");

            Assert.That(Get(character, "growthDays"), Is.EqualTo(30));
            Assert.That(Get(character, "endingAchieved"), Is.True);
            Assert.That(Get(character, "careerEndingId"), Is.EqualTo(5001));
            Assert.That(((IList)Get(character, "dailyRewardReceipts")).Count, Is.EqualTo(30));
            Assert.That(Call(manager, "TryContinueWithCurrentCharacter"), Is.True);
            Call(growth, "ProcessElapsedGrowth");
            Assert.That(Get(character, "growthDays"), Is.EqualTo(30));
            Assert.That(Call(manager, "TryCreateCharacter", "새 친구", "소녀", 10), Is.True);
            object next = Get(manager, "curCharacter");
            Assert.That(Get(next, "growthDays"), Is.Zero);
            Assert.That(((IList)Get(next, "dailyRewardReceipts")).Count, Is.Zero);
            Assert.That(LoadList("Schedule", "ScheduleLog").Count, Is.EqualTo(30));
            Assert.That(LoadList("Schedule", "Schedule").Count, Is.EqualTo(1));
        }

        private bool Consume(out string message)
        {
            object[] args = { null };
            bool result = (bool)Call(manager, "TryConsumeExplorationEnergy", args);
            message = (string)args[0];
            return result;
        }
        private static string Today() => (string)RuntimeType("GameDay").GetMethod("GetKey").Invoke(null, new object[] { DateTime.Now });
        private void SaveList(string type, string name, IList list) => Assert.That(typeof(JSONManager).GetMethod("SaveDataList")
            .MakeGenericMethod(RuntimeType(type)).Invoke(storage, new object[] { name, list }), Is.True);
        private IList LoadList(string type, string name) => (IList)typeof(JSONManager).GetMethod("LoadDataList")
            .MakeGenericMethod(RuntimeType(type)).Invoke(storage, new object[] { name });
        private object LoadData(string type, string name) => typeof(JSONManager).GetMethod("LoadData")
            .MakeGenericMethod(RuntimeType(type)).Invoke(storage, new object[] { name });
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object New(string name) => Activator.CreateInstance(RuntimeType(name));
        private static IList NewList(string name) => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType(name)));
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static object Call(object target, string name, params object[] args)
        {
            foreach (MethodInfo method in target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (method.Name == name && method.GetParameters().Length == args.Length) return method.Invoke(target, args);
            throw new MissingMethodException(target.GetType().Name, name);
        }
        private sealed class FailingWriter : IJsonFileWriter
        {
            public string FailedName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json) => Path.GetFileName(path) != FailedName && actual.Write(path, json);
        }
    }
}
