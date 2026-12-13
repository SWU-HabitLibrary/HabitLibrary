using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Records people actually met. It does not suggest locations, events or routes.</summary>
public sealed class NpcJournalUI : MonoBehaviour
{
    private Font font;
    private GameObject panel;
    private RectTransform content;

    public static void Install(Scene scene)
    {
        if (scene.name != "Main") return;
        Canvas canvas = Resources.FindObjectsOfTypeAll<Canvas>().FirstOrDefault(item =>
            item != null && item.gameObject.scene == scene && item.isRootCanvas);
        if (canvas == null || canvas.transform.Find("NpcJournalUI") != null) return;
        GameObject root = new GameObject("NpcJournalUI", typeof(RectTransform), typeof(NpcJournalUI));
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.SetParent(canvas.transform, false);
        Stretch(rect);
        root.GetComponent<NpcJournalUI>().Build();
    }

    public static string GetProfileText(NpcDefinition npc, int relationshipStage, string route)
    {
        if (npc == null) return string.Empty;
        StringBuilder result = new StringBuilder();
        result.Append("첫 만남 당시 ").Append(npc.age).Append("세 · ")
            .Append(npc.gender == "Female" ? "여성" : "남성").Append(" · ").Append(npc.role)
            .Append("\n\n").Append(npc.introduction);
        result.Append("\n\n성격 · ").Append(npc.personality)
            .Append("\n말투 · ").Append(npc.speechStyle);
        if (relationshipStage >= 2)
            result.Append("\n\n함께 나눈 이야기\n").Append(npc.background);
        if (relationshipStage >= 3)
            result.Append("\n\n함께 마주한 고민\n").Append(npc.coreConflict);
        if (relationshipStage >= 4)
        {
            result.Append("\n\n함께 배운 것\n").Append(npc.arcTheme);
            result.Append(route == "Marriage" ? "\n언젠가 다시 만나 서로의 이야기를 나누기로 했어요." : "\n서로의 길을 응원하는 친구로 남았어요.");
        }
        return result.ToString();
    }

    private void Build()
    {
        font = Resources.Load<Font>("Font/PF스타더스트S") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        GameObject openObject = CreatePanel("OpenJournal", transform, new Color(0.28f, 0.2f, 0.42f, 1f));
        RectTransform openRect = openObject.GetComponent<RectTransform>();
        openRect.anchorMin = openRect.anchorMax = openRect.pivot = new Vector2(1f, 0f);
        openRect.anchoredPosition = new Vector2(-30f, 160f);
        openRect.sizeDelta = new Vector2(220f, 64f);
        Button open = openObject.AddComponent<Button>();
        open.targetGraphic = openObject.GetComponent<Image>();
        Text openLabel = CreateText("Label", openObject.transform, "인연 도감", 28);
        openLabel.alignment = TextAnchor.MiddleCenter;
        Stretch(openLabel.rectTransform, 8f);
        open.onClick.AddListener(Show);

        panel = CreatePanel("JournalPanel", transform, new Color(0.09f, 0.07f, 0.16f, 0.98f));
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.06f, 0.13f);
        panelRect.anchorMax = new Vector2(0.94f, 0.89f);
        panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
        Text heading = CreateText("Heading", panel.transform, "만나서 반가웠어요", 36);
        heading.alignment = TextAnchor.MiddleCenter;
        heading.rectTransform.anchorMin = new Vector2(0f, 1f);
        heading.rectTransform.anchorMax = new Vector2(1f, 1f);
        heading.rectTransform.pivot = new Vector2(0.5f, 1f);
        heading.rectTransform.anchoredPosition = new Vector2(0f, -20f);
        heading.rectTransform.sizeDelta = new Vector2(-40f, 65f);

        GameObject scrollObject = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        RectTransform scrollRect = scrollObject.GetComponent<RectTransform>();
        scrollRect.SetParent(panel.transform, false);
        Stretch(scrollRect);
        scrollRect.offsetMin = new Vector2(24f, 90f);
        scrollRect.offsetMax = new Vector2(-24f, -95f);
        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        viewportRect.SetParent(scrollRect, false);
        Stretch(viewportRect);
        // Receive drags in the gaps between entries as well as on the entries themselves.
        viewport.GetComponent<Image>().color = Color.clear;
        GameObject contentObject = new GameObject("Content", typeof(RectTransform),
            typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content = contentObject.GetComponent<RectTransform>();
        content.SetParent(viewportRect, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        VerticalLayoutGroup layout = contentObject.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 18f;
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        contentObject.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.viewport = viewportRect;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;

        GameObject closeObject = CreatePanel("Close", panel.transform, new Color(0.3f, 0.23f, 0.45f, 1f));
        RectTransform closeRect = closeObject.GetComponent<RectTransform>();
        closeRect.anchorMin = closeRect.anchorMax = new Vector2(0.5f, 0f);
        closeRect.pivot = new Vector2(0.5f, 0f);
        closeRect.anchoredPosition = new Vector2(0f, 14f);
        closeRect.sizeDelta = new Vector2(280f, 64f);
        Button close = closeObject.AddComponent<Button>();
        close.targetGraphic = closeObject.GetComponent<Image>();
        Text closeLabel = CreateText("Label", closeObject.transform, "닫기", 28);
        closeLabel.alignment = TextAnchor.MiddleCenter;
        Stretch(closeLabel.rectTransform, 8f);
        close.onClick.AddListener(() => panel.SetActive(false));
        panel.SetActive(false);
    }

    private void Show()
    {
        Character character = GameManager.Instance == null ? null : GameManager.Instance.curCharacter;
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            content.GetChild(i).gameObject.SetActive(false);
            Destroy(content.GetChild(i).gameObject);
        }
        var knownNpcs = ExplorationStoryCatalog.GetMetNpcs(character);
        if (knownNpcs.Count == 0)
            AddTextEntry("아직 함께한 인연이 없어요.\n새로 만난 사람과 나눈 이야기가 여기에 남아요.");
        foreach (NpcDefinition npc in knownNpcs)
        {
            NpcRelationship relationship = character.GetNpcRelationship(npc.id, false);
            GameObject entry = CreatePanel(npc.id, content, new Color(0.17f, 0.13f, 0.24f, 1f));
            VerticalLayoutGroup layout = entry.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 18, 18);
            layout.spacing = 12f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            CreateText("Name", entry.transform, npc.name, 34);
            Sprite portrait = string.IsNullOrEmpty(npc.portraitResourcePath)
                ? null : Resources.Load<Sprite>(npc.portraitResourcePath);
            if (portrait != null)
            {
                GameObject portraitObject = new GameObject("Portrait", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                portraitObject.transform.SetParent(entry.transform, false);
                Image image = portraitObject.GetComponent<Image>();
                image.sprite = portrait;
                image.preserveAspect = true;
                image.raycastTarget = false;
                portraitObject.GetComponent<LayoutElement>().preferredHeight = 160f;
            }
            CreateText("Profile", entry.transform, GetProfileText(npc, relationship.stage, relationship.endingRoute), 25);
        }
        content.anchoredPosition = Vector2.zero;
        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
    }

    private void AddTextEntry(string value)
    {
        Text label = CreateText("EmptyJournal", content, value, 27);
        label.alignment = TextAnchor.MiddleCenter;
    }

    private GameObject CreatePanel(string name, Transform parent, Color color)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(parent, false);
        root.GetComponent<Image>().color = color;
        return root;
    }

    private Text CreateText(string name, Transform parent, string value, int fontSize)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        root.transform.SetParent(parent, false);
        Text text = root.GetComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.text = value;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    private static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }
}
