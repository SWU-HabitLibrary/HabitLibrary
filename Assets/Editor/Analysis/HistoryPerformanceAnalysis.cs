using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

// Synthetic data only. Run from batch mode without opening the player's save directory.
public static class HistoryPerformanceAnalysis
{
    private const string Output = "Logs/HistoryPerformanceAnalysis-2026-10-25.json";
    private const string PrefabPath = "Assets/Prefebs/Schedules/Item_Schedule_Blue.prefab";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Serializable] public sealed class Measurement
    {
        public string operation;
        public int records;
        public int resultCount;
        public int repetitions;
        public double medianMilliseconds;
        public double maximumMilliseconds;
        public long managedBytesBefore;
        public long managedBytesAfter;
        public long managedHeapDeltaBytes;
        public long serializedBytes;
        public bool correct;
        public string note;
    }

    [Serializable] public sealed class Run
    {
        public string revision;
        public string utc;
        public List<Measurement> measurements = new List<Measurement>();
        public int checks;
        public bool passed;
    }

    [Serializable] public sealed class Report
    {
        public string analysisDate = "2026-10-25";
        public string environment;
        public string methodology;
        public string limitations;
        public List<Run> runs = new List<Run>();
    }

    public static void RunBefore() { Execute("before"); }
    public static void RunAfter() { Execute("after"); }

    private static void Execute(string revision)
    {
        string output = Path.GetFullPath(Output);
        var report = revision == "after" && File.Exists(output)
            ? JsonUtility.FromJson<Report>(File.ReadAllText(output)) : new Report();
        report.environment = "Unity " + Application.unityVersion + "; " + SystemInfo.operatingSystem +
            "; " + SystemInfo.processorType + "; Editor batch mode; " +
            SystemInfo.systemMemorySize + " MB system memory";
        report.methodology = "Synthetic mixed statuses across 1,826 days, today excluded and 1/17 hidden. " +
            "1 warmup, query median of 5 runs; atomic JSON save/load median of 3 runs. " +
            "UI uses the existing blue row prefab in a temporary Canvas, at most 1,000 rows. " +
            "Managed delta is GC.GetTotalMemory(false), not allocated bytes or peak process RAM.";
        report.limitations = "Editor CPU timings are not iPhone FPS, scrolling latency or device memory. " +
            "No 10k/50k full UI instantiation; JSON uses a fresh OS temporary directory. " +
            "Planner.Load uses a companion character to isolate record loading from growth/reconciliation.";
        var run = new Run { revision = revision, utc = DateTime.UtcNow.ToString("O") };
        var directory = Path.Combine(Path.GetTempPath(), "HabitLibraryHistoryAnalysis", Guid.NewGuid().ToString("N"));
        GameObject host = null;
        try
        {
            Directory.CreateDirectory(directory);
            host = new GameObject("Synthetic history analysis") { hideFlags = HideFlags.HideAndDontSave };
            host.SetActive(false);
            var manager = host.AddComponent<GameManager>();
            manager.curCharacter = new Character(91, "Synthetic", "소녀", 10) { lifeMode = CharacterLifeMode.Companion };
            manager.CharacterDatas = new List<Character> { manager.curCharacter };
            manager.jsonManager = new JSONManager(directory);
            string today = "20261025";

            foreach (int count in new[] { 1000, 10000, 50000 })
            {
                List<Schedule> data = Generate(count, today);
                var planner = new SchedulePlanner(manager);
                Inject(planner, data, today);
                string selectedDay = data[count / 2].date;
                MeasureQuery(run, planner, data, "history-all-sort", "", "", today);
                MeasureQuery(run, planner, data, "history-search-mixed-case", "  wAlK  ", "", today);
                MeasureQuery(run, planner, data, "history-day-filter", "", " " + selectedDay + " ", today);
                MeasureQuery(run, planner, data, "history-search-and-day", "READ", selectedDay, today);
                if (revision == "after")
                    MeasureQuery(run, planner, data, "history-search-and-day-hit",
                        data[count / 2].content.Split(' ')[0], selectedDay, today);

                List<Schedule> loaded = null;
                var save = Measure("json-atomic-save", count, 3, () =>
                {
                    Require(manager.jsonManager.SaveDataList("ScheduleLog", data), "Synthetic save failed");
                    return data.Count;
                });
                save.serializedBytes = new FileInfo(Path.Combine(directory, "ScheduleLog.json")).Length;
                save.correct = true;
                save.note = "Includes JSON serialization, Flush(true), replacement and one backup.";
                run.measurements.Add(save);

                var load = Measure("json-load", count, 3, () =>
                {
                    loaded = manager.jsonManager.LoadDataList<Schedule>("ScheduleLog");
                    return loaded.Count;
                });
                load.correct = SameRecords(data, loaded);
                Require(load.correct, "JSON lost, duplicated or changed records");
                load.serializedBytes = save.serializedBytes;
                run.measurements.Add(load);
                run.checks++;

                var plannerLoad = Measure("planner-load-records", count, 3, () =>
                {
                    var restored = new SchedulePlanner(manager);
                    restored.Load();
                    Require(SameRecords(data, restored.History), "Planner load changed history");
                    return restored.History.Count;
                });
                plannerLoad.correct = true;
                plannerLoad.note = "Companion mode skips character growth, activity-day registration and legacy-streak migration.";
                run.measurements.Add(plannerLoad);
                run.checks++;

                if (count == 1000)
                {
                    run.measurements.Add(MeasureUi(manager, data.Take(100).ToList(), today, false));
                    run.measurements.Add(MeasureUi(manager, data, today, false));
                    run.checks += 2;
                }
                if (count == 50000)
                {
                    run.measurements.Add(MeasureUi(manager, data, today, true));
                    run.checks++;
                }
            }
            run.passed = run.measurements.All(item => item.correct);
            report.runs.RemoveAll(item => item.revision == revision);
            report.runs.Add(run);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonUtility.ToJson(report, true));
            Debug.Log("HISTORY_PERFORMANCE_ANALYSIS " + revision + " passed=" + run.passed +
                " checks=" + run.checks + " output=" + output);
            Require(run.passed, "History analysis failed");
        }
        finally
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            string expectedParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "HabitLibraryHistoryAnalysis"));
            string cleanup = Path.GetFullPath(directory);
            if (!cleanup.StartsWith(expectedParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to clean an unexpected analysis directory");
            if (Directory.Exists(cleanup)) Directory.Delete(cleanup, true);
        }
    }

    private static List<Schedule> Generate(int count, string today)
    {
        var result = new List<Schedule>(count);
        DateTime reference = DateTime.ParseExact(today, "yyyyMMdd", CultureInfo.InvariantCulture);
        string[] contents = { "Walk 산책", "Read 독서", "정리 routine", "친구에게 연락", "운동 practice", "study 공부" };
        for (int index = 0; index < count; index++)
        {
            // Deliberately unsorted input with repeated dates and sort-order ties.
            int day = (index * 37) % 1826;
            result.Add(new Schedule(index + 1, contents[index % contents.Length] + " #" + (index + 1),
                reference.AddDays(-day).ToString("yyyyMMdd"), (index % 24).ToString("D2") + ":" + (index % 60).ToString("D2"),
                (ProgressType)(index % 6))
            {
                sortOrder = index % 7,
                hiddenFromHistory = index % 17 == 0,
                rewardApplied = true,
                rewardOwnerId = 91,
                sourceType = "synthetic"
            });
        }
        return result;
    }

    private static void Inject(SchedulePlanner planner, List<Schedule> data, string today)
    {
        ((List<Schedule>)typeof(SchedulePlanner).GetField("historyLog", Private).GetValue(planner)).AddRange(data);
        typeof(SchedulePlanner).GetField("currentDayKey", Private).SetValue(planner, today);
        typeof(SchedulePlanner).GetField("plannerState", Private).SetValue(planner, new SchedulePlannerState());
    }

    private static void MeasureQuery(Run run, SchedulePlanner planner, List<Schedule> data,
        string operation, string query, string day, string today)
    {
        // Independent imperative predicate plus comparer verifies complete ordered IDs, not only counts.
        string trimmedQuery = query.Trim();
        string trimmedDay = day.Trim();
        var expected = new List<Schedule>();
        foreach (Schedule item in data)
        {
            if (item.date == today || item.hiddenFromHistory) continue;
            if (trimmedDay.Length != 0 && item.date != trimmedDay) continue;
            if (trimmedQuery.Length != 0 && item.content.IndexOf(trimmedQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
            expected.Add(item);
        }
        expected.Sort((left, right) =>
        {
            int compared = StringComparer.Ordinal.Compare(right.date, left.date);
            if (compared != 0) return compared;
            compared = left.sortOrder.CompareTo(right.sortOrder);
            if (compared != 0) return compared;
            compared = StringComparer.Ordinal.Compare(left.time, right.time);
            // Generated IDs increase with source position, preserving stable input ties.
            return compared != 0 ? compared : left.id.CompareTo(right.id);
        });
        List<Schedule> actual = null;
        Measurement measurement = Measure(operation, data.Count, 5, () =>
        {
            actual = planner.GetHistory(query, day).ToList();
            return actual.Count;
        });
        measurement.correct = expected.Select(item => item.id).SequenceEqual(actual.Select(item => item.id)) &&
            actual.Select(item => item.id).Distinct().Count() == actual.Count;
        Require(measurement.correct, operation + " changed membership/order or duplicated IDs");
        run.measurements.Add(measurement);
        run.checks++;
    }

    private static Measurement Measure(string operation, int records, int repetitions, Func<int> action)
    {
        action();
        GC.Collect();
        long before = GC.GetTotalMemory(true);
        var elapsed = new List<double>(repetitions);
        int result = 0;
        for (int index = 0; index < repetitions; index++)
        {
            var timer = Stopwatch.StartNew();
            result = action();
            timer.Stop();
            elapsed.Add(timer.Elapsed.TotalMilliseconds);
        }
        long after = GC.GetTotalMemory(false);
        elapsed.Sort();
        return new Measurement
        {
            operation = operation, records = records, resultCount = result, repetitions = repetitions,
            medianMilliseconds = Math.Round(elapsed[elapsed.Count / 2], 3),
            maximumMilliseconds = Math.Round(elapsed[elapsed.Count - 1], 3),
            managedBytesBefore = before, managedBytesAfter = after, managedHeapDeltaBytes = after - before
        };
    }

    private static Measurement MeasureUi(GameManager manager, List<Schedule> data, string today, bool sampleOnly)
    {
        GameObject canvasObject = null;
        try
        {
            var planner = new SchedulePlanner(manager);
            Inject(planner, data, today);
            canvasObject = new GameObject("Synthetic history Canvas", typeof(RectTransform), typeof(Canvas));
            canvasObject.hideFlags = HideFlags.HideAndDontSave;
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var viewObject = new GameObject("Synthetic history view");
            viewObject.transform.SetParent(canvasObject.transform, false);
            var view = viewObject.AddComponent<ScheduleManager>();
            view.enabled = false;
            var content = new GameObject("Synthetic contents", typeof(RectTransform), typeof(VerticalLayoutGroup));
            content.transform.SetParent(canvasObject.transform, false);
            content.GetComponent<VerticalLayoutGroup>().spacing = 55f;
            content.GetComponent<VerticalLayoutGroup>().childControlHeight = false;
            content.GetComponent<VerticalLayoutGroup>().childForceExpandHeight = false;
            var title = new GameObject("Synthetic title", typeof(RectTransform), typeof(Text));
            title.transform.SetParent(canvasObject.transform, false);
            title.GetComponent<Text>().font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            view.scheduleTitle = title;
            view.ScheduleContents = content;
            view.ScheduleItem = new[] { AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) };
            Require(view.ScheduleItem[0] != null, "Actual schedule prefab was not found");
            typeof(ScheduleManager).GetField("planner", Private).SetValue(view, planner);
            typeof(ScheduleManager).GetField("currentDayKey", Private).SetValue(view, today);
            List<Schedule> expected = planner.GetHistory("", "").ToList();
            if (sampleOnly) expected = expected.Take(1000).ToList();
            // One cold construction: repeated destruction would mix delayed Destroy costs into Editor measurement.
            GC.Collect();
            long before = GC.GetTotalMemory(true);
            var timer = Stopwatch.StartNew();
            if (sampleOnly)
            {
                MethodInfo add = typeof(ScheduleManager).GetMethod("AddScheduleItem", Private);
                foreach (Schedule row in expected) add.Invoke(view, new object[] { row, true });
                typeof(ScheduleManager).GetMethod("AdjustBottom", Private).Invoke(view, null);
            }
            else view.ShowHistory();
            Canvas.ForceUpdateCanvases();
            timer.Stop();
            var rows = content.GetComponentsInChildren<ScheduleItem>(true);
            bool correct = rows.Select(row => row.scheduleId).SequenceEqual(expected.Select(row => row.id));
            Require(correct, "UI history membership/order differs from planner result");
            return new Measurement
            {
                operation = sampleOnly ? "ui-bind-first-1000-from-history" : "ui-history-full-build",
                records = data.Count, resultCount = rows.Length, repetitions = 1,
                medianMilliseconds = Math.Round(timer.Elapsed.TotalMilliseconds, 3),
                maximumMilliseconds = Math.Round(timer.Elapsed.TotalMilliseconds, 3),
                managedBytesBefore = before, managedBytesAfter = GC.GetTotalMemory(false),
                managedHeapDeltaBytes = GC.GetTotalMemory(false) - before, correct = correct,
                note = sampleOnly
                    ? "Only the first 1,000 rows bound against the complete 50k planner; includes layout, excludes headers and query time."
                    : "Actual ScheduleManager.ShowHistory with date headers and layout; one cold sample, existing blue prefab."
            };
        }
        finally { if (canvasObject != null) UnityEngine.Object.DestroyImmediate(canvasObject); }
    }

    private static bool SameRecords(IReadOnlyList<Schedule> expected, IReadOnlyList<Schedule> actual)
    {
        if (actual == null || expected.Count != actual.Count) return false;
        for (int index = 0; index < expected.Count; index++)
            if (JsonUtility.ToJson(expected[index]) != JsonUtility.ToJson(actual[index])) return false;
        return actual.Select(item => item.id).Distinct().Count() == actual.Count;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
