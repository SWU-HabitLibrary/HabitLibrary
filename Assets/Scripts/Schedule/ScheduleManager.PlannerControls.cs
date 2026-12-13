using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Runtime controls extend the existing graduation-project prefabs without replacing their art.
public partial class ScheduleManager
{
    private GameObject plannerModal;

    private void AddRowControls(GameObject row, Schedule schedule, bool fromHistory)
    {
        if (!fromHistory)
        {
            ControlButton(row.transform, "Up", "↑", new Vector2(-520f, -138f), new Vector2(86f, 86f),
                () => MoveTodo(schedule.id, -1));
            ControlButton(row.transform, "Down", "↓", new Vector2(-420f, -138f), new Vector2(86f, 86f),
                () => MoveTodo(schedule.id, 1));
            return;
        }
        // Past rows cannot be undone. Avoid a full history ID lookup for every displayed row.
        if (schedule.date == currentDayKey && planner.CanUndoCompletion(schedule.id))
            ControlButton(row.transform, "Undo", "완료 되돌리기", new Vector2(0f, -138f), new Vector2(360f, 86f),
                () => { planner.TryUndoCompletion(schedule.id); SetStatus(planner.LastMessage); RebuildScheduleBoard(); });
        else if (schedule.progressType != ProgressType.Successful && schedule.progressType != ProgressType.CarriedOver)
            ControlButton(row.transform, "Status", "미완료 / 이월 / 취소", new Vector2(0f, -138f), new Vector2(500f, 86f),
                () => OpenIncompleteMenu(schedule.id, true));
        if (schedule.progressType == ProgressType.Cancelled)
        {
            Transform content = row.transform.GetChild(0);
            GameObject line = new GameObject("CancellationStrike", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(content, false);
            RectTransform rect = line.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(-20f, 3f);
            line.GetComponent<Image>().color = content.GetComponent<Text>().color;
            line.GetComponent<Image>().raycastTarget = false;
        }
    }

    private void MoveTodo(long id, int direction)
    {
        if (!planner.TryMoveSchedule(id, direction))
        { if (!string.IsNullOrEmpty(planner.LastMessage)) SetStatus(planner.LastMessage); return; }
        float position = scrollRect == null ? 1f : scrollRect.verticalNormalizedPosition;
        RebuildScheduleBoard();
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = position;
    }

    public void OpenIncompleteMenu(long id, bool fromHistory)
    {
        Schedule item = planner.FindSchedule(id, fromHistory);
        if (item == null) return;
        Transform panel = OpenPlannerModal("미완료 일정 처리", 680f);
        if (panel == null) return;
        ControlText(panel, "설명", "미완료는 기록을 유지합니다. 이월은 새 날짜에 같은 할 일을 추가합니다.",
            new Vector2(0f, 190f), new Vector2(850f, 100f), 27);
        ControlButton(panel, "Incomplete", "미완료로 두기", new Vector2(0f, 60f), new Vector2(720f, 90f),
            () => ChangeIncompleteStatus(id, fromHistory, ProgressType.InProgress));
        ControlButton(panel, "Carry", item.date == currentDayKey ? "내일로 이월" : "오늘로 이월",
            new Vector2(0f, -50f), new Vector2(720f, 90f),
            () => ChangeIncompleteStatus(id, fromHistory, ProgressType.CarriedOver));
        ControlButton(panel, "Cancel", "취소 (취소선 표시)", new Vector2(0f, -160f), new Vector2(720f, 90f),
            () => ChangeIncompleteStatus(id, fromHistory, ProgressType.Cancelled));
    }

    private void ChangeIncompleteStatus(long id, bool fromHistory, ProgressType status)
    {
        if (!planner.TrySetIncompleteStatus(id, fromHistory, status))
        { SetStatus(string.IsNullOrEmpty(planner.LastMessage) ? "이 상태로 바꿀 수 없습니다." : planner.LastMessage); return; }
        ClosePlannerModal();
        SetStatus(planner.LastMessage);
        RebuildScheduleBoard();
    }

    public void OpenPlannerSettings()
    {
        if (planner == null) return;
        Transform panel = OpenPlannerModal("미완료 이월 규칙", 620f);
        if (panel == null) return;
        ControlText(panel, "Rule", planner.AutomaticCarryOver
                ? "현재: 다음 접속일에 미완료를 오늘로 자동 이월"
                : "현재: 직접 선택 (지난 미완료는 기록으로 보관)",
            new Vector2(0f, 145f), new Vector2(850f, 120f), 29);
        ControlButton(panel, "Manual", "직접 선택하기", new Vector2(0f, 10f), new Vector2(720f, 90f),
            () => SaveCarryOverRule(false));
        ControlButton(panel, "Automatic", "다음 접속일에 오늘로 자동 이월", new Vector2(0f, -105f), new Vector2(720f, 90f),
            () => SaveCarryOverRule(true));
    }

    private void SaveCarryOverRule(bool automatic)
    {
        if (!planner.TrySetAutomaticCarryOver(automatic)) { SetStatus(planner.LastMessage); return; }
        ClosePlannerModal();
        SetStatus(automatic ? "미완료를 다음 접속일에 자동 이월합니다." : "미완료는 직접 이월합니다.");
    }

    public void OpenRoutineEditor()
    {
        Transform panel = OpenPlannerModal("하나의 반복 루틴", 1180f);
        if (panel == null) return;
        RoutineData routine = planner.Routine;
        InputField name = ControlInput(panel, "RoutineName", routine.name, "루틴 이름", new Vector2(0f, 440f), 90f);
        InputField items = ControlInput(panel, "RoutineItems", string.Join("\n", routine.items),
            "한 줄에 할 일을 하나씩 입력하세요", new Vector2(0f, 135f), 480f);
        items.lineType = InputField.LineType.MultiLineNewline;
        int selectedMask = routine.weekdayMask;
        string[] days = { "일", "월", "화", "수", "목", "금", "토" };
        for (int day = 0; day < days.Length; day++)
        {
            int bit = 1 << day;
            string label = days[day];
            Button button = ControlButton(panel, "Weekday" + day, string.Empty,
                new Vector2(-360f + day * 120f, -185f), new Vector2(108f, 80f), null);
            Text text = button.GetComponentInChildren<Text>();
            text.text = ((selectedMask & bit) != 0 ? "✓ " : "") + label;
            button.onClick.AddListener(() =>
            {
                selectedMask ^= bit;
                text.text = ((selectedMask & bit) != 0 ? "✓ " : "") + label;
            });
        }
        ControlButton(panel, "SaveRoutine", "항목 · 요일 저장", new Vector2(-220f, -300f), new Vector2(400f, 90f),
            () =>
            {
                if (planner.TryUpdateRoutine(name.text, items.text.Split('\n'), selectedMask)) ClosePlannerModal();
                SetStatus(planner.LastMessage);
            });
        ControlButton(panel, "ApplyRoutine", "오늘에 불러오기", new Vector2(220f, -300f), new Vector2(400f, 90f),
            () => { ClosePlannerModal(); ApplyRoutineToday(); });
        ControlButton(panel, "SaveTodayRoutine", "오늘 목록으로 루틴 교체", new Vector2(0f, -405f), new Vector2(840f, 80f),
            () => { planner.SaveTodayAsRoutine(); SetStatus(planner.LastMessage); ClosePlannerModal(); });
    }

    private void OpenHistoryFilter()
    {
        Transform panel = OpenPlannerModal("지난 기록 탐색", 730f);
        if (panel == null) return;
        InputField query = ControlInput(panel, "Search", historyQuery, "검색어 (비우면 전체)", new Vector2(0f, 180f), 95f);
        InputField date = ControlInput(panel, "Date", historyDayFilter, "날짜: 20261002 (비우면 전체)", new Vector2(0f, 60f), 95f);
        date.characterLimit = 8;
        date.contentType = InputField.ContentType.IntegerNumber;
        ControlButton(panel, "ApplyFilter", "기록 찾기", new Vector2(-210f, -110f), new Vector2(380f, 95f),
            () =>
            {
                DateTime parsed;
                if (!string.IsNullOrWhiteSpace(date.text) && !GameDay.TryParseKey(date.text.Trim(), out parsed))
                { SetStatus("날짜는 연월일 8자리로 입력해주세요."); return; }
                historyQuery = query.text.Trim();
                historyDayFilter = date.text.Trim();
                ClosePlannerModal();
                RebuildScheduleBoard();
            });
        ControlButton(panel, "ClearFilter", "전체 기록", new Vector2(210f, -110f), new Vector2(380f, 95f),
            () => { historyQuery = historyDayFilter = string.Empty; ClosePlannerModal(); RebuildScheduleBoard(); });
    }

    private Transform OpenPlannerModal(string title, float height)
    {
        ClosePlannerModal();
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null && scheduleTitle != null) canvas = scheduleTitle.GetComponentInParent<Canvas>();
        if (canvas == null) return null;
        plannerModal = new GameObject("PlannerModal", typeof(RectTransform), typeof(Image));
        plannerModal.transform.SetParent(canvas.transform, false);
        RectTransform overlay = plannerModal.GetComponent<RectTransform>();
        overlay.anchorMin = Vector2.zero;
        overlay.anchorMax = Vector2.one;
        overlay.offsetMin = overlay.offsetMax = Vector2.zero;
        plannerModal.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
        GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(plannerModal.transform, false);
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(1000f, height);
        panel.GetComponent<Image>().color = new Color(0.13f, 0.1f, 0.2f, 0.99f);
        ControlText(panel.transform, "Title", title, new Vector2(0f, height / 2f - 70f), new Vector2(880f, 80f), 38);
        ControlButton(panel.transform, "Close", "닫기", new Vector2(0f, -height / 2f + 70f),
            new Vector2(320f, 85f), ClosePlannerModal);
        plannerModal.transform.SetAsLastSibling();
        return panel.transform;
    }

    private void ClosePlannerModal()
    {
        if (plannerModal == null) return;
        plannerModal.SetActive(false);
        Destroy(plannerModal);
        plannerModal = null;
    }

    private Font ControlFont => scheduleTitle != null && scheduleTitle.GetComponent<Text>() != null
        ? scheduleTitle.GetComponent<Text>().font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    private Text ControlText(Transform parent, string name, string label, Vector2 position, Vector2 size, int fontSize)
    {
        GameObject element = new GameObject(name, typeof(RectTransform), typeof(Text));
        element.transform.SetParent(parent, false);
        RectTransform rect = element.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position; rect.sizeDelta = size;
        Text text = element.GetComponent<Text>();
        text.font = ControlFont; text.fontSize = fontSize; text.color = Color.white;
        text.supportRichText = false;
        text.alignment = TextAnchor.MiddleCenter; text.text = label; text.raycastTarget = false;
        return text;
    }

    private Button ControlButton(Transform parent, string name, string label, Vector2 position, Vector2 size, UnityAction action)
    {
        GameObject element = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        element.transform.SetParent(parent, false);
        RectTransform rect = element.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position; rect.sizeDelta = size;
        Image background = element.GetComponent<Image>(); background.color = new Color(0.35f, 0.26f, 0.52f);
        Button button = element.GetComponent<Button>(); button.targetGraphic = background;
        if (action != null) button.onClick.AddListener(action);
        ControlText(element.transform, "Text", label, Vector2.zero, size - new Vector2(16f, 8f), 29);
        return button;
    }

    private InputField ControlInput(Transform parent, string name, string content, string placeholder, Vector2 position, float height)
    {
        GameObject element = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
        element.transform.SetParent(parent, false);
        RectTransform rect = element.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position; rect.sizeDelta = new Vector2(850f, height);
        element.GetComponent<Image>().color = new Color(0.25f, 0.21f, 0.33f);
        Text text = ControlText(element.transform, "Text", string.Empty, Vector2.zero, new Vector2(810f, height - 26f), 29);
        text.alignment = TextAnchor.UpperLeft;
        Text hint = ControlText(element.transform, "Placeholder", placeholder, Vector2.zero, text.rectTransform.sizeDelta, 27);
        hint.color = new Color(0.8f, 0.8f, 0.8f, 0.65f); hint.alignment = TextAnchor.UpperLeft;
        InputField input = element.GetComponent<InputField>(); input.textComponent = text; input.placeholder = hint;
        input.text = content ?? string.Empty;
        return input;
    }

    private void OnDestroy()
    {
        ClosePlannerModal();
    }
}
