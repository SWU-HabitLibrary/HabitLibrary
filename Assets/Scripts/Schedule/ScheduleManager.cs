using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class ScheduleManager : MonoBehaviour
{
    private const int DayBoundaryHour = 6;

    public GameObject scheduleTitle;
    public GameObject ScheduleContents;
    public GameObject[] ScheduleItem;
    public GameObject ScheduleAddItem;
    public ScrollRect scrollRect;
    public GameObject EditPanel;

    private readonly List<Schedule> dataList = new List<Schedule>();
    private readonly List<Schedule> historyLog = new List<Schedule>();
    private RoutineData routineData;
    private SchedulePlannerState plannerState;
    private ScheduleView currentView = ScheduleView.Today;
    private string currentDayKey;
    private string statusMessage;
    private float statusMessageUntil;
    private float nextDayCheck;
    private long editingScheduleId;
    private GameObject editingScheduleObject;
    private bool editingHistory;
    private GameObject addButtonObject;

    private enum ScheduleView
    {
        Today,
        History
    }

    private void Start()
    {
        BuildToolbar();
        LoadPlannerData();
        EnsureCurrentDay(true);
    }

    private void Update()
    {
        if (!string.IsNullOrEmpty(statusMessage) && Time.unscaledTime >= statusMessageUntil)
        {
            statusMessage = string.Empty;
            UpdateScheduleTitle();
        }

        if (Time.unscaledTime < nextDayCheck)
        {
            return;
        }

        nextDayCheck = Time.unscaledTime + 30f;
        string dayKey = GetCurrentDayKey();
        if (dayKey != currentDayKey)
        {
            EnsureCurrentDay(false);
            return;
        }

        if (ReconcilePendingRewards())
        {
            UpdateScheduleTitle();
        }
    }

    private void LoadPlannerData()
    {
        JSONManager jsonManager = GameManager.Instance.jsonManager;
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
    }

    private void ReconcileSuccessfulTodoDays()
    {
        if (GameManager.Instance == null)
        {
            return;
        }

        foreach (string dayKey in historyLog
                     .Where(schedule => schedule.progressType == ProgressType.Successful)
                     .Select(schedule => schedule.date)
                     .Where(dayKey => !string.IsNullOrEmpty(dayKey))
                     .Distinct())
        {
            GameManager.Instance.RegisterSuccessfulTodoDay(dayKey);
        }
    }

    private void RestoreLegacyStatStreaks()
    {
        Character character = GameManager.Instance.curCharacter;
        if (character == null)
        {
            return;
        }

        character.EnsureValidRuntimeData();
        bool changed = false;
        var successfulDaysByStat = historyLog
            .Where(schedule => schedule.progressType == ProgressType.Successful &&
                               schedule.rewardApplied &&
                               schedule.rewardAmount > 0 &&
                               !string.IsNullOrEmpty(schedule.rewardStat))
            .GroupBy(schedule => NormalizeRewardStat(schedule.rewardStat));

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
            GameManager.Instance.SaveCurrentCharacter();
        }
    }

    private static DateTime? ParseDayKey(string dayKey)
    {
        DateTime parsedDate;
        return DateTime.TryParseExact(
            dayKey,
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsedDate)
            ? parsedDate
            : (DateTime?)null;
    }

    private static string NormalizeRewardStat(string statName)
    {
        return statName == NLPManager.UnclassifiedStat ? "discipline" : statName;
    }

    private void EnsureCurrentDay(bool initialLoad)
    {
        currentDayKey = GetCurrentDayKey();
        bool activeChanged = NormalizeAndArchiveOldSchedules();
        bool routineChanged = ApplyRoutineInternal();
        bool rewardChanged = ReconcilePendingRewards();

        if (activeChanged || routineChanged)
        {
            SaveActiveSchedules();
        }

        if (initialLoad || activeChanged || routineChanged || rewardChanged)
        {
            RebuildScheduleBoard();
        }

        UpdateScheduleTitle();
    }

    private bool NormalizeAndArchiveOldSchedules()
    {
        bool activeChanged = false;
        List<Schedule> pendingHistoryEntries = new List<Schedule>();
        HashSet<long> persistedHistoryIds = new HashSet<long>(
            historyLog.Select(schedule => schedule.id));

        foreach (Schedule schedule in dataList)
        {
            if (string.IsNullOrEmpty(schedule.date) || schedule.date.Length != 8)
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
                SetStatus("지난 일정을 기록으로 옮기지 못했습니다.");
            }
        }

        if (dataList.RemoveAll(schedule => persistedHistoryIds.Contains(schedule.id)) > 0)
        {
            activeChanged = true;
        }

        return activeChanged;
    }

    private bool ReconcilePendingRewards()
    {
        bool historyChanged = false;
        long nowTicks = DateTime.UtcNow.Ticks;

        foreach (Schedule schedule in historyLog
                     .Where(schedule => !schedule.rewardApplied)
                     .OrderBy(schedule => schedule.date)
                     .ThenBy(schedule => schedule.resolvedUtcTicks))
        {
            if (schedule.rewardAmount <= 0 || string.IsNullOrEmpty(schedule.rewardStat))
            {
                schedule.rewardApplied = true;
                historyChanged = true;
                continue;
            }

            if (schedule.rewardAvailableUtcTicks > nowTicks)
            {
                continue;
            }

            int streakDays;
            int streakBonus;
            if (GameManager.Instance.ApplyScheduleReward(
                    schedule.id,
                    schedule.rewardStat,
                    schedule.rewardAmount,
                    schedule.date,
                    out streakDays,
                    out streakBonus))
            {
                schedule.streakDays = streakDays;
                schedule.streakBonus = streakBonus;
                schedule.rewardApplied = true;
                historyChanged = true;
            }
        }

        if (historyChanged)
        {
            SaveHistory();
        }

        return historyChanged;
    }

    private void UpdateScheduleTitle()
    {
        if (scheduleTitle == null)
        {
            return;
        }

        Text titleText = scheduleTitle.GetComponent<Text>();
        if (titleText == null)
        {
            return;
        }

        if (!string.IsNullOrEmpty(statusMessage))
        {
            titleText.text = statusMessage;
            return;
        }

        int pendingRewards = historyLog.Count(schedule =>
            !schedule.rewardApplied && schedule.rewardAmount > 0);
        if (currentView == ScheduleView.History)
        {
            titleText.text = "지난 기록 · 날짜별로 모아보기";
            return;
        }

        DateTime date = GetCurrentGameDate();
        titleText.text = date.ToString("M월 d일 dddd", new CultureInfo("ko-KR")) +
                         (pendingRewards > 0 ? "   ·   내일 성장 " + pendingRewards + "개" : string.Empty);
    }

    private void RebuildScheduleBoard()
    {
        ClearScheduleBoard();
        if (currentView == ScheduleView.Today)
        {
            BuildTodayBoard();
        }
        else
        {
            BuildHistoryBoard();
        }

        if (addButtonObject != null)
        {
            addButtonObject.SetActive(currentView == ScheduleView.Today);
        }

        AdjustBottom();
        ScrollToTop();
    }

    private void ClearScheduleBoard()
    {
        if (ScheduleContents == null)
        {
            return;
        }

        foreach (Transform child in ScheduleContents.transform)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private void BuildTodayBoard()
    {
        List<Schedule> activeToday = dataList
            .Where(schedule => schedule.date == currentDayKey)
            .OrderBy(schedule => schedule.time)
            .ToList();
        foreach (Schedule schedule in activeToday)
        {
            AddActiveScheduleItem(schedule);
        }

        List<Schedule> completedToday = historyLog
            .Where(schedule => schedule.date == currentDayKey && !schedule.hiddenFromHistory)
            .OrderBy(schedule => schedule.time)
            .ToList();
        if (completedToday.Count > 0)
        {
            AddDateHeader("오늘의 기록");
            foreach (Schedule schedule in completedToday)
            {
                AddHistoryScheduleItem(schedule);
            }
        }

        if (activeToday.Count == 0 && completedToday.Count == 0)
        {
            AddDateHeader("오늘 할 일을 추가해보세요.");
        }
    }

    private void BuildHistoryBoard()
    {
        List<Schedule> pastSchedules = historyLog
            .Where(schedule => schedule.date != currentDayKey && !schedule.hiddenFromHistory)
            .OrderByDescending(schedule => schedule.date)
            .ThenBy(schedule => schedule.time)
            .ToList();

        if (pastSchedules.Count == 0)
        {
            AddDateHeader("아직 지난 기록이 없습니다.");
            return;
        }

        string previousDate = null;
        foreach (Schedule schedule in pastSchedules)
        {
            if (schedule.date != previousDate)
            {
                previousDate = schedule.date;
                AddDateHeader(FormatDateHeader(previousDate));
            }

            AddHistoryScheduleItem(schedule);
        }
    }

    private void AddActiveScheduleItem(Schedule schedule)
    {
        GameObject newScheduleItem = InstantiateScheduleItem();
        if (newScheduleItem == null)
        {
            return;
        }

        Text scheduleText = newScheduleItem.transform.GetChild(0).GetComponent<Text>();
        scheduleText.text = schedule.content;
        long scheduleId = schedule.id;
        newScheduleItem.transform.GetChild(1).GetComponent<Button>().onClick
            .AddListener(() => OpenEditMenu(scheduleId, newScheduleItem, false));

        ScheduleItem itemComponent = newScheduleItem.GetComponent<ScheduleItem>();
        if (itemComponent != null)
        {
            itemComponent.scheduleId = scheduleId;
        }
    }

    private void AddHistoryScheduleItem(Schedule schedule)
    {
        GameObject newScheduleItem = InstantiateScheduleItem();
        if (newScheduleItem == null)
        {
            return;
        }

        ScheduleItem itemComponent = newScheduleItem.GetComponent<ScheduleItem>();
        if (itemComponent != null)
        {
            itemComponent.enabled = false;
        }

        Text scheduleText = newScheduleItem.transform.GetChild(0).GetComponent<Text>();
        scheduleText.text = FormatHistoryContent(schedule);
        long scheduleId = schedule.id;
        newScheduleItem.transform.GetChild(1).GetComponent<Button>().onClick
            .AddListener(() => OpenEditMenu(scheduleId, newScheduleItem, true));

        if (newScheduleItem.transform.childCount > 2)
        {
            newScheduleItem.transform.GetChild(2).gameObject.SetActive(false);
        }
        if (newScheduleItem.transform.childCount > 3)
        {
            newScheduleItem.transform.GetChild(3).gameObject.SetActive(false);
        }
    }

    private GameObject InstantiateScheduleItem()
    {
        if (ScheduleContents == null || ScheduleItem == null || ScheduleItem.Length == 0)
        {
            Debug.LogError("No schedule item prefab is configured.");
            return null;
        }

        int randomNumber = UnityEngine.Random.Range(0, ScheduleItem.Length);
        return Instantiate(ScheduleItem[randomNumber], ScheduleContents.transform);
    }

    private void AddDateHeader(string label)
    {
        if (ScheduleContents == null)
        {
            return;
        }

        GameObject header = new GameObject(
            "DateHeader",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Text));
        header.transform.SetParent(ScheduleContents.transform, false);
        RectTransform rect = header.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(1100f, 80f);

        Text text = header.GetComponent<Text>();
        Text titleTemplate = scheduleTitle == null ? null : scheduleTitle.GetComponent<Text>();
        if (titleTemplate != null)
        {
            text.font = titleTemplate.font;
            text.color = titleTemplate.color;
        }
        text.fontSize = 32;
        text.alignment = TextAnchor.MiddleLeft;
        text.text = label;
        text.raycastTarget = false;
    }

    public void TouchWriteButton()
    {
        if (currentView != ScheduleView.Today)
        {
            ShowToday();
        }

        if (ScheduleAddItem == null || ScheduleContents == null)
        {
            return;
        }

        GameObject newScheduleItem = Instantiate(ScheduleAddItem, ScheduleContents.transform);
        newScheduleItem.transform.SetAsFirstSibling();
        newScheduleItem.transform.GetChild(1).GetComponent<Button>().onClick
            .AddListener(() => AddWrittenSchedule(newScheduleItem));
        newScheduleItem.transform.GetChild(2).GetComponent<Button>().onClick
            .AddListener(() => CancelWriting(newScheduleItem));

        AdjustBottom();
        ScrollToTop();
    }

    private void AddWrittenSchedule(GameObject newScheduleItem)
    {
        InputField input = newScheduleItem.transform.GetChild(0).GetComponent<InputField>();
        string content = input == null ? string.Empty : input.text.Trim();
        if (string.IsNullOrEmpty(content))
        {
            SetStatus("할 일을 입력해주세요.");
            return;
        }

        Schedule newSchedule = CreateSchedule(content, "manual", string.Empty);
        dataList.Add(newSchedule);
        if (!SaveActiveSchedules())
        {
            dataList.Remove(newSchedule);
            SetStatus("일정을 저장하지 못했습니다.");
            return;
        }

        Destroy(newScheduleItem);
        RebuildScheduleBoard();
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
        return schedule;
    }

    private long GenerateScheduleId()
    {
        long candidate = DateTime.UtcNow.Ticks;
        while (dataList.Any(schedule => schedule.id == candidate) ||
               historyLog.Any(schedule => schedule.id == candidate))
        {
            candidate++;
        }

        return candidate;
    }

    private void CancelWriting(GameObject newScheduleItem)
    {
        newScheduleItem.SetActive(false);
        Destroy(newScheduleItem);
        AdjustBottom();
    }

    public Schedule GetScheduleDataById(long scheduleId)
    {
        return dataList.FirstOrDefault(data => data.id == scheduleId);
    }

    public bool TryResolveSchedule(
        long scheduleId,
        ProgressType progressType,
        string rewardStat,
        int rewardAmount)
    {
        Schedule schedule = GetScheduleDataById(scheduleId);
        Schedule existingLog = historyLog.FirstOrDefault(item => item.id == scheduleId);
        if (existingLog != null)
        {
            dataList.RemoveAll(item => item.id == scheduleId);
            SaveActiveSchedules();
            RebuildScheduleBoard();
            return true;
        }

        if (schedule == null || schedule.progressType != ProgressType.InProgress)
        {
            return false;
        }

        schedule.progressType = progressType;
        schedule.rewardStat = rewardStat;
        schedule.rewardAmount = rewardAmount;
        schedule.streakDays = 0;
        schedule.streakBonus = 0;
        schedule.resolvedUtcTicks = DateTime.UtcNow.Ticks;
        schedule.rewardAvailableUtcTicks = GetNextBoundaryUtc(DateTime.Now).Ticks;
        schedule.rewardApplied = rewardAmount <= 0;
        historyLog.Add(schedule);

        if (!SaveHistory())
        {
            historyLog.Remove(schedule);
            ResetResolution(schedule);
            return false;
        }

        if (progressType == ProgressType.Successful)
        {
            GameManager.Instance.RegisterSuccessfulTodoDay(schedule.date);
        }

        dataList.Remove(schedule);
        SaveActiveSchedules();
        CloseEditMenu();
        SetStatus(progressType == ProgressType.Successful
            ? "완료! 보상은 다음 오전 6시에 성장으로 반영됩니다."
            : "실패 기록을 남겼습니다. 스탯은 감소하지 않습니다.");
        RebuildScheduleBoard();
        return true;
    }

    private static void ResetResolution(Schedule schedule)
    {
        schedule.progressType = ProgressType.InProgress;
        schedule.rewardStat = string.Empty;
        schedule.rewardAmount = 0;
        schedule.streakDays = 0;
        schedule.streakBonus = 0;
        schedule.resolvedUtcTicks = 0;
        schedule.rewardAvailableUtcTicks = 0;
        schedule.rewardApplied = false;
    }

    public void ShowToday()
    {
        currentView = ScheduleView.Today;
        statusMessage = string.Empty;
        UpdateScheduleTitle();
        RebuildScheduleBoard();
    }

    public void ShowHistory()
    {
        currentView = ScheduleView.History;
        statusMessage = string.Empty;
        UpdateScheduleTitle();
        RebuildScheduleBoard();
    }

    public void CopyYesterday()
    {
        if (plannerState.lastYesterdayImportDayKey == currentDayKey)
        {
            SetStatus("어제 목록은 오늘 이미 불러왔습니다.");
            return;
        }

        string yesterdayKey = GetCurrentGameDate().AddDays(-1).ToString("yyyyMMdd");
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
            SetStatus("불러올 어제 기록이 없습니다.");
            return;
        }

        List<Schedule> addedSchedules = yesterday
            .Select(source => CreateSchedule(source.content, "yesterday", source.id.ToString()))
            .ToList();
        dataList.AddRange(addedSchedules);

        if (!SaveActiveSchedules())
        {
            HashSet<long> addedIds = new HashSet<long>(addedSchedules.Select(schedule => schedule.id));
            dataList.RemoveAll(schedule => addedIds.Contains(schedule.id));
            SetStatus("어제 일정을 저장하지 못했습니다.");
            return;
        }

        string previousImportDayKey = plannerState.lastYesterdayImportDayKey;
        plannerState.lastYesterdayImportDayKey = currentDayKey;
        if (!SavePlannerState())
        {
            plannerState.lastYesterdayImportDayKey = previousImportDayKey;
        }

        SetStatus("어제 할 일 " + yesterday.Count + "개를 오늘 목록에 추가했습니다.");
        currentView = ScheduleView.Today;
        RebuildScheduleBoard();
    }

    public void SaveTodayAsRoutine()
    {
        List<string> contents = dataList
            .Where(schedule => schedule.date == currentDayKey)
            .Select(schedule => schedule.content)
            .Concat(historyLog
                .Where(schedule => schedule.date == currentDayKey && !schedule.hiddenFromHistory)
                .Select(schedule => schedule.content))
            .Where(content => !string.IsNullOrWhiteSpace(content))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (contents.Count == 0)
        {
            SetStatus("루틴으로 저장할 오늘 일정이 없습니다.");
            return;
        }

        List<string> previousItems = routineData.items;
        string previousAppliedDayKey = routineData.lastAppliedDayKey;
        routineData.items = contents;
        routineData.lastAppliedDayKey = currentDayKey;
        if (GameManager.Instance.jsonManager.SaveData(Constants.RoutineData, routineData))
        {
            SetStatus("오늘 목록을 하나의 루틴으로 저장했습니다.");
        }
        else
        {
            routineData.items = previousItems;
            routineData.lastAppliedDayKey = previousAppliedDayKey;
            SetStatus("루틴을 저장하지 못했습니다.");
        }
    }

    public void ApplyRoutineToday()
    {
        if (routineData.items == null || routineData.items.Count == 0)
        {
            SetStatus("먼저 오늘 목록을 루틴으로 저장해주세요.");
            return;
        }

        if (routineData.lastAppliedDayKey == currentDayKey)
        {
            SetStatus("루틴은 오늘 이미 적용되었습니다.");
            return;
        }

        List<Schedule> addedSchedules = ApplyRoutineItems();
        if (!SaveAddedRoutineSchedules(addedSchedules))
        {
            return;
        }

        SetStatus("루틴 일정 " + addedSchedules.Count + "개를 추가했습니다.");
        currentView = ScheduleView.Today;
        RebuildScheduleBoard();
    }

    private bool ApplyRoutineInternal()
    {
        if (routineData == null || routineData.items == null || routineData.items.Count == 0 ||
            routineData.lastAppliedDayKey == currentDayKey)
        {
            return false;
        }

        List<Schedule> addedSchedules = ApplyRoutineItems();
        return SaveAddedRoutineSchedules(addedSchedules) && addedSchedules.Count > 0;
    }

    private List<Schedule> ApplyRoutineItems()
    {
        HashSet<string> existingContents = new HashSet<string>(
            dataList.Where(schedule => schedule.date == currentDayKey)
                .Select(schedule => schedule.content)
                .Concat(historyLog
                    .Where(schedule => schedule.date == currentDayKey && !schedule.hiddenFromHistory)
                    .Select(schedule => schedule.content)),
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
            SetStatus("루틴 일정을 저장하지 못했습니다.");
            return false;
        }

        string previousAppliedDayKey = routineData.lastAppliedDayKey;
        routineData.lastAppliedDayKey = currentDayKey;
        if (!GameManager.Instance.jsonManager.SaveData(Constants.RoutineData, routineData))
        {
            routineData.lastAppliedDayKey = previousAppliedDayKey;
        }

        return true;
    }

    private void OpenEditMenu(long scheduleId, GameObject scheduleObject, bool fromHistory)
    {
        editingScheduleId = scheduleId;
        editingScheduleObject = scheduleObject;
        editingHistory = fromHistory;

        if (EditPanel == null)
        {
            BeginInlineEdit();
            return;
        }

        Transform notice = EditPanel.transform.Find("EditNotice");
        if (notice == null)
        {
            BeginInlineEdit();
            return;
        }

        WireButton(notice.Find("Btn_Edit"), BeginInlineEdit);
        WireButton(notice.Find("Btn_Delete"), DeleteSelectedSchedule);
        WireButton(notice.Find("Btn_Close"), CloseEditMenu);
        EditPanel.SetActive(true);
        EditPanel.transform.SetAsLastSibling();
    }

    private static void WireButton(Transform target, UnityAction action)
    {
        if (target == null)
        {
            return;
        }

        Button button = target.GetComponent<Button>();
        if (button == null)
        {
            return;
        }

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
    }

    private void BeginInlineEdit()
    {
        Schedule schedule = GetEditingSchedule();
        if (schedule == null || editingScheduleObject == null)
        {
            CloseEditMenu();
            return;
        }

        Text scheduleText = editingScheduleObject.transform.GetChild(0).GetComponent<Text>();
        InputField inputField = scheduleText.GetComponent<InputField>();
        if (inputField == null)
        {
            inputField = scheduleText.gameObject.AddComponent<InputField>();
        }

        inputField.textComponent = scheduleText;
        inputField.lineType = InputField.LineType.SingleLine;
        inputField.text = schedule.content;
        long scheduleId = editingScheduleId;
        bool fromHistory = editingHistory;
        inputField.onEndEdit.RemoveAllListeners();
        inputField.onEndEdit.AddListener(newContent =>
            SaveEditedSchedule(scheduleId, fromHistory, newContent, scheduleText, inputField));
        inputField.Select();
        inputField.ActivateInputField();
        CloseEditMenu();
    }

    private void SaveEditedSchedule(
        long scheduleId,
        bool fromHistory,
        string newContent,
        Text scheduleText,
        InputField inputField)
    {
        Schedule schedule = fromHistory
            ? historyLog.FirstOrDefault(item => item.id == scheduleId)
            : dataList.FirstOrDefault(item => item.id == scheduleId);
        string trimmedContent = (newContent ?? string.Empty).Trim();
        if (schedule != null && !string.IsNullOrEmpty(trimmedContent))
        {
            string previousContent = schedule.content;
            schedule.content = trimmedContent;
            bool saved = fromHistory ? SaveHistory() : SaveActiveSchedules();
            if (!saved)
            {
                schedule.content = previousContent;
            }
        }

        if (scheduleText != null && schedule != null)
        {
            scheduleText.text = fromHistory ? FormatHistoryContent(schedule) : schedule.content;
        }

        if (inputField != null)
        {
            Destroy(inputField);
        }
    }

    private void DeleteSelectedSchedule()
    {
        Schedule schedule = GetEditingSchedule();
        if (schedule == null)
        {
            CloseEditMenu();
            return;
        }

        if (editingHistory)
        {
            schedule.hiddenFromHistory = true;
            if (!SaveHistory())
            {
                schedule.hiddenFromHistory = false;
                return;
            }
        }
        else
        {
            dataList.Remove(schedule);
            if (!SaveActiveSchedules())
            {
                dataList.Add(schedule);
                return;
            }
        }

        CloseEditMenu();
        RebuildScheduleBoard();
    }

    private Schedule GetEditingSchedule()
    {
        return editingHistory
            ? historyLog.FirstOrDefault(item => item.id == editingScheduleId)
            : dataList.FirstOrDefault(item => item.id == editingScheduleId);
    }

    private void CloseEditMenu()
    {
        if (EditPanel != null)
        {
            EditPanel.SetActive(false);
        }

        editingScheduleId = 0;
        editingScheduleObject = null;
        editingHistory = false;
    }

    private void BuildToolbar()
    {
        if (scheduleTitle == null)
        {
            return;
        }

        Transform panel = scheduleTitle.transform.parent == null
            ? null
            : scheduleTitle.transform.parent.parent;
        if (panel == null || panel.Find("ScheduleToolbar") != null)
        {
            return;
        }

        Transform addButton = panel.Find("Btn_Add");
        addButtonObject = addButton == null ? null : addButton.gameObject;
        Image buttonTemplate = addButton == null ? null : addButton.GetComponent<Image>();

        GameObject toolbarObject = new GameObject("ScheduleToolbar", typeof(RectTransform));
        toolbarObject.transform.SetParent(panel, false);
        RectTransform toolbarRect = toolbarObject.GetComponent<RectTransform>();
        toolbarRect.anchorMin = new Vector2(0.5f, 1f);
        toolbarRect.anchorMax = new Vector2(0.5f, 1f);
        toolbarRect.pivot = new Vector2(0.5f, 0.5f);
        toolbarRect.anchoredPosition = new Vector2(0f, -710f);
        toolbarRect.sizeDelta = new Vector2(1120f, 100f);

        CreateToolbarButton(toolbarRect, "오늘", -448f, ShowToday, buttonTemplate);
        CreateToolbarButton(toolbarRect, "어제 복사", -224f, CopyYesterday, buttonTemplate);
        CreateToolbarButton(toolbarRect, "루틴 저장", 0f, SaveTodayAsRoutine, buttonTemplate);
        CreateToolbarButton(toolbarRect, "루틴 적용", 224f, ApplyRoutineToday, buttonTemplate);
        CreateToolbarButton(toolbarRect, "기록", 448f, ShowHistory, buttonTemplate);

        if (scrollRect != null)
        {
            RectTransform scrollTransform = scrollRect.GetComponent<RectTransform>();
            scrollTransform.anchoredPosition = new Vector2(scrollTransform.anchoredPosition.x, -1460f);
            scrollTransform.sizeDelta = new Vector2(scrollTransform.sizeDelta.x, 1260f);
        }

        if (EditPanel != null)
        {
            EditPanel.transform.SetAsLastSibling();
        }
    }

    private void CreateToolbarButton(
        RectTransform toolbar,
        string label,
        float x,
        UnityAction action,
        Image template)
    {
        GameObject buttonObject = new GameObject(
            "Btn_" + label,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Button));
        buttonObject.transform.SetParent(toolbar, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(x, 0f);
        rect.sizeDelta = new Vector2(205f, 86f);

        Image image = buttonObject.GetComponent<Image>();
        if (template != null)
        {
            image.sprite = template.sprite;
            image.type = template.type;
            image.color = template.color;
        }

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);

        GameObject labelObject = new GameObject(
            "Text",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Text));
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(8f, 4f);
        labelRect.offsetMax = new Vector2(-8f, -4f);

        Text text = labelObject.GetComponent<Text>();
        Text titleTemplate = scheduleTitle.GetComponent<Text>();
        if (titleTemplate != null)
        {
            text.font = titleTemplate.font;
            text.color = titleTemplate.color;
        }
        text.fontSize = 27;
        text.alignment = TextAnchor.MiddleCenter;
        text.text = label;
    }

    private void AdjustBottom()
    {
        if (ScheduleContents == null)
        {
            return;
        }

        VerticalLayoutGroup layout = ScheduleContents.GetComponent<VerticalLayoutGroup>();
        float spacing = layout == null ? 30f : layout.spacing;
        float totalHeight = layout == null ? 0f : layout.padding.top + layout.padding.bottom;
        int activeChildren = 0;
        foreach (Transform child in ScheduleContents.transform)
        {
            if (!child.gameObject.activeSelf)
            {
                continue;
            }

            RectTransform childRect = child as RectTransform;
            totalHeight += childRect == null ? 100f : Mathf.Max(1f, childRect.rect.height);
            activeChildren++;
        }

        if (activeChildren > 1)
        {
            totalHeight += spacing * (activeChildren - 1);
        }

        RectTransform contentsRect = ScheduleContents.GetComponent<RectTransform>();
        float viewportHeight = scrollRect == null ? 0f : scrollRect.viewport.rect.height;
        contentsRect.sizeDelta = new Vector2(contentsRect.sizeDelta.x, Mathf.Max(totalHeight, viewportHeight));
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentsRect);
    }

    private void ScrollToTop()
    {
        if (scrollRect != null)
        {
            scrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private bool SaveActiveSchedules()
    {
        return GameManager.Instance.jsonManager.SaveDataList(Constants.ScheduleData, dataList);
    }

    private bool SaveHistory()
    {
        return GameManager.Instance.jsonManager.SaveDataList(Constants.ScheduleLogData, historyLog);
    }

    private bool SavePlannerState()
    {
        return GameManager.Instance.jsonManager.SaveData(Constants.SchedulePlannerStateData, plannerState);
    }

    private void SetStatus(string message)
    {
        statusMessage = message;
        statusMessageUntil = Time.unscaledTime + 3.5f;
        UpdateScheduleTitle();
    }

    private static string FormatHistoryContent(Schedule schedule)
    {
        string prefix;
        switch (schedule.progressType)
        {
            case ProgressType.Successful: prefix = "✓"; break;
            case ProgressType.Failed: prefix = "–"; break;
            case ProgressType.Expired: prefix = "○"; break;
            default: prefix = "·"; break;
        }

        string result = prefix + "  " + schedule.content;
        if (schedule.progressType != ProgressType.Successful ||
            string.IsNullOrEmpty(schedule.rewardStat) ||
            schedule.rewardAmount <= 0)
        {
            return result;
        }

        if (!schedule.rewardApplied)
        {
            return result + "  ·  " + GetStatDisplayName(schedule.rewardStat) +
                   " +" + schedule.rewardAmount + " 예약";
        }

        result += "  ·  " + GetStatDisplayName(schedule.rewardStat) +
                  " +" + (schedule.rewardAmount + schedule.streakBonus);
        if (schedule.streakBonus > 0)
        {
            result += " (" + schedule.streakDays + "일 연속 +" + schedule.streakBonus + ")";
        }

        return result;
    }

    private static string GetStatDisplayName(string statName)
    {
        switch (statName)
        {
            case "hp": return "체력";
            case "intelligence": return "지력";
            case "mp": return "집중력";
            case "creativity": return "창의력";
            case "social": return "사교력";
            case "discipline": return "성실성";
            case "empathy": return "공감성";
            case "mana": return "마력";
            case "swordsmanship": return "검술";
            case "magic": return "마법";
            case "divinity": return "신성력";
            case "alchemy": return "연금술";
            case "survival": return "생존술";
            default: return "성실성";
        }
    }

    private static string FormatDateHeader(string dateKey)
    {
        DateTime parsedDate;
        return DateTime.TryParseExact(
            dateKey,
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsedDate)
            ? parsedDate.ToString("yyyy년 M월 d일 dddd", new CultureInfo("ko-KR"))
            : dateKey;
    }

    private static string GetCurrentDayKey()
    {
        return GetCurrentGameDate().ToString("yyyyMMdd");
    }

    private static DateTime GetCurrentGameDate()
    {
        return DateTime.Now.AddHours(-DayBoundaryHour).Date;
    }

    private static DateTime GetNextBoundaryUtc(DateTime localNow)
    {
        DateTime nextBoundary = localNow.Date.AddHours(DayBoundaryHour);
        if (nextBoundary <= localNow)
        {
            nextBoundary = nextBoundary.AddDays(1);
        }

        return nextBoundary.ToUniversalTime();
    }
}
