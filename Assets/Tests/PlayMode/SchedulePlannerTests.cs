using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class SchedulePlannerTests
    {
        private GameObject host;
        private GameObject viewHost;
        private object manager;
        private object character;
        private object planner;
        private JSONManager storage;
        private FailingWriter writer;
        private string directory;
        private string today;
        private string yesterday;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryTests", Guid.NewGuid().ToString("N"));
            writer = new FailingWriter();
            storage = new JSONManager(directory, writer);
            host = new GameObject("Planner integration tests");
            host.SetActive(false);
            manager = host.AddComponent(RuntimeType("GameManager"));
            RuntimeType("GameManager").GetProperty("Instance").SetValue(null, manager);
            Set(manager, "jsonManager", storage);
            character = New("Character");
            Set(character, "id", 1);
            Set(character, "gold", 0);
            Set(manager, "curCharacter", character);
            IList characters = NewList(RuntimeType("Character"));
            characters.Add(character);
            manager.GetType().GetProperty("CharacterDatas").SetValue(manager, characters);
            today = (string)RuntimeType("GameDay").GetMethod("GetKey").Invoke(null, new object[] { DateTime.Now });
            yesterday = DateTime.ParseExact(today, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture)
                .AddDays(-1).ToString("yyyyMMdd");
        }

        [TearDown]
        public void TearDown()
        {
            if (viewHost != null) UnityEngine.Object.DestroyImmediate(viewHost);
            UnityEngine.Object.DestroyImmediate(host);
            RuntimeType("GameManager").GetProperty("Instance").SetValue(null, null);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void CompletionHistoryFailure_RestoresTodo_AndRetryCreatesOnlyOneRecord()
        {
            LoadPlanner();
            Assert.That(Call(planner, "TryAddSchedule", "마법 공부"), Is.True);
            object schedule = Rows("ActiveSchedules").Single();
            long id = (long)Get(schedule, "id");
            writer.FailedName = "ScheduleLog.json";
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Successful"), "magic", 2), Is.False);
            Assert.That(Get(schedule, "progressType").ToString(), Is.EqualTo("InProgress"));
            Assert.That(Rows("History"), Is.Empty);
            writer.FailedName = null;
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Successful"), "magic", 2), Is.True);
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Successful"), "magic", 2), Is.True);
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            Assert.That(Rows("History").Count, Is.EqualTo(1));
            Assert.That(Get(character, "gold"), Is.Zero);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")).Count, Is.EqualTo(1));
        }

        [Test]
        public void RewardJournalFailure_RollsBackAndRetriesWithoutDoubleGrowthOrGold()
        {
            object pending = Schedule(1, yesterday, "마법 공부");
            Set(pending, "progressType", Progress("Successful"));
            Set(pending, "rewardStat", "magic");
            Set(pending, "rewardAmount", 2);
            SaveRows("ScheduleLog", pending);
            planner = Activator.CreateInstance(RuntimeType("SchedulePlanner"), manager);
            Call(planner, "Load");
            int before = (int)Get(character, "magic");
            writer.FailedName = "__pending_transaction.json";
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.False);
            Assert.That(Get(Rows("History").Single(), "rewardApplied"), Is.False);
            Assert.That(Get(character, "magic"), Is.EqualTo(before));
            Assert.That(Get(character, "gold"), Is.Zero);
            Assert.That(((IList)Get(character, "dailyRewardReceipts")), Is.Empty);
            writer.FailedName = null;
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.True);
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.False);
            Assert.That(Get(character, "magic"), Is.EqualTo(before + 1));
            Assert.That(Get(character, "gold"), Is.EqualTo(5));
            Assert.That(Get(LoadRows("ScheduleLog")[0], "rewardApplied"), Is.True);
        }

        [Test]
        public void ChronologicalRewards_StopOnFirstSaveFailure_AndKeepConsecutiveBonus()
        {
            string earlierDay = DateTime.ParseExact(yesterday, "yyyyMMdd",
                System.Globalization.CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyyMMdd");
            object earlier = Schedule(10, earlierDay, "첫날 마법 공부");
            object later = Schedule(11, yesterday, "둘째 날 마법 공부");
            foreach (object row in new[] { earlier, later })
            {
                Set(row, "progressType", Progress("Successful"));
                Set(row, "rewardStat", "magic");
                Set(row, "rewardAmount", 2);
            }
            SaveRows("ScheduleLog", later, earlier); // Storage order does not decide growth order.
            planner = Activator.CreateInstance(RuntimeType("SchedulePlanner"), manager);
            Call(planner, "Load");
            int before = (int)Get(character, "magic");
            writer.FailedName = "__pending_transaction.json";
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.False);
            Assert.That(Get(character, "magic"), Is.EqualTo(before));
            Assert.That(Rows("History").All(row => !(bool)Get(row, "rewardApplied")), Is.True);
            writer.FailedName = null;
            Assert.That(Call(planner, "ReconcilePendingRewards"), Is.True);
            Assert.That(Get(character, "magic"), Is.EqualTo(before + 3));
            Assert.That(Get(character, "gold"), Is.EqualTo(10));
            object latest = ((IEnumerable)Get(character, "dailyRewardReceipts")).Cast<object>()
                .Single(receipt => (string)Get(receipt, "dayKey") == yesterday);
            object growth = ((IList)Get(latest, "growth"))[0];
            Assert.That(Get(growth, "streakDays"), Is.EqualTo(2));
            Assert.That(Get(growth, "streakBonus"), Is.EqualTo(1));
        }

        [Test]
        public void PastHistoryEditsAndDelete_PreserveRewardAndCharacterStats()
        {
            object history = Schedule(2, yesterday, "원래 기록");
            Set(history, "progressType", Progress("Successful"));
            Set(history, "rewardApplied", true);
            Set(history, "rewardStat", "magic");
            Set(history, "rewardAmount", 2);
            SaveRows("ScheduleLog", history);
            LoadPlanner();
            string before = JsonUtility.ToJson(character);
            Assert.That(Call(planner, "TryEditSchedule", 2L, true, "다른 스탯의 문장"), Is.True);
            Assert.That(Call(planner, "TryDeleteSchedule", 2L, true), Is.True);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
            object persisted = LoadRows("ScheduleLog")[0];
            Assert.That(Get(persisted, "content"), Is.EqualTo("다른 스탯의 문장"));
            Assert.That(Get(persisted, "rewardStat"), Is.EqualTo("magic"));
            Assert.That(Get(persisted, "hiddenFromHistory"), Is.True);
        }

        [Test]
        public void RoutineAutomaticApply_DeduplicatesActiveAndCompletedContents_AcrossReload()
        {
            SaveRows("Schedule", Schedule(3, today, "Task"));
            object done = Schedule(4, today, "이미 완료");
            Set(done, "progressType", Progress("Successful"));
            Set(done, "rewardApplied", true);
            SaveRows("ScheduleLog", done);
            object routine = New("RoutineData");
            Set(routine, "items", new List<string> { "task", "이미 완료", "새 일정", "새 일정", " " });
            storage.SaveData("Routine", routine);
            LoadPlanner();
            Assert.That(Rows("ActiveSchedules").Select(item => (string)Get(item, "content")),
                Is.EquivalentTo(new[] { "Task", "새 일정" }));
            LoadPlanner();
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(2));
            Assert.That(Call(planner, "ApplyRoutineToday"), Is.False);
        }

        [Test]
        public void YesterdayCopy_RetriesFailedMetadataSave_WithoutDuplicates()
        {
            object visible = Schedule(5, yesterday, "복사할 일정");
            Set(visible, "rewardApplied", true);
            object hidden = Schedule(6, yesterday, "숨긴 일정");
            Set(hidden, "rewardApplied", true);
            Set(hidden, "hiddenFromHistory", true);
            SaveRows("ScheduleLog", visible, hidden);
            LoadPlanner();
            writer.FailedName = "SchedulePlannerState.json";
            Assert.That(Call(planner, "CopyYesterday"), Is.True);
            writer.FailedName = null;
            LoadPlanner();
            Assert.That(Call(planner, "CopyYesterday"), Is.False);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
            Assert.That(Get(Rows("ActiveSchedules").Single(), "content"), Is.EqualTo("복사할 일정"));
        }

        [Test]
        public void FailedTodo_DoesNotRegisterActivityDayOrGrantGrowth()
        {
            LoadPlanner();
            Call(planner, "TryAddSchedule", "독서");
            long id = (long)Get(Rows("ActiveSchedules").Single(), "id");
            string before = JsonUtility.ToJson(character);
            Assert.That(Call(planner, "TryResolveSchedule", id, Progress("Failed"), "intelligence", 0), Is.True);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
        }

        [Test]
        public void InProgressPastTodo_ArchivesWithoutCreatingActivityDay()
        {
            SaveRows("Schedule", Schedule(7, yesterday, "미완료 일정"));
            LoadPlanner();
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            Assert.That(Get(Rows("History").Single(), "progressType").ToString(), Is.EqualTo("Expired"));
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            LoadPlanner();
            Assert.That(Rows("History").Count, Is.EqualTo(1));
        }

        [Test]
        public void FailedArchiving_RetriesDuringSameDay_WithoutLostOrDuplicateTodo()
        {
            SaveRows("Schedule", Schedule(12, yesterday, "보관할 일정"));
            writer.FailedName = "ScheduleLog.json";
            LoadPlanner();
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
            Assert.That(planner.GetType().GetProperty("NeedsDayRetry").GetValue(planner), Is.True);
            writer.FailedName = null;
            Call(planner, "ChangeDay", today);
            Assert.That(Rows("History").Count, Is.EqualTo(1));
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            Assert.That(planner.GetType().GetProperty("NeedsDayRetry").GetValue(planner), Is.False);
            LoadPlanner();
            Assert.That(Rows("History").Count, Is.EqualTo(1));
        }

        [Test]
        public void ScheduleItemSyncCompletion_EnablesButtonsAfterFailedSave_ThenShowsHistory()
        {
            SaveRows("Schedule", Schedule(8, today, "zzzz_unknown"));
            viewHost = new GameObject("Planner view tests") { tag = "ScheduleManager" };
            object view = viewHost.AddComponent(RuntimeType("ScheduleManager"));
            GameObject contents = new GameObject("Contents", typeof(RectTransform));
            contents.transform.SetParent(viewHost.transform);
            Set(view, "ScheduleContents", contents);
            GameObject row = new GameObject("Todo row", typeof(RectTransform));
            row.transform.SetParent(viewHost.transform);
            AddChild<Text>(row, "Content");
            AddChild<Button>(row, "Edit");
            Button success = AddChild<Button>(row, "Success");
            Button fail = AddChild<Button>(row, "Fail");
            object item = row.AddComponent(RuntimeType("ScheduleItem"));
            Set(item, "scheduleId", 8L);
            Set(view, "ScheduleItem", new[] { row });
            Call(view, "Start");
            object viewPlanner = GetPrivate(view, "planner");
            Call(item, "Start");
            writer.FailedName = "ScheduleLog.json";
            success.onClick.Invoke();
            Assert.That(success.interactable && fail.interactable, Is.True);
            Assert.That(GetPrivate(item, "isProcessing"), Is.False);
            writer.FailedName = null;
            success.onClick.Invoke();
            var history = ((IEnumerable)viewPlanner.GetType().GetProperty("History").GetValue(viewPlanner)).Cast<object>();
            Assert.That(history.Count(), Is.EqualTo(1));
            Assert.That(Get(history.Single(), "rewardAmount"), Is.EqualTo(1));
            Transform historyRow = contents.transform.GetChild(contents.transform.childCount - 1);
            Assert.That(historyRow.GetChild(2).gameObject.activeSelf, Is.False);
            Assert.That(historyRow.GetChild(3).gameObject.activeSelf, Is.False);
            Assert.That(Get(character, "gold"), Is.Zero);
        }

        private void LoadPlanner()
        {
            planner = Activator.CreateInstance(RuntimeType("SchedulePlanner"), manager);
            Call(planner, "Load");
            Call(planner, "ChangeDay", today);
        }

        private List<object> Rows(string property) => ((IEnumerable)planner.GetType().GetProperty(property)
            .GetValue(planner)).Cast<object>().ToList();
        private void SaveRows(string name, params object[] rows)
        {
            IList list = NewList(RuntimeType("Schedule"));
            foreach (object row in rows) list.Add(row);
            Assert.That(typeof(JSONManager).GetMethod("SaveDataList").MakeGenericMethod(RuntimeType("Schedule"))
                .Invoke(storage, new object[] { name, list }), Is.True);
        }
        private IList LoadRows(string name) => (IList)typeof(JSONManager).GetMethod("LoadDataList")
            .MakeGenericMethod(RuntimeType("Schedule")).Invoke(storage, new object[] { name });
        private static object Schedule(long id, string date, string content)
        {
            object schedule = New("Schedule");
            Set(schedule, "id", id);
            Set(schedule, "date", date);
            Set(schedule, "content", content);
            return schedule;
        }
        private static T AddChild<T>(GameObject parent, string name) where T : Component
        {
            GameObject child = new GameObject(name, typeof(RectTransform), typeof(T));
            child.transform.SetParent(parent.transform);
            return child.GetComponent<T>();
        }
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object New(string name) => Activator.CreateInstance(RuntimeType(name));
        private static object Progress(string name) => Enum.Parse(RuntimeType("ProgressType"), name);
        private static IList NewList(Type type) => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static object GetPrivate(object target, string name) => target.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static object Call(object target, string name, params object[] args) => target.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(target, args);

        private sealed class FailingWriter : IJsonFileWriter
        {
            public string FailedName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json)
            {
                return Path.GetFileName(path) != FailedName && actual.Write(path, json);
            }
        }
    }
}
