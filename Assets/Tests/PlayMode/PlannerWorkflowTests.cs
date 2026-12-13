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
    public sealed class PlannerWorkflowTests
    {
        private string directory;
        private string today;
        private GameObject host;
        private GameObject viewHost;
        private object manager;
        private object character;
        private object planner;
        private JSONManager storage;
        private RejectingWriter writer;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryTests", Guid.NewGuid().ToString("N"));
            writer = new RejectingWriter();
            storage = new JSONManager(directory, writer);
            host = new GameObject("Planner workflow tests");
            host.SetActive(false);
            manager = host.AddComponent(TypeOf("GameManager"));
            TypeOf("GameManager").GetProperty("Instance").SetValue(null, manager);
            Set(manager, "jsonManager", storage);
            character = New("Character");
            Set(character, "id", 12);
            Set(manager, "curCharacter", character);
            IList characters = ListOf(TypeOf("Character")); characters.Add(character);
            manager.GetType().GetProperty("CharacterDatas").SetValue(manager, characters);
            today = (string)TypeOf("GameDay").GetMethod("GetKey").Invoke(null, new object[] { DateTime.Now });
            Reload();
        }

        [TearDown]
        public void TearDown()
        {
            if (viewHost != null) UnityEngine.Object.DestroyImmediate(viewHost);
            UnityEngine.Object.DestroyImmediate(host);
            TypeOf("GameManager").GetProperty("Instance").SetValue(null, null);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void CancelAndCarryOver_SaveOriginalRecords_AndNeverRegisterActivity()
        {
            long cancelled = Add("취소할 일");
            long carried = Add("내일 할 일");
            Assert.That(Call("TrySetIncompleteStatus", cancelled, false, Progress("Cancelled")), Is.True);
            Assert.That(Call("TryCarryOver", carried, false), Is.True);
            Assert.That(Rows("History").Select(item => Get(item, "progressType").ToString()),
                Is.EquivalentTo(new[] { "Cancelled", "CarriedOver" }));
            object next = Rows("ActiveSchedules").Single();
            Assert.That(Get(next, "date"), Is.EqualTo(Parse(today).AddDays(1).ToString("yyyyMMdd")));
            Assert.That(Get(next, "content"), Is.EqualTo("내일 할 일"));
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            Reload();
            Assert.That(Rows("History").Count, Is.EqualTo(2));
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
        }

        [Test]
        public void CarryOverJournalFailure_RollsBackBothLists_AndRetryCreatesOneCopy()
        {
            long id = Add("이월 실패 테스트");
            writer.RejectJournal = true;
            Assert.That(Call("TryCarryOver", id, false), Is.False);
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(Get(Rows("ActiveSchedules").Single(), "id"), Is.EqualTo(id));
            writer.RejectJournal = false;
            Assert.That(Call("TryCarryOver", id, false), Is.True);
            Assert.That(Call("TryCarryOver", id, true), Is.False);
            Reload();
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
            Assert.That(Rows("History").Count, Is.EqualTo(1));
        }

        [Test]
        public void UndoTodayCancellation_RestoresCompletableTodo_AndPersistsBothLists()
        {
            long id = Add("다시 할 산책");
            Assert.That(Call("TrySetIncompleteStatus", id, false, Progress("Cancelled")), Is.True);
            Assert.That(Call("TrySetIncompleteStatus", id, true, Progress("InProgress")), Is.True);
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(Get(Rows("ActiveSchedules").Single(), "progressType").ToString(), Is.EqualTo("InProgress"));
            Reload();
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(Call("TryResolveSchedule", id, Progress("Successful"), "hp", 1), Is.True);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Does.Contain(today));
        }

        [Test]
        public void RestoreCancellation_SaveFailure_PreservesCancelledRow_AndCanRetry()
        {
            long id = Add("다시 할 일");
            Call("TrySetIncompleteStatus", id, false, Progress("Cancelled"));
            writer.RejectJournal = true;
            Assert.That(Call("TrySetIncompleteStatus", id, true, Progress("InProgress")), Is.False);
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            Assert.That(Get(Rows("History").Single(), "progressType").ToString(), Is.EqualTo("Cancelled"));
            writer.RejectJournal = false;
            Assert.That(Call("TrySetIncompleteStatus", id, true, Progress("InProgress")), Is.True);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
            Assert.That(Rows("History"), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyCancelledActiveRow_IsArchivedWithoutCarryingOrChangingItsStatus(bool automatic)
        {
            Add("취소된 예전 일정");
            object row = Rows("ActiveSchedules").Single();
            Set(row, "progressType", Progress("Cancelled"));
            Assert.That(Call("TrySetAutomaticCarryOver", automatic), Is.True);
            string next = Parse(today).AddDays(1).ToString("yyyyMMdd");
            Call("ChangeDay", next);
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            Assert.That(Get(Rows("History").Single(), "progressType").ToString(), Is.EqualTo("Cancelled"));
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
        }

        [Test]
        public void FutureCarriedTodo_CannotBeCompletedUntilItsScheduledDay()
        {
            long todayId = Add("내일 할 일");
            Call("TryCarryOver", todayId, false);
            long nextId = (long)Get(Rows("ActiveSchedules").Single(), "id");
            Assert.That(Call("TryResolveSchedule", nextId, Progress("Successful"), "hp", 1), Is.False);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            Assert.That(Call("ChangeDay", Parse(today).AddDays(1).ToString("yyyyMMdd")), Is.False);
            Assert.That(Call("TryResolveSchedule", nextId, Progress("Successful"), "hp", 1), Is.True);
        }

        [Test]
        public void UndoCompletion_BeforeBoundary_ClearsPendingGrowthAndActivity()
        {
            long id = Add("산책");
            Assert.That(Call("TryResolveSchedule", id, Progress("Successful"), "hp", 1), Is.True);
            object completed = Rows("History").Single();
            Assert.That(Get(completed, "rewardOwnerId"), Is.EqualTo(12));
            Assert.That(((IList)Get(completed, "rewardStats")), Does.Contain("swordsmanship"));
            Assert.That(Call("TryUndoCompletion", id), Is.True);
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(((IList)Get(Rows("ActiveSchedules").Single(), "rewardStats")), Is.Empty);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            Reload();
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
        }

        [Test]
        public void CompletionActivitySaveFailure_IsRetriedWithoutRestartOrDuplicateCompletion()
        {
            long id = Add("오늘의 산책");
            writer.RejectName = "Character.json";
            Assert.That(Call("TryResolveSchedule", id, Progress("Successful"), "hp", 1), Is.True);
            Assert.That(Rows("History").Count, Is.EqualTo(1));
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            Assert.That(planner.GetType().GetProperty("NeedsDayRetry").GetValue(planner), Is.True);
            writer.RejectName = null;
            Call("ChangeDay", today);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.EquivalentTo(new[] { today }));
            Assert.That(planner.GetType().GetProperty("NeedsDayRetry").GetValue(planner), Is.False);
            Assert.That(Rows("History").Count, Is.EqualTo(1));
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
        }

        [Test]
        public void UndoSaveFailure_PreservesCompletedRecord_AndRetryKeepsOtherCompletionDay()
        {
            long first = Add("독서"); long second = Add("산책");
            Call("TryResolveSchedule", first, Progress("Successful"), "intelligence", 1);
            Call("TryResolveSchedule", second, Progress("Successful"), "hp", 1);
            writer.RejectJournal = true;
            Assert.That(Call("TryUndoCompletion", first), Is.False);
            Assert.That(Rows("History").Count, Is.EqualTo(2));
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            writer.RejectJournal = false;
            Assert.That(Call("TryUndoCompletion", first), Is.True);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Does.Contain(today));
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
        }

        [Test]
        public void Undo_CharacterFileFailure_RecoversActivityRemovalFromSameCommittedTransaction()
        {
            long id = Add("산책");
            Call("TryResolveSchedule", id, Progress("Successful"), "hp", 1);
            writer.RejectName = "Character.json";
            Assert.That(Call("TryUndoCompletion", id), Is.True);
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
            MethodInfo load = typeof(JSONManager).GetMethod("LoadDataList").MakeGenericMethod(TypeOf("Character"));
            object savedCharacter = ((IEnumerable)load.Invoke(storage, new object[] { "Character" })).Cast<object>().Single();
            Assert.That(((IList)Get(savedCharacter, "successfulTodoDayKeys")), Is.Empty);
            Reload();
            Assert.That(Rows("History"), Is.Empty);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
            writer.RejectName = null;
        }

        [Test]
        public void SettledOrPastCompletion_CannotBeUndoneOrChangedToCancelled()
        {
            long id = Add("독서");
            Call("TryResolveSchedule", id, Progress("Successful"), "intelligence", 1);
            object row = Rows("History").Single(); Set(row, "rewardApplied", true);
            Assert.That(Call("TryUndoCompletion", id), Is.False);
            Assert.That(Call("TrySetIncompleteStatus", id, true, Progress("Cancelled")), Is.False);
            Set(row, "rewardApplied", false); Set(row, "date", Parse(today).AddDays(-1).ToString("yyyyMMdd"));
            Assert.That(Call("TryUndoCompletion", id), Is.False);
        }

        [Test]
        public void RoutineDays_AutomaticallyApplyOnlySelectedDays_AndPreserveEditedItems()
        {
            int todayBit = 1 << (int)Parse(today).DayOfWeek;
            Assert.That(Call("TryUpdateRoutine", "공부 루틴", new[] { "독서", " 독서 ", "영어 공부" }, todayBit), Is.True);
            Assert.That(Call("ChangeDay", today), Is.True);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(2));
            Reload();
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(2));
            string tomorrow = Parse(today).AddDays(1).ToString("yyyyMMdd");
            Call("ChangeDay", tomorrow);
            Assert.That(Rows("ActiveSchedules"), Is.Empty);
            Assert.That(Call("TryUpdateRoutine", "새 루틴", new[] { "산책" }, 0), Is.False);
        }

        [Test]
        public void AutomaticCarryOver_SkipsAbsentCalendarDays_AndDoesNotDuplicateAcrossReload()
        {
            long id = Add("접속한 날에 이월");
            Assert.That(Call("TrySetAutomaticCarryOver", true), Is.True);
            string later = Parse(today).AddDays(5).ToString("yyyyMMdd");
            Call("ChangeDay", later);
            object current = Rows("ActiveSchedules").Single();
            Assert.That(Get(current, "date"), Is.EqualTo(later));
            Assert.That(Get(current, "sourceKey"), Is.EqualTo(id.ToString()));
            planner = Activator.CreateInstance(TypeOf("SchedulePlanner"), manager);
            Invoke(planner, "Load"); Invoke(planner, "ChangeDay", later);
            Assert.That(Rows("ActiveSchedules").Count, Is.EqualTo(1));
            Assert.That(Rows("History").Count, Is.EqualTo(1));
            Assert.That(((IList)Get(character, "successfulTodoDayKeys")), Is.Empty);
        }

        [Test]
        public void ManualReorder_PersistsAndFailureRestoresOrder()
        {
            long first = Add("첫번째"); long second = Add("두번째"); Add("세번째");
            Assert.That(Call("TryMoveSchedule", second, -1), Is.True);
            Reload();
            Assert.That(OrderedIds()[0], Is.EqualTo(second));
            writer.RejectName = "Schedule.json";
            Assert.That(Call("TryMoveSchedule", first, 1), Is.False);
            Assert.That(OrderedIds()[1], Is.EqualTo(first));
        }

        [Test]
        public void HistorySearch_UsesDateAndTextTogether_AndFiltersHiddenRows()
        {
            Add("저녁 산책"); Add("독서"); Add("숨길 산책");
            string next = Parse(today).AddDays(1).ToString("yyyyMMdd");
            Call("ChangeDay", next);
            object hidden = Rows("History").Single(item => (string)Get(item, "content") == "숨길 산책");
            Call("TryDeleteSchedule", (long)Get(hidden, "id"), true);
            IEnumerable results = (IEnumerable)Call("GetHistory", "산책", today);
            Assert.That(results.Cast<object>().Select(item => Get(item, "content")), Is.EqualTo(new[] { "저녁 산책" }));
            Assert.That(((IEnumerable)Call("GetHistory", "산책", next)).Cast<object>(), Is.Empty);
        }

        [TestCase("  wAlK  ")]
        [TestCase("WALK")]
        public void HistorySearch_NormalizesFiltersAndKeepsSortedVisiblePastRows(string query)
        {
            IList history = (IList)GetPrivate(planner, "historyLog");
            string previousDay = Parse(today).AddDays(-1).ToString("yyyyMMdd");
            foreach (long id in new long[] { 41, 42, 43, 44, 45 })
            {
                object row = New("Schedule");
                Set(row, "id", id); Set(row, "content", id == 45 ? null : "Walk #" + id);
                Set(row, "date", id == 44 ? today : previousDay);
                Set(row, "sortOrder", id == 42 ? 1L : 2L);
                Set(row, "hiddenFromHistory", id == 43);
                history.Add(row);
            }
            object[] result = ((IEnumerable)Call("GetHistory", query, "  " + previousDay + "  ")).Cast<object>().ToArray();
            Assert.That(result.Select(row => (long)Get(row, "id")), Is.EqualTo(new long[] { 42, 41 }));
            Assert.That(((IEnumerable)Call("GetHistory", " ", null)).Cast<object>().Select(row => (long)Get(row, "id")),
                Is.EqualTo(new long[] { 42, 41, 45 }));
        }

        [Test]
        public void HistoryRowControls_KeepUndoForTodayButNotClosedDays()
        {
            long id = Add("오늘 완료한 일");
            Call("TryResolveSchedule", id, Progress("Successful"), "hp", 1);
            object completed = Rows("History").Single();
            viewHost = new GameObject("History controls test");
            viewHost.SetActive(false);
            object view = viewHost.AddComponent(TypeOf("ScheduleManager"));
            view.GetType().GetField("planner", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, planner);
            view.GetType().GetField("currentDayKey", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, today);
            GameObject todayRow = Child(viewHost, "Today", typeof(RectTransform));
            Child(todayRow, "Content", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            Invoke(view, "AddRowControls", todayRow, completed, true);
            Assert.That(todayRow.transform.Find("Undo"), Is.Not.Null);

            Set(completed, "date", Parse(today).AddDays(-1).ToString("yyyyMMdd"));
            GameObject pastRow = Child(viewHost, "Past", typeof(RectTransform));
            Child(pastRow, "Content", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            Invoke(view, "AddRowControls", pastRow, completed, true);
            Assert.That(pastRow.transform.Find("Undo"), Is.Null);
        }

        [Test]
        public void ClosedDayCompletionSnapshot_IsNotReclassifiedByEditingHistory()
        {
            long id = Add("산책");
            Call("TryResolveSchedule", id, Progress("Successful"), "hp", 1);
            string[] before = ((IList)Get(Rows("History").Single(), "rewardStats")).Cast<string>().ToArray();
            Call("ChangeDay", Parse(today).AddDays(1).ToString("yyyyMMdd"));
            Assert.That(Call("TryEditSchedule", id, true, "미술 공부"), Is.True);
            Assert.That(((IList)Get(Rows("History").Single(), "rewardStats")).Cast<string>(), Is.EqualTo(before));
        }

        [Test]
        public void QuickAdd_KeepsOneEmptyInputForNextTodo_AndIgnoresDuplicateSubmitCallback()
        {
            viewHost = new GameObject("Quick entry UI test");
            viewHost.SetActive(false);
            object view = viewHost.AddComponent(TypeOf("ScheduleManager"));
            GameObject contents = Child(viewHost, "Contents", typeof(RectTransform));
            GameObject addPrefab = Child(viewHost, "AddPrefab", typeof(RectTransform));
            Child(addPrefab, "Input", typeof(RectTransform), typeof(InputField));
            Child(addPrefab, "Add", typeof(RectTransform), typeof(Button));
            Child(addPrefab, "Cancel", typeof(RectTransform), typeof(Button));
            GameObject rowPrefab = Child(viewHost, "RowPrefab", typeof(RectTransform));
            Child(rowPrefab, "Content", typeof(RectTransform), typeof(Text));
            Child(rowPrefab, "Edit", typeof(RectTransform), typeof(Button));
            Child(rowPrefab, "Success", typeof(RectTransform), typeof(Button));
            Child(rowPrefab, "Status", typeof(RectTransform), typeof(Button));
            Set(view, "ScheduleContents", contents);
            Set(view, "ScheduleAddItem", addPrefab);
            Set(view, "ScheduleItem", new[] { rowPrefab });
            Invoke(view, "Start");
            Invoke(view, "TouchWriteButton");
            GameObject firstInput = (GameObject)GetPrivate(view, "writingObject");
            firstInput.GetComponentInChildren<InputField>().text = "첫 할 일";
            Button firstAddButton = firstInput.transform.GetChild(1).GetComponent<Button>();
            firstAddButton.onClick.Invoke();
            firstAddButton.onClick.Invoke();
            object viewPlanner = GetPrivate(view, "planner");
            Assert.That(((IEnumerable)viewPlanner.GetType().GetProperty("ActiveSchedules").GetValue(viewPlanner)).Cast<object>().Count(), Is.EqualTo(1));
            GameObject nextInput = (GameObject)GetPrivate(view, "writingObject");
            Assert.That(nextInput, Is.Not.Null.And.Not.SameAs(firstInput));
            Assert.That(nextInput.GetComponentInChildren<InputField>().text, Is.Empty);
            Assert.That(nextInput.GetComponentInChildren<InputField>().lineType, Is.EqualTo(InputField.LineType.SingleLine));
            Invoke(view, "TouchWriteButton");
            Assert.That(GetPrivate(view, "writingObject"), Is.SameAs(nextInput));
        }

        private long[] OrderedIds() => Rows("ActiveSchedules").OrderBy(item => (long)Get(item, "sortOrder"))
            .Select(item => (long)Get(item, "id")).ToArray();
        private void Reload()
        {
            planner = Activator.CreateInstance(TypeOf("SchedulePlanner"), manager);
            Invoke(planner, "Load"); Invoke(planner, "ChangeDay", today);
        }
        private long Add(string content)
        {
            Assert.That(Call("TryAddSchedule", content), Is.True);
            return (long)Get(Rows("ActiveSchedules").Last(), "id");
        }
        private object Call(string name, params object[] args) => Invoke(planner, name, args);
        private List<object> Rows(string property) => ((IEnumerable)planner.GetType().GetProperty(property).GetValue(planner))
            .Cast<object>().ToList();
        private static object Invoke(object target, string name, params object[] args) => target.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(target, args);
        private static Type TypeOf(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object New(string name) => Activator.CreateInstance(TypeOf(name));
        private static IList ListOf(Type type) => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static object GetPrivate(object target, string name) => target.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static GameObject Child(GameObject parent, string name, params Type[] components)
        {
            GameObject child = new GameObject(name, components); child.transform.SetParent(parent.transform, false);
            return child;
        }
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static object Progress(string name) => Enum.Parse(TypeOf("ProgressType"), name);
        private static DateTime Parse(string key) => DateTime.ParseExact(key, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

        private sealed class RejectingWriter : IJsonFileWriter
        {
            public bool RejectJournal;
            public string RejectName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json) =>
                !(RejectJournal && Path.GetFileName(path) == "__pending_transaction.json") &&
                Path.GetFileName(path) != RejectName && actual.Write(path, json);
        }
    }
}
