using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Owns planner data and persistence. The scene component only renders it and handles input.
public sealed class SchedulePlanner
{
    private readonly GameManager gameManager;
    private readonly List<Schedule> dataList = new List<Schedule>();
    private readonly List<Schedule> historyLog = new List<Schedule>();
    private RoutineData routineData;
    private SchedulePlannerState plannerState;
    private string currentDayKey;
    private long lastIssuedScheduleId;

    public IReadOnlyList<Schedule> ActiveSchedules => dataList;
    public IReadOnlyList<Schedule> History => historyLog;
    public string LastMessage { get; private set; } = string.Empty;
    public bool NeedsDayRetry { get; private set; }
    public RoutineData Routine => routineData;
    public bool AutomaticCarryOver => plannerState.autoCarryOverIncomplete;
    public bool CompletedItemsCollapsed => plannerState.completedItemsCollapsed;

    public SchedulePlanner(GameManager gameManager)
    {
        this.gameManager = gameManager ?? throw new ArgumentNullException(nameof(gameManager));
    }

    public bool ChangeDay(string dayKey)
    {
        currentDayKey = dayKey;
        LastMessage = string.Empty;
        bool retryActiveSave = NeedsDayRetry;
        NeedsDayRetry = false;
        bool activeChanged = NormalizeAndArchiveOldSchedules();
        ReconcileSuccessfulTodoDays();
        if (gameManager.IsGrowingCharacter)
            gameManager.UnregisterSuccessfulTodoDayIfNoCompletedTodos(currentDayKey, historyLog);
        bool routineChanged = ApplyRoutineInternal();
        bool rewardChanged = ReconcilePendingRewards();
        if ((activeChanged || routineChanged || retryActiveSave) && !SaveActiveSchedules())
            NeedsDayRetry = true;
        return activeChanged || routineChanged || rewardChanged;
    }

    public bool TryAddSchedule(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;
        Schedule schedule = CreateSchedule(content, "manual", string.Empty);
        dataList.Add(schedule);
        if (SaveActiveSchedules()) return true;
        dataList.Remove(schedule);
        LastMessage = "일정을 저장하지 못했습니다.";
        return false;
    }

    public Schedule FindSchedule(long id, bool fromHistory)
    {
        return (fromHistory ? historyLog : dataList).FirstOrDefault(item => item.id == id);
    }

    public bool TryEditSchedule(long id, bool fromHistory, string content)
    {
        Schedule schedule = FindSchedule(id, fromHistory);
        string trimmedContent = (content ?? string.Empty).Trim();
        if (schedule == null || string.IsNullOrEmpty(trimmedContent)) return false;
        string checkpoint = JsonUtility.ToJson(schedule);
        schedule.content = trimmedContent;
        // Today's unpaid completion follows the edited action; closed days keep their snapshot.
        if (fromHistory && schedule.date == currentDayKey && currentDayKey == GameDay.GetKey(DateTime.Now) && !schedule.rewardApplied &&
            schedule.progressType == ProgressType.Successful)
            UpdateRewardClassification(schedule);
        if (fromHistory ? SaveHistory() : SaveActiveSchedules()) return true;
        JsonUtility.FromJsonOverwrite(checkpoint, schedule);
        LastMessage = "수정한 일정을 저장하지 못했습니다.";
        return false;
    }

    public bool TryDeleteSchedule(long id, bool fromHistory)
    {
        Schedule schedule = FindSchedule(id, fromHistory);
        if (schedule == null) return false;
        if (fromHistory)
        {
            bool wasHidden = schedule.hiddenFromHistory;
            schedule.hiddenFromHistory = true;
            if (SaveHistory()) return true;
            schedule.hiddenFromHistory = wasHidden;
        }
        else
        {
            int index = dataList.IndexOf(schedule);
            dataList.RemoveAt(index);
            if (SaveActiveSchedules()) return true;
            dataList.Insert(index, schedule);
        }
        return false;
    }

    public void Load()
    {
        JSONManager jsonManager = gameManager.jsonManager;
        dataList.Clear();
        dataList.AddRange(jsonManager.LoadDataList<Schedule>(Constants.ScheduleData)
            .Where(schedule => schedule != null));

        historyLog.Clear();
        historyLog.AddRange(jsonManager.LoadDataList<Schedule>(Constants.ScheduleLogData)
            .Where(schedule => schedule != null));

        routineData = jsonManager.LoadData<RoutineData>(Constants.RoutineData) ?? new RoutineData();
        if (routineData.items == null)
        {
            routineData.items = new List<string>();
        }

        plannerState = jsonManager.LoadData<SchedulePlannerState>(Constants.SchedulePlannerStateData) ??
                       new SchedulePlannerState();

        ReconcileSuccessfulTodoDays();
        RestoreLegacyStatStreaks();
        // Old saves have no ordering field; retain their original creation order.
        long order = 0;
        foreach (Schedule schedule in dataList.OrderBy(item => item.time))
            if (schedule.sortOrder == 0) schedule.sortOrder = ++order;
    }

    private void ReconcileSuccessfulTodoDays()
    {
        if (!gameManager.IsGrowingCharacter) return;
        foreach (string dayKey in historyLog
                     .Where(schedule => schedule.progressType == ProgressType.Successful &&
                         (schedule.rewardOwnerId == 0 ||
                          (gameManager.curCharacter != null && schedule.rewardOwnerId == gameManager.curCharacter.id)))
                     .Select(schedule => schedule.date)
                     .Where(dayKey => !string.IsNullOrEmpty(dayKey))
                     .Distinct())
        {
            if (!gameManager.RegisterSuccessfulTodoDay(dayKey))
                NeedsDayRetry = true;
        }
    }

    private void RestoreLegacyStatStreaks()
    {
        Character character = gameManager.curCharacter;
        if (character == null || character.lifeMode == CharacterLifeMode.Companion)
        {
            return;
        }

        character.EnsureValidRuntimeData();
        bool changed = false;
        var successfulDaysByStat = historyLog
            .Where(schedule => schedule.progressType == ProgressType.Successful &&
                               (schedule.rewardOwnerId == 0 || schedule.rewardOwnerId == character.id) &&
                               schedule.rewardApplied &&
                               schedule.rewardAmount > 0 &&
                               !string.IsNullOrEmpty(schedule.rewardStat))
            .GroupBy(schedule => schedule.rewardStat == NLPManager.UnclassifiedStat
                ? "discipline" : schedule.rewardStat);

        foreach (var statGroup in successfulDaysByStat)
        {
            if (character.statStreaks.Any(streak => streak.statName == statGroup.Key))
            {
                continue;
            }

            List<DateTime> growthDays = statGroup
                .Select(schedule => ParseDayKey(schedule.date))
                .Where(date => date.HasValue)
                .Select(date => date.Value)
                .Distinct()
                .OrderBy(date => date)
                .ToList();
            if (growthDays.Count == 0)
            {
                continue;
            }

            int consecutiveDays = 1;
            for (int index = 1; index < growthDays.Count; index++)
            {
                consecutiveDays = growthDays[index] == growthDays[index - 1].AddDays(1)
                    ? consecutiveDays + 1
                    : 1;
            }

            character.statStreaks.Add(new StatStreak(statGroup.Key)
            {
                lastGrowthDayKey = growthDays[growthDays.Count - 1].ToString("yyyyMMdd"),
                consecutiveDays = consecutiveDays
            });
            changed = true;
        }

        if (changed)
        {
            gameManager.SaveCurrentCharacter();
        }
    }

    private static DateTime? ParseDayKey(string dayKey)
    {
        DateTime parsedDate;
        return GameDay.TryParseKey(dayKey, out parsedDate)
            ? parsedDate
            : (DateTime?)null;
    }

    private bool NormalizeAndArchiveOldSchedules()
    {
        if (plannerState.autoCarryOverIncomplete)
            return ArchiveAndCarryOverOldSchedules();
        bool activeChanged = false;
        List<Schedule> pendingHistoryEntries = new List<Schedule>();
        HashSet<long> persistedHistoryIds = new HashSet<long>(
            historyLog.Select(schedule => schedule.id));

        foreach (Schedule schedule in dataList)
        {
            DateTime parsedDate;
            if (!GameDay.TryParseKey(schedule.date, out parsedDate))
            {
                schedule.date = currentDayKey;
                activeChanged = true;
            }

            if (string.CompareOrdinal(schedule.date, currentDayKey) >= 0)
            {
                continue;
            }

            if (!persistedHistoryIds.Contains(schedule.id))
            {
                Schedule archivedSchedule = JsonUtility.FromJson<Schedule>(JsonUtility.ToJson(schedule));
                if (IsIncomplete(archivedSchedule))
                    archivedSchedule.progressType = ProgressType.Expired;
                archivedSchedule.resolvedUtcTicks = DateTime.UtcNow.Ticks;
                archivedSchedule.rewardAvailableUtcTicks = 0;
                archivedSchedule.rewardStat = string.Empty;
                archivedSchedule.rewardAmount = 0;
                archivedSchedule.rewardApplied = true;
                historyLog.Add(archivedSchedule);
                pendingHistoryEntries.Add(archivedSchedule);
            }
        }

        if (pendingHistoryEntries.Count > 0)
        {
            if (SaveHistory())
            {
                foreach (Schedule entry in pendingHistoryEntries)
                {
                    persistedHistoryIds.Add(entry.id);
                }
            }
            else
            {
                HashSet<long> pendingIds = new HashSet<long>(
                    pendingHistoryEntries.Select(schedule => schedule.id));
                historyLog.RemoveAll(schedule => pendingIds.Contains(schedule.id));
                NeedsDayRetry = true;
                LastMessage = "지난 일정을 기록으로 옮기지 못했습니다.";
            }
        }

        if (dataList.RemoveAll(schedule => persistedHistoryIds.Contains(schedule.id)) > 0)
        {
            activeChanged = true;
        }

        return activeChanged;
    }

    public bool ReconcilePendingRewards()
    {
        bool historyChanged;
        gameManager.TryApplyScheduleRewards(historyLog, out historyChanged);
        return historyChanged;
    }

    private Schedule CreateSchedule(string content, string sourceType, string sourceKey)
    {
        DateTime now = DateTime.Now;
        Schedule schedule = new Schedule(
            GenerateScheduleId(),
            content.Trim(),
            currentDayKey,
            now.ToString("HHmmss"),
            ProgressType.InProgress);
        schedule.sourceType = sourceType;
        schedule.sourceKey = sourceKey;
        schedule.sortOrder = dataList.Count == 0 ? 1 : dataList.Max(item => item.sortOrder) + 1;
        return schedule;
    }

    private long GenerateScheduleId()
    {
        long candidate = Math.Max(DateTime.UtcNow.Ticks, lastIssuedScheduleId + 1);
        while (dataList.Any(schedule => schedule.id == candidate) ||
               historyLog.Any(schedule => schedule.id == candidate))
        {
            candidate++;
        }

        lastIssuedScheduleId = candidate;
        return candidate;
    }

    public bool TryResolveSchedule(
        long scheduleId,
        ProgressType progressType,
        string rewardStat,
        int rewardAmount)
    {
        LastMessage = string.Empty;
        if (progressType != ProgressType.Successful && progressType != ProgressType.Failed) return false;
        Schedule schedule = FindSchedule(scheduleId, false);
        Schedule existingLog = historyLog.FirstOrDefault(item => item.id == scheduleId);
        if (existingLog != null)
        {
            dataList.RemoveAll(item => item.id == scheduleId);
            SaveActiveSchedules();
            return true;
        }

        if (schedule == null || schedule.progressType != ProgressType.InProgress || schedule.date != currentDayKey)
        {
            return false;
        }

        schedule.progressType = progressType;
        schedule.rewardStat = rewardStat;
        UpdateRewardClassification(schedule);
        schedule.rewardAmount = rewardAmount;
        schedule.streakDays = 0;
        schedule.streakBonus = 0;
        schedule.resolvedUtcTicks = DateTime.UtcNow.Ticks;
        schedule.rewardAvailableUtcTicks = GameDay.GetNextBoundaryUtc(DateTime.Now).Ticks;
        schedule.rewardApplied = rewardAmount <= 0;
        schedule.rewardOwnerId = gameManager.curCharacter == null ? 0 : gameManager.curCharacter.id;
        if (!gameManager.IsGrowingCharacter)
        {
            schedule.rewardAmount = 0;
            schedule.rewardApplied = true;
        }
        historyLog.Add(schedule);

        if (!SaveHistory())
        {
            historyLog.Remove(schedule);
            ResetResolution(schedule);
            return false;
        }

        if (progressType == ProgressType.Successful && gameManager.IsGrowingCharacter)
        {
            if (!gameManager.RegisterSuccessfulTodoDay(schedule.date)) NeedsDayRetry = true;
        }

        dataList.Remove(schedule);
        SaveActiveSchedules();
        LastMessage = progressType == ProgressType.Successful
            ? (gameManager.IsGrowingCharacter
                ? "완료! 보상은 다음 오전 6시에 성장으로 반영됩니다."
                : "완료! 오늘 실천한 일을 기록했습니다.")
            : "실패 기록을 남겼습니다. 스탯은 감소하지 않습니다.";
        return true;
    }

    private static void UpdateRewardClassification(Schedule schedule)
    {
        schedule.rewardStats = schedule.progressType == ProgressType.Successful
            ? DailyGrowthRuleCatalog.GetGrowthStats(schedule.content).ToList()
            : new List<string>();
        if (schedule.rewardStats.Count > 0) schedule.rewardStat = schedule.rewardStats[0];
    }

    private static void ResetResolution(Schedule schedule)
    {
        schedule.progressType = ProgressType.InProgress;
        schedule.rewardStat = string.Empty;
        schedule.rewardStats = new List<string>();
        schedule.rewardAmount = 0;
        schedule.streakDays = 0;
        schedule.streakBonus = 0;
        schedule.resolvedUtcTicks = 0;
        schedule.rewardAvailableUtcTicks = 0;
        schedule.rewardApplied = false;
        schedule.rewardOwnerId = 0;
        schedule.hiddenFromHistory = false;
    }

    public bool CopyYesterday()
    {
        if (plannerState.lastYesterdayImportDayKey == currentDayKey)
        {
            LastMessage = "어제 목록은 오늘 이미 불러왔습니다.";
            return false;
        }

        DateTime currentDate;
        if (!GameDay.TryParseKey(currentDayKey, out currentDate)) return false;
        string yesterdayKey = currentDate.AddDays(-1).ToString("yyyyMMdd");
        List<Schedule> yesterday = historyLog
            .Where(schedule => schedule.date == yesterdayKey && !schedule.hiddenFromHistory)
            .Where(schedule => dataList.All(current =>
                current.date != currentDayKey ||
                current.sourceType != "yesterday" ||
                current.sourceKey != schedule.id.ToString()))
            .OrderBy(schedule => schedule.time)
            .ToList();
        if (yesterday.Count == 0)
        {
            LastMessage = "불러올 어제 기록이 없습니다.";
            return false;
        }

        List<Schedule> addedSchedules = yesterday
            .Select(source => CreateSchedule(source.content, "yesterday", source.id.ToString()))
            .ToList();
        dataList.AddRange(addedSchedules);

        if (!SaveActiveSchedules())
        {
            HashSet<long> addedIds = new HashSet<long>(addedSchedules.Select(schedule => schedule.id));
            dataList.RemoveAll(schedule => addedIds.Contains(schedule.id));
            LastMessage = "어제 일정을 저장하지 못했습니다.";
            return false;
        }

        string previousImportDayKey = plannerState.lastYesterdayImportDayKey;
        plannerState.lastYesterdayImportDayKey = currentDayKey;
        if (!gameManager.jsonManager.SaveData(Constants.SchedulePlannerStateData, plannerState))
        {
            plannerState.lastYesterdayImportDayKey = previousImportDayKey;
        }

        LastMessage = "어제 할 일 " + yesterday.Count + "개를 오늘 목록에 추가했습니다.";
        return true;
    }

    public void SaveTodayAsRoutine()
    {
        List<string> contents = GetTodayContents()
            .Where(content => !string.IsNullOrWhiteSpace(content))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (contents.Count == 0)
        {
            LastMessage = "루틴으로 저장할 오늘 일정이 없습니다.";
            return;
        }

        List<string> previousItems = routineData.items;
        string previousAppliedDayKey = routineData.lastAppliedDayKey;
        routineData.items = contents;
        routineData.lastAppliedDayKey = currentDayKey;
        if (gameManager.jsonManager.SaveData(Constants.RoutineData, routineData))
        {
            LastMessage = "오늘 목록을 하나의 루틴으로 저장했습니다.";
        }
        else
        {
            routineData.items = previousItems;
            routineData.lastAppliedDayKey = previousAppliedDayKey;
            LastMessage = "루틴을 저장하지 못했습니다.";
        }
    }

    public bool ApplyRoutineToday()
    {
        if (routineData.items == null || routineData.items.Count == 0)
        {
            LastMessage = "먼저 오늘 목록을 루틴으로 저장해주세요.";
            return false;
        }

        if (routineData.lastAppliedDayKey == currentDayKey)
        {
            LastMessage = "루틴은 오늘 이미 적용되었습니다.";
            return false;
        }

        List<Schedule> addedSchedules = ApplyRoutineItems();
        if (!SaveAddedRoutineSchedules(addedSchedules))
        {
            return false;
        }

        LastMessage = "루틴 일정 " + addedSchedules.Count + "개를 추가했습니다.";
        return true;
    }

    private bool ApplyRoutineInternal()
    {
        if (routineData == null || routineData.items == null || routineData.items.Count == 0 ||
            routineData.lastAppliedDayKey == currentDayKey || !IsRoutineDay())
        {
            return false;
        }

        List<Schedule> addedSchedules = ApplyRoutineItems();
        return SaveAddedRoutineSchedules(addedSchedules) && addedSchedules.Count > 0;
    }

    private List<Schedule> ApplyRoutineItems()
    {
        HashSet<string> existingContents = new HashSet<string>(
            GetTodayContents(),
            StringComparer.OrdinalIgnoreCase);

        List<Schedule> addedSchedules = new List<Schedule>();
        for (int index = 0; index < routineData.items.Count; index++)
        {
            string content = (routineData.items[index] ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(content) || existingContents.Contains(content))
            {
                continue;
            }

            Schedule addedSchedule = CreateSchedule(content, "routine", index.ToString());
            dataList.Add(addedSchedule);
            addedSchedules.Add(addedSchedule);
            existingContents.Add(content);
        }

        return addedSchedules;
    }

    private bool SaveAddedRoutineSchedules(List<Schedule> addedSchedules)
    {
        if (!SaveActiveSchedules())
        {
            HashSet<long> addedIds = new HashSet<long>(addedSchedules.Select(schedule => schedule.id));
            dataList.RemoveAll(schedule => addedIds.Contains(schedule.id));
            NeedsDayRetry = true;
            LastMessage = "루틴 일정을 저장하지 못했습니다.";
            return false;
        }

        string previousAppliedDayKey = routineData.lastAppliedDayKey;
        routineData.lastAppliedDayKey = currentDayKey;
        if (!gameManager.jsonManager.SaveData(Constants.RoutineData, routineData))
        {
            routineData.lastAppliedDayKey = previousAppliedDayKey;
            NeedsDayRetry = true;
        }

        return true;
    }

    private IEnumerable<string> GetTodayContents()
    {
        return dataList.Where(schedule => schedule.date == currentDayKey)
            .Select(schedule => schedule.content)
            .Concat(historyLog.Where(schedule => schedule.date == currentDayKey && !schedule.hiddenFromHistory)
                .Select(schedule => schedule.content));
    }

    private bool SaveActiveSchedules()
    {
        return gameManager.jsonManager.SaveDataList(Constants.ScheduleData, dataList);
    }

    private bool SaveHistory()
    {
        return gameManager.jsonManager.SaveDataList(Constants.ScheduleLogData, historyLog);
    }

    public IEnumerable<Schedule> GetHistory(string query, string dayKey)
    {
        string normalizedQuery = (query ?? string.Empty).Trim();
        string normalizedDay = (dayKey ?? string.Empty).Trim();
        return historyLog.Where(item => item.date != currentDayKey && !item.hiddenFromHistory)
            .Where(item => normalizedDay.Length == 0 || item.date == normalizedDay)
            .Where(item => normalizedQuery.Length == 0 ||
                (item.content ?? string.Empty).IndexOf(normalizedQuery, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderByDescending(item => item.date).ThenBy(item => item.sortOrder).ThenBy(item => item.time);
    }

    public bool TryMoveSchedule(long id, int direction)
    {
        LastMessage = string.Empty;
        List<Schedule> rows = dataList.Where(item => item.date == currentDayKey)
            .OrderBy(item => item.sortOrder).ThenBy(item => item.time).ToList();
        int index = rows.FindIndex(item => item.id == id);
        int destination = index + Math.Sign(direction);
        if (index < 0 || destination < 0 || destination >= rows.Count || direction == 0) return false;
        Dictionary<long, long> previous = rows.ToDictionary(item => item.id, item => item.sortOrder);
        Schedule moved = rows[index];
        rows.RemoveAt(index);
        rows.Insert(destination, moved);
        for (int row = 0; row < rows.Count; row++) rows[row].sortOrder = row + 1;
        if (SaveActiveSchedules()) return true;
        foreach (Schedule item in rows) item.sortOrder = previous[item.id];
        LastMessage = "순서를 저장하지 못했습니다.";
        return false;
    }

    public bool CanUndoCompletion(long id)
    {
        Schedule item = FindSchedule(id, true);
        Character owner = item == null ? null : gameManager.CharacterDatas?.Find(character =>
            character.id == item.rewardOwnerId);
        if (owner == null && item != null && item.rewardOwnerId == 0) owner = gameManager.curCharacter;
        if (owner != null && owner.processedActivityDayKeys != null &&
            owner.processedActivityDayKeys.Contains(currentDayKey)) return false;
        return item != null && item.date == currentDayKey &&
            item.progressType == ProgressType.Successful && (!item.rewardApplied || item.rewardAmount <= 0) &&
            (item.rewardAvailableUtcTicks == 0 || DateTime.UtcNow.Ticks < item.rewardAvailableUtcTicks);
    }

    public bool TryUndoCompletion(long id)
    {
        if (!CanUndoCompletion(id))
        {
            LastMessage = "오늘 완료한 일은 다음 오전 6시 성장 반영 전에만 되돌릴 수 있습니다.";
            return false;
        }
        Schedule item = FindSchedule(id, true);
        string previous = JsonUtility.ToJson(item);
        int historyIndex = historyLog.IndexOf(item);
        historyLog.Remove(item);
        ResetResolution(item);
        dataList.Add(item);
        if (!SaveUndoWithActivityDays())
        {
            dataList.Remove(item);
            JsonUtility.FromJsonOverwrite(previous, item);
            historyLog.Insert(historyIndex, item);
            LastMessage = "완료 되돌리기를 저장하지 못했습니다.";
            return false;
        }
        LastMessage = "완료를 되돌렸습니다.";
        return true;
    }

    public bool TrySetIncompleteStatus(long id, bool fromHistory, ProgressType status)
    {
        LastMessage = string.Empty;
        if (status == ProgressType.CarriedOver) return TryCarryOver(id, fromHistory);
        if (status != ProgressType.InProgress && status != ProgressType.Cancelled) return false;
        Schedule item = FindSchedule(id, fromHistory);
        if (item == null || item.progressType == ProgressType.Successful ||
            item.progressType == ProgressType.CarriedOver) return false;
        if (status == ProgressType.InProgress)
        {
            if (fromHistory && item.date == currentDayKey)
                return RestoreTodayIncomplete(item);
            ProgressType previous = item.progressType;
            item.progressType = fromHistory ? ProgressType.Expired : ProgressType.InProgress;
            if (fromHistory ? SaveHistory() : SaveActiveSchedules())
            { LastMessage = "미완료로 유지합니다."; return true; }
            item.progressType = previous;
            LastMessage = "미완료 상태를 저장하지 못했습니다.";
            return false;
        }
        if (fromHistory)
        {
            ProgressType previous = item.progressType;
            item.progressType = ProgressType.Cancelled;
            if (SaveHistory()) { LastMessage = "일정을 취소했습니다."; return true; }
            item.progressType = previous;
            LastMessage = "취소 기록을 저장하지 못했습니다.";
            return false;
        }
        int index = dataList.IndexOf(item);
        string snapshot = JsonUtility.ToJson(item);
        dataList.Remove(item);
        item.progressType = ProgressType.Cancelled;
        item.rewardApplied = true;
        item.resolvedUtcTicks = DateTime.UtcNow.Ticks;
        historyLog.Add(item);
        if (SaveScheduleLists()) { LastMessage = "일정을 취소했습니다."; return true; }
        historyLog.Remove(item);
        JsonUtility.FromJsonOverwrite(snapshot, item);
        dataList.Insert(index, item);
        LastMessage = "취소 기록을 저장하지 못했습니다.";
        return false;
    }

    public bool TryCarryOver(long id, bool fromHistory)
    {
        Schedule item = FindSchedule(id, fromHistory);
        if (item == null || item.progressType == ProgressType.Successful ||
            item.progressType == ProgressType.Cancelled || item.progressType == ProgressType.CarriedOver ||
            string.CompareOrdinal(item.date, currentDayKey) > 0)
            return false;
        string previous = JsonUtility.ToJson(item);
        int index = dataList.IndexOf(item);
        Schedule carried = CreateSchedule(item.content, "carryover", item.id.ToString());
        DateTime date;
        if (item.date == currentDayKey && GameDay.TryParseKey(currentDayKey, out date))
            carried.date = date.AddDays(1).ToString("yyyyMMdd");
        item.progressType = ProgressType.CarriedOver;
        item.rewardApplied = true;
        item.resolvedUtcTicks = DateTime.UtcNow.Ticks;
        if (!fromHistory) { dataList.Remove(item); historyLog.Add(item); }
        dataList.Add(carried);
        if (SaveScheduleLists())
        {
            LastMessage = carried.date == currentDayKey ? "오늘 목록으로 이월했습니다." : "내일 목록으로 이월했습니다.";
            return true;
        }
        dataList.Remove(carried);
        JsonUtility.FromJsonOverwrite(previous, item);
        if (!fromHistory) { historyLog.Remove(item); dataList.Insert(index, item); }
        LastMessage = "이월 일정을 저장하지 못했습니다.";
        return false;
    }

    public bool TryUpdateRoutine(string name, IEnumerable<string> items, int weekdayMask)
    {
        if (weekdayMask <= 0 || (weekdayMask & ~127) != 0) { LastMessage = "루틴 요일을 하나 이상 선택해주세요."; return false; }
        RoutineData previous = routineData;
        routineData = new RoutineData
        {
            name = string.IsNullOrWhiteSpace(name) ? "나의 루틴" : name.Trim(),
            items = (items ?? Enumerable.Empty<string>()).Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            weekdayMask = weekdayMask,
            lastAppliedDayKey = previous.lastAppliedDayKey
        };
        if (gameManager.jsonManager.SaveData(Constants.RoutineData, routineData))
        { LastMessage = "루틴 항목과 요일을 저장했습니다."; return true; }
        routineData = previous;
        LastMessage = "루틴을 저장하지 못했습니다.";
        return false;
    }

    public bool TrySetAutomaticCarryOver(bool enabled)
    {
        bool previous = plannerState.autoCarryOverIncomplete;
        plannerState.autoCarryOverIncomplete = enabled;
        if (gameManager.jsonManager.SaveData(Constants.SchedulePlannerStateData, plannerState)) return true;
        plannerState.autoCarryOverIncomplete = previous;
        LastMessage = "이월 규칙을 저장하지 못했습니다.";
        return false;
    }

    public bool TrySetCompletedItemsCollapsed(bool collapsed)
    {
        bool previous = plannerState.completedItemsCollapsed;
        plannerState.completedItemsCollapsed = collapsed;
        if (gameManager.jsonManager.SaveData(Constants.SchedulePlannerStateData, plannerState)) return true;
        plannerState.completedItemsCollapsed = previous;
        LastMessage = "완료 항목 접기 설정을 저장하지 못했습니다.";
        return false;
    }

    private bool IsRoutineDay()
    {
        DateTime date;
        return GameDay.TryParseKey(currentDayKey, out date) &&
            (routineData.weekdayMask & (1 << (int)date.DayOfWeek)) != 0;
    }

    private bool SaveScheduleLists()
    {
        return gameManager.jsonManager.SaveBatch(
            JsonSaveEntry.List(Constants.ScheduleData, dataList),
            JsonSaveEntry.List(Constants.ScheduleLogData, historyLog));
    }

    private bool SaveUndoWithActivityDays()
    {
        var previousDays = new Dictionary<Character, List<string>>();
        foreach (Character character in gameManager.CharacterDatas ?? new List<Character>())
        {
            if (character == null || character.lifeMode == CharacterLifeMode.Companion) continue;
            character.EnsureValidRuntimeData();
            if (character.processedActivityDayKeys.Contains(currentDayKey) ||
                !character.successfulTodoDayKeys.Contains(currentDayKey)) continue;
            bool hasCompletion = historyLog.Any(row => row.date == currentDayKey &&
                row.progressType == ProgressType.Successful && (row.rewardOwnerId == character.id ||
                row.rewardOwnerId == 0 && character == gameManager.curCharacter));
            if (hasCompletion) continue;
            previousDays[character] = new List<string>(character.successfulTodoDayKeys);
            character.successfulTodoDayKeys.Remove(currentDayKey);
        }
        bool saved = gameManager.jsonManager.SaveBatch(
            JsonSaveEntry.List(Constants.CharacterData, gameManager.CharacterDatas),
            JsonSaveEntry.List(Constants.ScheduleData, dataList),
            JsonSaveEntry.List(Constants.ScheduleLogData, historyLog));
        if (!saved)
        {
            foreach (var previous in previousDays)
                previous.Key.successfulTodoDayKeys = previous.Value;
            return false;
        }
        if (previousDays.Count > 0) gameManager.NotifyCharacterDataChanged();
        return true;
    }

    private bool RestoreTodayIncomplete(Schedule item)
    {
        string snapshot = JsonUtility.ToJson(item);
        int historyIndex = historyLog.IndexOf(item);
        historyLog.Remove(item);
        ResetResolution(item);
        dataList.Add(item);
        if (SaveScheduleLists())
        { LastMessage = "오늘 목록에 미완료로 복원했습니다."; return true; }
        dataList.Remove(item);
        JsonUtility.FromJsonOverwrite(snapshot, item);
        historyLog.Insert(historyIndex, item);
        LastMessage = "미완료 복원을 저장하지 못했습니다.";
        return false;
    }

    private static bool IsIncomplete(Schedule item)
    {
        return item.progressType == ProgressType.InProgress ||
            item.progressType == ProgressType.Failed || item.progressType == ProgressType.Expired;
    }

    private bool ArchiveAndCarryOverOldSchedules()
    {
        bool normalized = false;
        foreach (Schedule item in dataList)
        {
            DateTime parsed;
            if (GameDay.TryParseKey(item.date, out parsed)) continue;
            item.date = currentDayKey;
            normalized = true;
        }
        List<Schedule> old = dataList.Where(item => string.CompareOrdinal(item.date, currentDayKey) < 0).ToList();
        if (old.Count == 0) return normalized;
        List<Schedule> activeBefore = new List<Schedule>(dataList);
        List<Schedule> historyBefore = new List<Schedule>(historyLog);
        foreach (Schedule item in old)
        {
            dataList.Remove(item);
            if (historyLog.Any(row => row.id == item.id)) continue;
            Schedule archived = JsonUtility.FromJson<Schedule>(JsonUtility.ToJson(item));
            bool carry = IsIncomplete(item);
            if (carry) archived.progressType = ProgressType.CarriedOver;
            archived.rewardApplied = true;
            archived.resolvedUtcTicks = DateTime.UtcNow.Ticks;
            historyLog.Add(archived);
            if (carry) dataList.Add(CreateSchedule(item.content, "carryover", item.id.ToString()));
        }
        if (SaveScheduleLists()) return true;
        dataList.Clear(); dataList.AddRange(activeBefore);
        historyLog.Clear(); historyLog.AddRange(historyBefore);
        NeedsDayRetry = true;
        LastMessage = "미완료 자동 이월을 저장하지 못했습니다.";
        return false;
    }

}
