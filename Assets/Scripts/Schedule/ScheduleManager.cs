using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public partial class ScheduleManager : MonoBehaviour
{
    public GameObject scheduleTitle;
    public GameObject ScheduleContents;
    public GameObject[] ScheduleItem;
    public GameObject ScheduleAddItem;
    public ScrollRect scrollRect;
    public GameObject EditPanel;

    private SchedulePlanner planner;
    private IReadOnlyList<Schedule> dataList => planner.ActiveSchedules;
    private IReadOnlyList<Schedule> historyLog => planner.History;
    private ScheduleView currentView = ScheduleView.Today;
    private string currentDayKey;
    private string statusMessage;
    private float statusMessageUntil;
    private float nextDayCheck;
    private long editingScheduleId;
    private GameObject editingScheduleObject;
    private bool editingHistory;
    private GameObject addButtonObject;
    private GameObject writingObject;
    private string historyQuery = string.Empty;
    private string historyDayFilter = string.Empty;

    private enum ScheduleView
    {
        Today,
        History
    }

    private void Start()
    {
        BuildToolbar();
        planner = new SchedulePlanner(GameManager.Instance);
        planner.Load();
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
        string dayKey = GameDay.GetKey(DateTime.Now);
        if (dayKey != currentDayKey || planner.NeedsDayRetry)
        {
            EnsureCurrentDay(false);
            return;
        }

        if (planner.ReconcilePendingRewards())
        {
            UpdateScheduleTitle();
        }
    }

    private void EnsureCurrentDay(bool initialLoad)
    {
        currentDayKey = GameDay.GetKey(DateTime.Now);
        bool changed = planner.ChangeDay(currentDayKey);
        if (!string.IsNullOrEmpty(planner.LastMessage)) SetStatus(planner.LastMessage);
        if (initialLoad || changed)
        {
            RebuildScheduleBoard();
        }

        UpdateScheduleTitle();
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

        if (currentView == ScheduleView.History)
        {
            titleText.text = "지난 기록 · 날짜별로 모아보기";
            return;
        }

        DateTime date = GameDay.GetDate(DateTime.Now);
        titleText.text = date.ToString("M월 d일 dddd", new CultureInfo("ko-KR"));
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
        writingObject = null;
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
            .OrderBy(schedule => schedule.sortOrder).ThenBy(schedule => schedule.time)
            .ToList();
        foreach (Schedule schedule in activeToday)
        {
            AddScheduleItem(schedule, false);
        }

        List<Schedule> completedToday = historyLog
            .Where(schedule => schedule.date == currentDayKey && !schedule.hiddenFromHistory &&
                schedule.progressType == ProgressType.Successful)
            .OrderBy(schedule => schedule.time)
            .ToList();
        if (completedToday.Count > 0)
        {
            AddDateHeader("오늘의 기록 " + completedToday.Count + "개  ·  " +
                (planner.CompletedItemsCollapsed ? "펼치기" : "접기"));
            Transform header = ScheduleContents.transform.GetChild(ScheduleContents.transform.childCount - 1);
            header.GetComponent<Text>().raycastTarget = true;
            header.gameObject.AddComponent<Button>().onClick.AddListener(() =>
            {
                if (!planner.TrySetCompletedItemsCollapsed(!planner.CompletedItemsCollapsed))
                    SetStatus(planner.LastMessage);
                RebuildScheduleBoard();
            });
            foreach (Schedule schedule in completedToday.Where(item => !planner.CompletedItemsCollapsed))
            {
                AddScheduleItem(schedule, true);
            }
        }

        List<Schedule> otherRecordsToday = historyLog
            .Where(schedule => schedule.date == currentDayKey && !schedule.hiddenFromHistory &&
                schedule.progressType != ProgressType.Successful)
            .OrderBy(schedule => schedule.sortOrder).ThenBy(schedule => schedule.time).ToList();
        if (otherRecordsToday.Count > 0)
        {
            AddDateHeader("미완료 · 이월 · 취소 기록");
            foreach (Schedule schedule in otherRecordsToday) AddScheduleItem(schedule, true);
        }

        if (activeToday.Count == 0 && completedToday.Count == 0 && otherRecordsToday.Count == 0)
        {
            AddDateHeader("오늘 할 일을 추가해보세요.");
        }
    }

    private void BuildHistoryBoard()
    {
        AddDateHeader("기록 검색 / 날짜 선택" + (string.IsNullOrEmpty(historyQuery) ? "" : " · " + historyQuery));
        Transform filterHeader = ScheduleContents.transform.GetChild(ScheduleContents.transform.childCount - 1);
        filterHeader.GetComponent<Text>().raycastTarget = true;
        filterHeader.gameObject.AddComponent<Button>().onClick.AddListener(OpenHistoryFilter);
        List<Schedule> pastSchedules = planner.GetHistory(historyQuery, historyDayFilter).ToList();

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

            AddScheduleItem(schedule, true);
        }
    }

    private void AddScheduleItem(Schedule schedule, bool fromHistory)
    {
        if (ScheduleContents == null || ScheduleItem == null || ScheduleItem.Length == 0)
        {
            Debug.LogError("No schedule item prefab is configured.");
            return;
        }

        int randomNumber = UnityEngine.Random.Range(0, ScheduleItem.Length);
        GameObject newScheduleItem = Instantiate(ScheduleItem[randomNumber], ScheduleContents.transform);
        Text scheduleText = newScheduleItem.transform.GetChild(0).GetComponent<Text>();
        scheduleText.supportRichText = false;
        scheduleText.text = fromHistory ? FormatHistoryContent(schedule) : schedule.content;
        long scheduleId = schedule.id;
        newScheduleItem.transform.GetChild(1).GetComponent<Button>().onClick
            .AddListener(() => OpenEditMenu(scheduleId, newScheduleItem, fromHistory));

        ScheduleItem itemComponent = newScheduleItem.GetComponent<ScheduleItem>();
        if (itemComponent != null)
        {
            itemComponent.scheduleId = scheduleId;
            itemComponent.enabled = !fromHistory;
        }
        if (fromHistory)
        {
            if (newScheduleItem.transform.childCount > 2)
                newScheduleItem.transform.GetChild(2).gameObject.SetActive(false);
            if (newScheduleItem.transform.childCount > 3)
                newScheduleItem.transform.GetChild(3).gameObject.SetActive(false);
        }
        AddRowControls(newScheduleItem, schedule, fromHistory);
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
        text.supportRichText = false;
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

        if (writingObject != null)
        {
            InputField existingInput = writingObject.GetComponentInChildren<InputField>();
            if (existingInput != null) { existingInput.Select(); existingInput.ActivateInputField(); }
            return;
        }

        GameObject newScheduleItem = Instantiate(ScheduleAddItem, ScheduleContents.transform);
        writingObject = newScheduleItem;
        newScheduleItem.transform.SetAsFirstSibling();
        newScheduleItem.transform.GetChild(1).GetComponent<Button>().onClick
            .AddListener(() => AddWrittenSchedule(newScheduleItem));
        newScheduleItem.transform.GetChild(2).GetComponent<Button>().onClick
            .AddListener(() => CancelWriting(newScheduleItem));
        InputField input = newScheduleItem.GetComponentInChildren<InputField>();
        if (input != null)
        {
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 0;
            input.onEndEdit.AddListener(_ =>
            {
                bool keyboardDone = input.touchScreenKeyboard != null &&
                    input.touchScreenKeyboard.status == TouchScreenKeyboard.Status.Done;
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || keyboardDone)
                    AddWrittenSchedule(newScheduleItem);
            });
            input.Select();
            input.ActivateInputField();
        }

        AdjustBottom();
        ScrollToTop();
    }

    private void AddWrittenSchedule(GameObject newScheduleItem)
    {
        if (newScheduleItem == null || writingObject != newScheduleItem) return;
        InputField input = newScheduleItem.transform.GetChild(0).GetComponent<InputField>();
        string content = input == null ? string.Empty : input.text.Trim();
        if (string.IsNullOrEmpty(content))
        {
            SetStatus("할 일을 입력해주세요.");
            return;
        }

        if (!planner.TryAddSchedule(content))
        {
            SetStatus(planner.LastMessage);
            if (input != null) { input.Select(); input.ActivateInputField(); }
            return;
        }

        writingObject = null;
        Destroy(newScheduleItem);
        RebuildScheduleBoard();
        TouchWriteButton();
    }

    private void CancelWriting(GameObject newScheduleItem)
    {
        newScheduleItem.SetActive(false);
        Destroy(newScheduleItem);
        writingObject = null;
        AdjustBottom();
    }

    public Schedule GetScheduleDataById(long scheduleId)
    {
        return planner.FindSchedule(scheduleId, false);
    }

    public bool TryResolveSchedule(long scheduleId, ProgressType progressType, string rewardStat, int rewardAmount)
    {
        // A tap immediately after 06:00 must not complete an item from the previous day.
        if (GameDay.GetKey(DateTime.Now) != currentDayKey) EnsureCurrentDay(false);
        if (!planner.TryResolveSchedule(scheduleId, progressType, rewardStat, rewardAmount)) return false;
        CloseEditMenu();
        SetStatus(planner.LastMessage);
        RebuildScheduleBoard();
        return true;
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
        bool changed = planner.CopyYesterday();
        SetStatus(planner.LastMessage);
        if (!changed) return;
        currentView = ScheduleView.Today;
        RebuildScheduleBoard();
    }

    public void SaveTodayAsRoutine()
    {
        planner.SaveTodayAsRoutine();
        SetStatus(planner.LastMessage);
    }

    public void ApplyRoutineToday()
    {
        bool changed = planner.ApplyRoutineToday();
        SetStatus(planner.LastMessage);
        if (!changed) return;
        currentView = ScheduleView.Today;
        RebuildScheduleBoard();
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
        Schedule schedule = planner.FindSchedule(scheduleId, fromHistory);
        if (!planner.TryEditSchedule(scheduleId, fromHistory, newContent) && !string.IsNullOrEmpty(planner.LastMessage))
            SetStatus(planner.LastMessage);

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

        if (!planner.TryDeleteSchedule(editingScheduleId, editingHistory)) return;

        CloseEditMenu();
        RebuildScheduleBoard();
    }

    private Schedule GetEditingSchedule()
    {
        return planner.FindSchedule(editingScheduleId, editingHistory);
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
        CreateToolbarButton(toolbarRect, "루틴 편집", 0f, OpenRoutineEditor, buttonTemplate);
        CreateToolbarButton(toolbarRect, "이월 설정", 224f, OpenPlannerSettings, buttonTemplate);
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
            case ProgressType.Failed: prefix = "○ 미완료"; break;
            case ProgressType.Expired: prefix = "○ 미완료"; break;
            case ProgressType.Cancelled: prefix = "취소"; break;
            case ProgressType.CarriedOver: prefix = "→ 이월"; break;
            default: prefix = "·"; break;
        }

        return prefix + "  " + schedule.content;
    }

    private static string FormatDateHeader(string dateKey)
    {
        DateTime parsedDate;
        return GameDay.TryParseKey(dateKey, out parsedDate)
            ? parsedDate.ToString("yyyy년 M월 d일 dddd", new CultureInfo("ko-KR"))
            : dateKey;
    }

}
