using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class GrowthReviewUI : MonoBehaviour
{
    private GameObject panel;
    private Text body;
    private bool weekly;
    private Font font;

    public static void Install(Scene scene)
    {
        if (scene.name != "Main") return;
        Canvas canvas = Resources.FindObjectsOfTypeAll<Canvas>().FirstOrDefault(item => item.gameObject.scene == scene && item.isRootCanvas);
        if (canvas == null || canvas.transform.Find("GrowthReviews") != null) return;
        GameObject root = new GameObject("GrowthReviews", typeof(RectTransform), typeof(GrowthReviewUI));
        root.transform.SetParent(canvas.transform, false);
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        root.GetComponent<GrowthReviewUI>().Build();
    }

    private void Build()
    {
        font = GetComponentInParent<Canvas>().GetComponentsInChildren<Text>(true)
            .Select(text => text.font).FirstOrDefault(candidate => candidate != null)
            ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Button open = Button(transform, "성장 이야기", new Vector2(180f, -135f), new Vector2(280f, 70f));
        RectTransform openRect = open.GetComponent<RectTransform>();
        openRect.anchorMin = openRect.anchorMax = new Vector2(0, 1);
        open.onClick.AddListener(() => Show(false));
        panel = new GameObject("ReviewPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(transform, false);
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.06f, 0.1f); rect.anchorMax = new Vector2(0.94f, 0.88f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(0.12f, 0.1f, 0.2f, 0.98f);
        Button daily = Button(panel.transform, "어제의 이야기", new Vector2(-200, -65), new Vector2(330, 74));
        Button week = Button(panel.transform, "이번 주 회고", new Vector2(200, -65), new Vector2(330, 74));
        foreach (Button tab in new[] { daily, week }) tab.GetComponent<RectTransform>().anchorMin = tab.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 1);
        daily.onClick.AddListener(() => Show(false)); week.onClick.AddListener(() => Show(true));
        Button close = Button(panel.transform, "닫기", new Vector2(0, 65), new Vector2(320, 70));
        close.GetComponent<RectTransform>().anchorMin = close.GetComponent<RectTransform>().anchorMax = new Vector2(0.5f, 0);
        close.onClick.AddListener(() => panel.SetActive(false));
        GameObject viewport = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        viewport.transform.SetParent(panel.transform, false);
        RectTransform viewRect = viewport.GetComponent<RectTransform>();
        viewRect.anchorMin = new Vector2(0, 0); viewRect.anchorMax = new Vector2(1, 1);
        viewRect.offsetMin = new Vector2(42, 120); viewRect.offsetMax = new Vector2(-42, -130);
        viewport.GetComponent<Image>().color = Color.clear;
        GameObject content = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1); contentRect.anchorMax = new Vector2(1, 1); contentRect.pivot = new Vector2(0.5f, 1);
        contentRect.sizeDelta = Vector2.zero;
        body = content.GetComponent<Text>(); body.font = font; body.fontSize = 32;
        body.color = Color.white; body.supportRichText = false;
        body.horizontalOverflow = HorizontalWrapMode.Wrap; body.verticalOverflow = VerticalWrapMode.Overflow;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect scroll = viewport.GetComponent<ScrollRect>(); scroll.viewport = viewRect; scroll.content = contentRect; scroll.horizontal = false;
        panel.SetActive(false);
        GameManager.Instance.CharacterDataChanged += Refresh;
        StartCoroutine(ShowNewReview());
    }

    private IEnumerator ShowNewReview()
    {
        yield return null; yield return null;
        GameManager manager = GameManager.Instance;
        if (manager?.curCharacter == null || manager.curCharacter.endingAchieved && manager.IsGrowingCharacter) yield break;
        manager.RecordVisit();
        string today = GameDay.GetKey(DateTime.Now);
        string yesterday = GameDay.GetDate(DateTime.Now).AddDays(-1).ToString("yyyyMMdd");
        if (manager.Progress.lastDailyReviewDayKey != today && (manager.Progress.restMessageDayKey == today ||
            manager.curCharacter.dailyRewardReceipts.Any(item => item.dayKey == yesterday))) Show(false);
    }

    private void Show(bool isWeekly)
    {
        weekly = isWeekly;
        panel.SetActive(true); panel.transform.SetAsLastSibling();
        Refresh();
        string checkpoint = JsonUtility.ToJson(GameManager.Instance.Progress);
        if (weekly) GameManager.Instance.Progress.lastWeeklyReviewKey = GameDay.GetKey(DateTime.Now);
        else GameManager.Instance.Progress.lastDailyReviewDayKey = GameDay.GetKey(DateTime.Now);
        if (!GameManager.Instance.jsonManager.SaveData(Constants.PlayerProgressData, GameManager.Instance.Progress))
            JsonUtility.FromJsonOverwrite(checkpoint, GameManager.Instance.Progress);
    }

    private void Refresh()
    {
        if (body == null || GameManager.Instance?.curCharacter == null) return;
        body.text = weekly ? GrowthReviewService.BuildWeekly(GameManager.Instance, DateTime.Now)
            : GrowthReviewService.BuildDaily(GameManager.Instance, DateTime.Now);
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.CharacterDataChanged -= Refresh;
    }

    private Button Button(Transform parent, string label, Vector2 position, Vector2 size)
    {
        GameObject root = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        root.transform.SetParent(parent, false);
        RectTransform rect = root.GetComponent<RectTransform>(); rect.anchoredPosition = position; rect.sizeDelta = size;
        root.GetComponent<Image>().color = new Color(0.32f, 0.25f, 0.5f);
        GameObject textRoot = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textRoot.transform.SetParent(root.transform, false);
        RectTransform textRect = textRoot.GetComponent<RectTransform>(); textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        Text text = textRoot.GetComponent<Text>(); text.font = font; text.fontSize = 28; text.color = Color.white; text.alignment = TextAnchor.MiddleCenter; text.text = label;
        return root.GetComponent<Button>();
    }
}
