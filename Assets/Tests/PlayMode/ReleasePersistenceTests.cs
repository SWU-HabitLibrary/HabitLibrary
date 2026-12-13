using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.PlayMode
{
    // Runtime scripts remain in Assembly-CSharp. Reflection avoids moving the whole
    // game into a new assembly just to test these existing public entry points.
    public sealed class ReleasePersistenceTests
    {
        private GameObject host;
        private object manager;
        private object character;
        private Type characterType;
        private Type managerType;
        private string directory;
        private FailingWriter writer;
        private JSONManager storage;
        private ScriptableObject endingObject;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryTests", Guid.NewGuid().ToString("N"));
            writer = new FailingWriter();
            storage = new JSONManager(directory, writer);
            characterType = Type.GetType("Character, Assembly-CSharp", true);
            managerType = Type.GetType("GameManager, Assembly-CSharp", true);
            character = Activator.CreateInstance(characterType);
            Set(character, "id", 1);
            Set(character, "gold", 0);
            host = new GameObject("Persistence integration tests");
            host.SetActive(false); // Do not run scene initialization or use player save paths.
            manager = host.AddComponent(managerType);
            managerType.GetProperty("Instance").SetValue(null, manager);
            Set(manager, "jsonManager", storage);
            Set(manager, "curCharacter", character);
            IList characters = NewList(characterType);
            characters.Add(character);
            managerType.GetProperty("CharacterDatas").SetValue(manager, characters);
            Type itemType = Type.GetType("ItemData, Assembly-CSharp", true);
            managerType.GetProperty("CombatItemDatas").SetValue(manager, NewList(itemType));
            managerType.GetProperty("EndingDatas").SetValue(manager, NewList(itemType));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (endingObject != null) UnityEngine.Object.DestroyImmediate(endingObject);
            managerType.GetProperty("Instance").SetValue(null, null);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void GrowthSaveFailure_RestoresAgeDayAndEndingState_ThenRetriesOnce()
        {
            Set(character, "growthDays", 29);
            Set(character, "age", 19);
            Set(character, "month", 2);
            ((IList)Get(character, "successfulTodoDayKeys")).Add(DateTime.Now.AddDays(-2).ToString("yyyyMMdd"));
            object growth = host.AddComponent(Type.GetType("GrowUp, Assembly-CSharp", true));
            writer.FailedName = "Character.json";

            Call(growth, "ProcessElapsedGrowth");
            Assert.That(Get(character, "growthDays"), Is.EqualTo(29));
            Assert.That(Get(character, "age"), Is.EqualTo(19));
            Assert.That(Get(character, "month"), Is.EqualTo(2));
            Assert.That(Get(character, "endingAchieved"), Is.False);
            Assert.That(((IList)Get(character, "processedActivityDayKeys")).Count, Is.Zero);
            Assert.That(managerType.GetProperty("LastEndingId").GetValue(manager), Is.Zero);

            writer.FailedName = null;
            Call(growth, "ProcessElapsedGrowth");
            Call(growth, "ProcessElapsedGrowth");
            Assert.That(Get(character, "growthDays"), Is.EqualTo(30));
            Assert.That(Get(character, "age"), Is.EqualTo(20));
            Assert.That(((IList)Get(character, "processedActivityDayKeys")).Count, Is.EqualTo(1));
            Assert.That(Get(character, "careerEndingId"), Is.EqualTo(5000));
        }

        [Test]
        public void EndingJournalFailure_RollsBackIdsAndCollection_AndDoesNotSetLastEnding()
        {
            writer.FailedName = "__pending_transaction.json";
            Assert.That(Call(manager, "TryCommitEndings", 5001, 6001, 0), Is.False);
            Assert.That(Get(character, "careerEndingId"), Is.Zero);
            Assert.That(Get(character, "romanceEndingId"), Is.Zero);
            Assert.That(((IList)managerType.GetProperty("EndingDatas").GetValue(manager)).Count, Is.Zero);
            Assert.That(managerType.GetProperty("LastEndingId").GetValue(manager), Is.Zero);
            writer.FailedName = null;
            Assert.That(Call(manager, "TryCommitEndings", 5001, 6001, 0), Is.True);
            Assert.That(Get(character, "romanceEndingId"), Is.EqualTo(6001));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplorationDuplicateId_AppliesItemStatsAndAffinityOnlyOnce(bool interruptFiles)
        {
            object definition = New("ExplorationEventDefinition");
            Set(definition, "id", "test_repeatable");
            Set(definition, "repeatable", true);
            Set(definition, "npcId", "test_npc");
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "id", "help");
            Set(choice, "statName", "magic");
            Set(choice, "statAmount", 2);
            Set(choice, "goldAmount", 5);
            Set(choice, "affinityAmount", 2);
            Set(choice, "itemId", 100);
            Set(choice, "itemAmount", 1);
            if (interruptFiles) writer.FailedName = "CombatItem.json";

            Assert.That(ApplyChoice(definition, choice, "reward-1"), Is.True);
            Assert.That(ApplyChoice(definition, choice, "reward-1"), Is.True);
            Assert.That(Get(character, "magic"), Is.EqualTo(12));
            Assert.That(Get(character, "gold"), Is.EqualTo(5));
            Assert.That(Get(character, "explorationEventsCompleted"), Is.EqualTo(1));
            Assert.That(Call(character, "GetCareerStatGrowth", "magic"), Is.Zero);
            IList items = (IList)managerType.GetProperty("CombatItemDatas").GetValue(manager);
            Assert.That(Get(items[0], "count"), Is.EqualTo(1));
            IList relationships = (IList)Get(character, "npcRelationships");
            Assert.That(Get(relationships[0], "affinity"), Is.EqualTo(2));

            JSONManager restarted = new JSONManager(directory);
            object loaded = LoadList(restarted, characterType, "Character")[0];
            Set(manager, "curCharacter", loaded);
            character = loaded;
            managerType.GetProperty("CharacterDatas").SetValue(manager, LoadList(restarted, characterType, "Character"));
            Assert.That(ApplyChoice(definition, choice, "reward-1"), Is.True);
            Assert.That(Get(character, "magic"), Is.EqualTo(12));
            Assert.That(Get(LoadList(restarted, Type.GetType("ItemData, Assembly-CSharp", true), "CombatItem")[0], "count"), Is.EqualTo(1));
        }

        [Test]
        public void ExplorationJournalFailure_RollsBackAllRewardsAndCanRetry()
        {
            object definition = New("ExplorationEventDefinition");
            Set(definition, "id", "one_time");
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "statName", "magic");
            Set(choice, "statAmount", 2);
            Set(choice, "itemId", 100);
            Set(choice, "itemAmount", 1);
            writer.FailedName = "__pending_transaction.json";
            Assert.That(ApplyChoice(definition, choice, "reward-2"), Is.False);
            Assert.That(Get(character, "magic"), Is.EqualTo(10));
            Assert.That(((IList)Get(character, "explorationStatGrowth")).Count, Is.Zero);
            Assert.That(((IList)Get(character, "processedExplorationRewardIds")).Count, Is.Zero);
            Assert.That(((IList)managerType.GetProperty("CombatItemDatas").GetValue(manager)).Count, Is.Zero);
            writer.FailedName = null;
            Assert.That(ApplyChoice(definition, choice, "reward-2"), Is.True);
            Assert.That(ApplyChoice(definition, choice, "other-occurrence"), Is.False);
        }

        [Test]
        public void LegacyGrowth_IsPreservedOnce_AndNewExplorationDoesNotChangeCareerGrowth()
        {
            Call(character, "SetStatGrowth", "magic", 8);
            Set(character, "statSchemaVersion", 5);
            Call(character, "EnsureValidRuntimeData");
            Call(character, "EnsureValidRuntimeData");
            Call(character, "AddExplorationGrowth", "magic", 3);
            Assert.That(Call(character, "GetCareerStatGrowth", "magic"), Is.EqualTo(8));
            Assert.That(Call(character, "GetStatGrowth", "magic"), Is.EqualTo(11));
        }

        [Test]
        public void TodoGrowth_CountsTowardCareer_WhileExplorationRemainsSeparate()
        {
            object[] args = { 111L, "magic", 2, "20260930", 0, 0 };
            Assert.That(FindMethod(managerType, "ApplyScheduleReward", 6).Invoke(manager, args), Is.True);
            Call(character, "AddExplorationGrowth", "magic", 3);
            Assert.That(Call(character, "GetCareerStatGrowth", "magic"), Is.EqualTo(2));
            Assert.That(Call(character, "GetStatGrowth", "magic"), Is.EqualTo(5));
            Assert.That(Get(character, "totalCompletedTodos"), Is.EqualTo(1));
        }

        [Test]
        public void FinalActivityDay_AppliesDueTodoRewardBeforeSelectingCareer()
        {
            string day = DateTime.Now.AddDays(-2).ToString("yyyyMMdd");
            Set(character, "growthDays", 29);
            ((IList)Get(character, "successfulTodoDayKeys")).Add(day);
            object schedule = New("Schedule");
            Set(schedule, "id", 222L);
            Set(schedule, "date", day);
            Set(schedule, "progressType", Enum.Parse(Type.GetType("ProgressType, Assembly-CSharp", true), "Successful"));
            Set(schedule, "rewardAmount", 2);
            Set(schedule, "rewardStat", "magic");
            Set(schedule, "rewardAvailableUtcTicks", DateTime.UtcNow.AddMinutes(-1).Ticks);
            Type scheduleType = schedule.GetType();
            IList history = NewList(scheduleType);
            history.Add(schedule);
            JsonSaveEntry entry = (JsonSaveEntry)typeof(JsonSaveEntry).GetMethod("List")
                .MakeGenericMethod(scheduleType).Invoke(null, new object[] { "ScheduleLog", history });
            Assert.That(storage.SaveBatch(entry), Is.True);

            object ending = New("Ending");
            Set(ending, "id", 5002);
            Set(ending, "primaryStat", "magic");
            Set(ending, "minPrimaryGrowth", 1);
            Set(ending, "minimumCompletedTodos", 1);
            Set(ending, "priority", 10);
            endingObject = ScriptableObject.CreateInstance(Type.GetType("EndingObject, Assembly-CSharp", true));
            ((IList)Get(endingObject, "dataList")).Add(ending);
            Set(manager, "endingObject", endingObject);

            object growth = host.AddComponent(Type.GetType("GrowUp, Assembly-CSharp", true));
            Call(growth, "ProcessElapsedGrowth");
            Assert.That(Get(character, "growthDays"), Is.EqualTo(30));
            Assert.That(Get(character, "careerEndingId"), Is.EqualTo(5002));
            Assert.That(Call(character, "GetCareerStatGrowth", "magic"), Is.EqualTo(1));
            Assert.That(Get(LoadList(storage, scheduleType, "ScheduleLog")[0], "rewardApplied"), Is.True);
        }

        [Test]
        public void PendingEnergy_RestartAndCharacterSwitch_DoNotLoseOrDuplicateGrant()
        {
            object service = host.AddComponent(Type.GetType("EnergyMonetizationService, Assembly-CSharp", true));
            Call(service, "Initialize");
            writer.FailedName = "Character.json";
            Assert.That(Call(service, "QueueEnergyGrant", 3, "purchase-1", 1), Is.False);
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(3));
            UnityEngine.Object.DestroyImmediate((Component)service);
            writer.FailedName = null;
            service = host.AddComponent(Type.GetType("EnergyMonetizationService, Assembly-CSharp", true));
            Call(service, "Initialize");
            Assert.That(Get(character, "explorationEnergy"), Is.EqualTo(6));
            object another = Activator.CreateInstance(characterType);
            Set(another, "id", 2);
            ((IList)managerType.GetProperty("CharacterDatas").GetValue(manager)).Add(another);
            Set(manager, "curCharacter", another);
            Assert.That(Call(manager, "TryGrantExplorationEnergy", 3, "purchase-1", 2), Is.True);
            Assert.That(Get(another, "explorationEnergy"), Is.EqualTo(3));
        }

        private bool ApplyChoice(object definition, object choice, string id)
        {
            object[] args = { definition, choice, id, null };
            return (bool)FindMethod(managerType, "ApplyExplorationChoice", 4).Invoke(manager, args);
        }
        private static object New(string name) => Activator.CreateInstance(Type.GetType(name + ", Assembly-CSharp", true));
        private static IList NewList(Type type) => (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(type));
        private static IList LoadList(JSONManager storage, Type type, string name) => (IList)typeof(JSONManager).GetMethod("LoadDataList").MakeGenericMethod(type).Invoke(storage, new object[] { name });
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static MethodInfo FindMethod(Type type, string name, int count)
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (method.Name == name && method.GetParameters().Length == count) return method;
            throw new MissingMethodException(type.Name, name);
        }
        private static object Call(object target, string name, params object[] args) => FindMethod(target.GetType(), name, args.Length).Invoke(target, args);

        private sealed class FailingWriter : IJsonFileWriter
        {
            public string FailedName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json) => Path.GetFileName(path) != FailedName && actual.Write(path, json);
        }
    }
}
