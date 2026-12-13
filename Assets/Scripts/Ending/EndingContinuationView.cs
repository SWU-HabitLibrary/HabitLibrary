using System;
using UnityEngine;
using UnityEngine.UI;

// Text and buttons only. The final illustration and visual design can be supplied later.
public sealed class EndingContinuationView : MonoBehaviour
{
    private Text titleText;
    private Text letterText;
    private Text statusText;
    private Button continueButton;
    private Button newCharacterButton;
    private ScrollRect letterScroll;
    private Font font;

    public static EndingContinuationView Create(Transform canvas, Font font)
    {
        GameObject root = new GameObject("EndingContinuation", typeof(RectTransform), typeof(Image), typeof(EndingContinuationView));
        root.transform.SetParent(canvas, false);
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.06f, 0.05f);
        rect.anchorMax = new Vector2(0.94f, 0.95f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        root.GetComponent<Image>().color = new Color(0.10f, 0.08f, 0.17f, 0.98f);
        root.transform.SetAsLastSibling();
        EndingContinuationView view = root.GetComponent<EndingContinuationView>();
        view.font = font == null ? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") : font;
        view.Build();
        return view;
    }

    private void Build()
    {
        Text heading = CreateText("Heading", transform, 38, TextAnchor.MiddleCenter);
        heading.text = "미래에서 온 편지";
        Place(heading.rectTransform, 0.05f, 0.93f, 0.95f, 0.99f);
        titleText = CreateText("Result", transform, 27, TextAnchor.MiddleCenter);
        Place(titleText.rectTransform, 0.05f, 0.83f, 0.95f, 0.93f);

        GameObject scrollObject = new GameObject("LetterScroll", typeof(RectTransform), typeof(ScrollRect));
        scrollObject.transform.SetParent(transform, false);
        Place(scrollObject.GetComponent<RectTransform>(), 0.06f, 0.28f, 0.94f, 0.82f);
        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
        viewport.transform.SetParent(scrollObject.transform, false);
        Stretch(viewport.GetComponent<RectTransform>());
        viewport.GetComponent<Image>().color = new Color(0.18f, 0.14f, 0.24f, 1f);
        viewport.GetComponent<Mask>().showMaskGraphic = true;
        letterText = CreateText("Letter", viewport.transform, 28, TextAnchor.UpperLeft);
        letterText.lineSpacing = 1.25f;
        RectTransform content = letterText.rectTransform;
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = new Vector2(24f, 0f);
        content.offsetMax = new Vector2(-24f, -18f);
        ContentSizeFitter fitter = letterText.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        letterScroll = scrollObject.GetComponent<ScrollRect>();
        letterScroll.viewport = viewport.GetComponent<RectTransform>();
        letterScroll.content = content;
        letterScroll.horizontal = false;
        letterScroll.movementType = ScrollRect.MovementType.Clamped;

        statusText = CreateText("Status", transform, 23, TextAnchor.MiddleCenter);
        Place(statusText.rectTransform, 0.05f, 0.20f, 0.95f, 0.28f);
        continueButton = CreateButton("ContinueCurrent", "이 캐릭터와 일상 계속하기", 0.115f, 0.19f);
        newCharacterButton = CreateButton("NewCharacter", "새로운 캐릭터 육성하기", 0.025f, 0.10f);
    }

    public void Show(string title, string letter, Action continueCurrent, Action startNew)
    {
        titleText.text = title;
        letterText.text = letter;
        SetStatus("현재 캐릭터와 남으면 육성과 탐험은 마무리돼요.\n할 일과 지난 기록은 어느 선택에서도 이어집니다.");
        continueButton.onClick.AddListener(() => continueCurrent());
        newCharacterButton.onClick.AddListener(() => startNew());
        Canvas.ForceUpdateCanvases();
        letterScroll.verticalNormalizedPosition = 1f;
    }

    public void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }

    private Text CreateText(string name, Transform parent, int fontSize, TextAnchor alignment)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(Text));
        root.transform.SetParent(parent, false);
        Text text = root.GetComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.color = new Color(0.98f, 0.94f, 0.86f);
        text.alignment = alignment;
        text.raycastTarget = false;
        text.supportRichText = false;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    private Button CreateButton(string name, string label, float bottom, float top)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        root.transform.SetParent(transform, false);
        Place(root.GetComponent<RectTransform>(), 0.06f, bottom, 0.94f, top);
        Image image = root.GetComponent<Image>();
        image.color = new Color(0.38f, 0.29f, 0.52f);
        Button button = root.GetComponent<Button>();
        button.targetGraphic = image;
        Text text = CreateText("Label", root.transform, 28, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform);
        text.text = label;
        return button;
    }

    private static void Place(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Stretch(RectTransform rect)
    {
        Place(rect, 0f, 0f, 1f, 1f);
    }
}
