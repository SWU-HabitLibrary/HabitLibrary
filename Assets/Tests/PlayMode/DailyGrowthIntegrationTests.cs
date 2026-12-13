using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HabitLibrary.Rewards;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class DailyGrowthIntegrationTests
    {
        private GameObject host;
        private object manager;
        private object character;
        private JSONManager storage;
        private FailingWriter writer;
        private string directory;
        private string today;
        private string yesterday;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryDailyGrowthTests", Guid.NewGuid().ToString("N"));
            writer = new FailingWriter();
            storage = new JSONManager(directory, writer);
            host = new GameObject("Daily growth integration tests");
            host.SetActive(false);
            manager = host.AddComponent(RuntimeType("GameManager"));
            RuntimeType("GameManager").GetProperty("Instance").SetValue(null, manager);
            Set(manager, "jsonManager", storage);
            character = New("Character");
            Set(character, "id", 1);
            Set(character, "gold", 0);
            Set(manager, "curCharacter", character);
            IList characters = ListFor("Character");
            characters.Add(character);
            manager.GetType().GetProperty("CharacterDatas").SetValue(manager, characters);
            today = (string)RuntimeType("GameDay").GetMethod("GetKey").Invoke(null, new object[] { DateTime.Now });
            yesterday = ParseDay(today).AddDays(-1).ToString("yyyyMMdd");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            RuntimeType("GameManager").GetProperty("Instance").SetValue(null, null);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void SplitTasksAndOverlappingStats_AwardEachDailyStatAndGoldOnce()
        {
            object walk = Completed(101, yesterday, "산책", "hp", "swordsmanship");
            object workout = Completed(102, yesterday, "운동", "hp", "swordsmanship");
            object study = Completed(103, yesterday, "공부", "intelligence", "mana");
            SaveRows(walk, workout, study);
            int beforeHp = Stat(character, "hp");
            int beforeSword = Stat(character, "swordsmanship");
            int beforeIntelligence = Stat(character, "intelligence");
            int beforeMana = Stat(character, "mana");

            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);
            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);

            Assert.That(Stat(character, "hp"), Is.EqualTo(beforeHp + 1));
            Assert.That(Stat(character, "swordsmanship"), Is.EqualTo(beforeSword + 1));
            Assert.That(Stat(character, "intelligence"), Is.EqualTo(beforeIntelligence + 1));
            Assert.That(Stat(character, "mana"), Is.EqualTo(beforeMana + 1));
            Assert.That(Stat(character, "gold"), Is.EqualTo(5));
            Assert.That(Stat(character, "totalCompletedTodos"), Is.EqualTo(3));
            DailyRewardReceipt receipt = Receipts(character).Single();
            Assert.That(receipt.completedTodoIds, Is.EquivalentTo(new[] { 101L, 102L, 103L }));
            Assert.That(receipt.growth.Select(item => item.statName),
                Is.EquivalentTo(new[] { "hp", "swordsmanship", "intelligence", "mana" }));
            Assert.That(LoadRows().All(row => (bool)Get(row, "rewardApplied")), Is.True);
        }

        [Test]
        public void JournalFailure_RestoresAllStatsReceiptsAndRows_ThenRetriesOnce()
        {
            SaveCharacters();
            SaveRows(Completed(110, yesterday, "산책", "hp", "swordsmanship"),
                Completed(111, yesterday, "공부", "intelligence", "mana"));
            string checkpoint = JsonUtility.ToJson(character);
            string savedCharacters = File.ReadAllText(Path.Combine(directory, "Character.json"));
            writer.FailedName = "__pending_transaction.json";

            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.False);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(checkpoint));
            Assert.That(File.ReadAllText(Path.Combine(directory, "Character.json")), Is.EqualTo(savedCharacters));
            Assert.That(LoadRows().All(row => !(bool)Get(row, "rewardApplied")), Is.True);

            writer.FailedName = null;
            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);
            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);
            Assert.That(Receipts(character).Count, Is.EqualTo(1));
            Assert.That(Stat(character, "gold"), Is.EqualTo(5));
            Assert.That(Stat(character, "totalCompletedTodos"), Is.EqualTo(2));
        }

        [TestCase("Character.json")]
        [TestCase("ScheduleLog.json")]
        public void TerminationAfterDurableJournal_RestartRecoversCompleteRewardWithoutDuplication(string interruptedFile)
        {
            SaveCharacters();
            SaveRows(Completed(120, yesterday, "마법", "magic"));
            int before = Stat(character, "magic");
            writer.FailedName = interruptedFile;

            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);
            Assert.That(File.Exists(Path.Combine(directory, "__pending_transaction.json")), Is.True);
            Assert.That(Stat(character, "magic"), Is.EqualTo(before + 1));
            // Recreate the session from the same directory with a working writer.
            storage = new JSONManager(directory);
            Set(manager, "jsonManager", storage);
            IList restartedCharacters = LoadList("Character", "Character");
            character = restartedCharacters[0];
            Set(manager, "curCharacter", character);
            manager.GetType().GetProperty("CharacterDatas").SetValue(manager, restartedCharacters);

            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);
            Assert.That(Stat(character, "magic"), Is.EqualTo(before + 1));
            Assert.That(Stat(character, "gold"), Is.EqualTo(5));
            Assert.That(Receipts(character).Count, Is.EqualTo(1));
            Assert.That(Get(LoadRows().Single(), "rewardApplied"), Is.True);
            Assert.That(File.Exists(Path.Combine(directory, "__pending_transaction.json")), Is.False);
        }

        [Test]
        public void StartingNewCharacter_BindsLegacyPendingHistoryToOriginalCharacter()
        {
            object old = character;
            object pending = Completed(130, today, "산책", "hp", "swordsmanship");
            Set(pending, "rewardOwnerId", 0); // A save from before explicit reward ownership.
            Set(pending, "rewardAvailableUtcTicks", DateTime.UtcNow.AddDays(1).Ticks);
            SaveRows(pending);
            int oldHp = Stat(old, "hp");

            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 12), Is.True);
            character = Get(manager, "curCharacter");
            int newHp = Stat(character, "hp");
            pending = LoadRows().Single();
            Assert.That(Get(pending, "rewardOwnerId"), Is.EqualTo(1));
            Set(pending, "rewardAvailableUtcTicks", DateTime.UtcNow.AddMinutes(-1).Ticks);
            SaveRows(pending);
            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);

            Assert.That(Stat(old, "hp"), Is.EqualTo(oldHp + 1));
            Assert.That(Stat(character, "hp"), Is.EqualTo(newHp));
            Assert.That(Stat(character, "totalCompletedTodos"), Is.Zero);
            Assert.That(Receipts(character), Is.Empty);
            object planner = CreatePlanner();
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            Assert.That(PlannerRows(planner, "History").Count, Is.EqualTo(1));
        }

        [Test]
        public void MissingRewardOwner_LeavesHistoryPendingInsteadOfAwardingCurrentCharacter()
        {
            object pending = Completed(140, yesterday, "산책", "hp");
            Set(pending, "rewardOwnerId", 77);
            SaveRows(pending);
            string before = JsonUtility.ToJson(character);

            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.False);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
            Assert.That(Get(LoadRows().Single(), "rewardApplied"), Is.False);
        }

        [Test]
        public void Companion_DoesNotGrowFromPendingOrNewCompletedTodos()
        {
            Set(character, "lifeMode", Enum.Parse(RuntimeType("CharacterLifeMode"), "Companion"));
            Set(character, "endingAchieved", true);
            SaveRows(Completed(150, yesterday, "산책", "hp", "swordsmanship"));
            string before = JsonUtility.ToJson(character);
            Assert.That(Call(manager, "TryApplyDueScheduleRewards"), Is.True);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
            Assert.That(Get(LoadRows().Single(), "rewardApplied"), Is.True);

            object planner = CreatePlanner();
            Assert.That(Call(planner, "TryAddSchedule", "오늘의 산책"), Is.True);
            long id = (long)Get(PlannerRows(planner, "ActiveSchedules").Single(), "id");
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Successful"), "hp", 1), Is.True);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
            object completed = PlannerRows(planner, "History").Single(row => (long)Get(row, "id") == id);
            Assert.That(Get(completed, "rewardAmount"), Is.Zero);
            Assert.That(Get(completed, "rewardApplied"), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Completion_KeepsGrowthPrivateAndDeferred_AndPastEditPreservesSnapshot(bool stalePlannerDay)
        {
            object planner = CreatePlanner();
            Assert.That(Call(planner, "TryAddSchedule", "산책"), Is.True);
            object row = PlannerRows(planner, "ActiveSchedules").Single();
            long id = (long)Get(row, "id");
            int beforeHp = Stat(character, "hp");
            int beforeSword = Stat(character, "swordsmanship");
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Successful"), "unclassified", 1), Is.True);
            object completed = PlannerRows(planner, "History").Single();

            Assert.That(((IList)Get(completed, "rewardStats")).Cast<string>(), Contains.Item("hp"));
            Assert.That(((IList)Get(completed, "rewardStats")).Cast<string>(), Contains.Item("swordsmanship"));
            Assert.That(Stat(character, "hp"), Is.EqualTo(beforeHp));
            Assert.That(Stat(character, "swordsmanship"), Is.EqualTo(beforeSword));
            Assert.That(Get(completed, "rewardApplied"), Is.False);
            Assert.That((long)Get(completed, "rewardAvailableUtcTicks"), Is.GreaterThan(DateTime.UtcNow.Ticks));
            string displayed = (string)RuntimeType("ScheduleManager").GetMethod("FormatHistoryContent",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { completed });
            Assert.That(displayed, Is.EqualTo("✓  산책"));

            // Editing a past record changes only its text, even before deferred growth is paid.
            Set(completed, "date", yesterday);
            Set(completed, "rewardAvailableUtcTicks", DateTime.UtcNow.AddMinutes(-1).Ticks);
            if (stalePlannerDay) planner.GetType().GetField("currentDayKey", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(planner, yesterday);
            Assert.That(Call(planner, "TryEditSchedule", id, true, "마법 공부로 고친 기록"), Is.True);
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.True);
            Assert.That(Stat(character, "hp"), Is.EqualTo(beforeHp + 1));
            Assert.That(Stat(character, "swordsmanship"), Is.EqualTo(beforeSword + 1));
            Assert.That(Receipts(character).Single().growth.Select(item => item.statName),
                Is.EquivalentTo(new[] { "hp", "swordsmanship" }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TodayCompletedEdit_UsesLatestAction_AndFailureRestoresRewardSnapshot(bool failSave)
        {
            object planner = CreatePlanner();
            Assert.That(Call(planner, "TryAddSchedule", "산책"), Is.True);
            long id = (long)Get(PlannerRows(planner, "ActiveSchedules").Single(), "id");
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Successful"), "hp", 1), Is.True);
            object completed = PlannerRows(planner, "History").Single();
            int hp = Stat(character, "hp"), intelligence = Stat(character, "intelligence");
            string before = JsonUtility.ToJson(completed);
            if (failSave) writer.FailedName = "ScheduleLog.json";
            Assert.That(Call(planner, "TryEditSchedule", id, true, "공부"), Is.EqualTo(!failSave));
            if (failSave) Assert.That(JsonUtility.ToJson(completed), Is.EqualTo(before));
            writer.FailedName = null;
            Set(completed, "date", yesterday);
            Set(completed, "rewardAvailableUtcTicks", DateTime.UtcNow.AddMinutes(-1).Ticks);
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.True);
            Assert.That(Stat(character, "hp"), Is.EqualTo(hp + (failSave ? 1 : 0)));
            Assert.That(Stat(character, "intelligence"), Is.EqualTo(intelligence + (failSave ? 0 : 1)));
        }

        [Test]
        public void ReturningAfterRest_ShowsEncouragementWithoutStatPenaltyOrFreeGrowth()
        {
            object progress = manager.GetType().GetProperty("Progress").GetValue(manager);
            Set(progress, "lastSeenDayKey", ParseDay(today).AddDays(-4).ToString("yyyyMMdd"));
            string before = JsonUtility.ToJson(character);
            Call(manager, "RecordVisit");
            string review = DailyReview(DateTime.Now);

            StringAssert.Contains("푹 쉰 덕분에 기운이 넘쳐", review);
            Assert.That(Get(progress, "restMessageDayKey"), Is.EqualTo(today));
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
            Assert.That(Receipts(character), Is.Empty);
        }

        [Test]
        public void WeeklyReview_UsesActualCompletedRecordsGrowthAndNewConnections()
        {
            DateTime weekDay = new DateTime(2026, 10, 7, 12, 0, 0); // Wednesday, after the game-day boundary.
            object done = Completed(160, "20261006", "도서관 책 읽기", "intelligence");
            object unfinished = Completed(161, "20261006", "미완료 항목", "hp");
            Set(unfinished, "progressType", Progress("Failed"));
            object hidden = Completed(162, "20261006", "삭제한 항목", "hp");
            Set(hidden, "hiddenFromHistory", true);
            object old = Completed(163, "20260929", "지난 주 항목", "hp");
            SaveRows(done, unfinished, hidden, old);
            Receipts(character).Add(new DailyRewardReceipt
            {
                dayKey = "20261006", completedTodoIds = new List<long> { 160 },
                growth = new List<DailyStatReward> { new DailyStatReward { statName = "intelligence", amount = 2 } }
            });
            object newFriend = Activator.CreateInstance(RuntimeType("NpcRelationship"), "elara");
            Set(newFriend, "firstMetDayKey", "20261006");
            ((IList)Get(character, "npcRelationships")).Add(newFriend);
            object previousFriend = Activator.CreateInstance(RuntimeType("NpcRelationship"), "asher");
            Set(previousFriend, "firstMetDayKey", "20260929");
            ((IList)Get(character, "npcRelationships")).Add(previousFriend);

            string before = JsonUtility.ToJson(character);
            string review = (string)RuntimeType("GrowthReviewService").GetMethod("BuildWeekly")
                .Invoke(null, new object[] { manager, weekDay });
            StringAssert.Contains("도서관 책 읽기", review);
            StringAssert.Contains("실천한 일 · 1개", review);
            StringAssert.Contains("지력 +2", review);
            StringAssert.Contains("엘라라", review);
            StringAssert.DoesNotContain("미완료 항목", review);
            StringAssert.DoesNotContain("삭제한 항목", review);
            StringAssert.DoesNotContain("지난 주 항목", review);
            StringAssert.DoesNotContain("애셔", review);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
        }

        private object CreatePlanner()
        {
            object planner = Activator.CreateInstance(RuntimeType("SchedulePlanner"), manager);
            Call(planner, "Load");
            Call(planner, "ChangeDay", today);
            return planner;
        }
        private string DailyReview(DateTime date) => (string)RuntimeType("GrowthReviewService")
            .GetMethod("BuildDaily").Invoke(null, new object[] { manager, date });
        private static List<DailyRewardReceipt> Receipts(object owner) => (List<DailyRewardReceipt>)Get(owner, "dailyRewardReceipts");
        private static int Stat(object owner, string name) => (int)Get(owner, name);
        private static DateTime ParseDay(string day) => DateTime.ParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture);
        private static object Completed(long id, string date, string content, params string[] stats)
        {
            object row = New("Schedule");
            Set(row, "id", id);
            Set(row, "date", date);
            Set(row, "content", content);
            Set(row, "progressType", Progress("Successful"));
            Set(row, "rewardStats", new List<string>(stats));
            Set(row, "rewardStat", stats.FirstOrDefault() ?? "discipline");
            Set(row, "rewardAmount", 1);
            Set(row, "rewardOwnerId", 1);
            Set(row, "rewardAvailableUtcTicks", DateTime.UtcNow.AddMinutes(-1).Ticks);
            return row;
        }
        private void SaveRows(params object[] rows)
        {
            IList list = ListFor("Schedule");
            foreach (object row in rows) list.Add(row);
            SaveList("Schedule", "ScheduleLog", list);
        }
        private void SaveCharacters() => SaveList("Character", "Character",
            (IList)manager.GetType().GetProperty("CharacterDatas").GetValue(manager));
        private void SaveList(string type, string name, IList rows) => Assert.That(typeof(JSONManager)
            .GetMethod("SaveDataList").MakeGenericMethod(RuntimeType(type)).Invoke(storage, new object[] { name, rows }), Is.True);
        private IList LoadList(string type, string name) => (IList)typeof(JSONManager).GetMethod("LoadDataList")
            .MakeGenericMethod(RuntimeType(type)).Invoke(storage, new object[] { name });
        private List<object> LoadRows() => LoadList("Schedule", "ScheduleLog").Cast<object>().ToList();
        private static List<object> PlannerRows(object planner, string property) => ((IEnumerable)planner.GetType()
            .GetProperty(property).GetValue(planner)).Cast<object>().ToList();
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object New(string name) => Activator.CreateInstance(RuntimeType(name));
        private static IList ListFor(string name) => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType(name)));
        private static object Progress(string name) => Enum.Parse(RuntimeType("ProgressType"), name);
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static object Call(object target, string name, params object[] args) => target.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(target, args);
        private sealed class FailingWriter : IJsonFileWriter
        {
            public string FailedName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json) => Path.GetFileName(path) != FailedName && actual.Write(path, json);
        }
    }
}
