using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CampaignContinuationUI
{
    public static void Install(Scene scene)
    {
        if (scene.name != "Main") return;
        GameObject settings = Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(item => item != null && item.scene == scene && item.name == "Panel_Setting");
        if (settings == null || settings.transform.Find("NewCharacterCampaign") != null) return;

        Font font = settings.GetComponentsInChildren<Text>(true)
            .Select(text => text.font).FirstOrDefault(candidate => candidate != null) ??
            Resources.FindObjectsOfTypeAll<Text>()
                .Where(text => text.gameObject.scene == scene)
                .Select(text => text.font).FirstOrDefault(candidate => candidate != null) ??
            Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        GameObject buttonObject = new GameObject("NewCharacterCampaign", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(settings.transform, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -250f);
        rect.sizeDelta = new Vector2(800f, 130f);
        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.35f, 0.25f, 0.55f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() =>
        {
            if (GameManager.Instance != null) GameManager.Instance.RequestNewCharacter();
        });
        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(15f, 10f);
        labelRect.offsetMax = new Vector2(-15f, -10f);
        Text label = labelObject.GetComponent<Text>();
        label.font = font;
        label.fontSize = 28;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = "새로운 캐릭터 육성\n할 일과 지난 기록은 이어집니다";
    }
}
