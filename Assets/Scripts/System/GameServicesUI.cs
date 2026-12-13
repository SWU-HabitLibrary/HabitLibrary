using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameServicesUI : MonoBehaviour
{
    private static GameServicesUI activeInstance;

    private Font font;
    private Text energyText;
    private Text shopEnergyText;
    private Text shopStatusText;
    private GameObject shopPanel;
    private Toggle notificationToggle;
    private Text notificationHourText;
    private Text notificationMinuteText;
    private Text notificationStatusText;
    private int notificationHour;
    private int notificationMinute;

    public static void Install(Scene scene)
    {
        if (scene.name != "Main" && scene.name != "Exploration")
        {
            return;
        }

        Canvas canvas = Resources.FindObjectsOfTypeAll<Canvas>()
            .FirstOrDefault(item => item != null && item.gameObject.scene == scene && item.isRootCanvas);
        if (canvas == null || canvas.transform.Find("GameServicesUI") != null)
        {
            return;
        }

        GameObject root = new GameObject("GameServicesUI", typeof(RectTransform), typeof(GameServicesUI));
        root.transform.SetParent(canvas.transform, false);
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        GameServicesUI instance = root.GetComponent<GameServicesUI>();
        activeInstance = instance;
        instance.Build(scene);
    }

    public static void ShowEnergyShop(string message = "")
    {
        if (activeInstance == null)
        {
            Debug.LogWarning(string.IsNullOrEmpty(message) ? "Energy shop UI is not available." : message);
            return;
        }

        activeInstance.OpenEnergyShop(message);
    }

    private void Build(Scene scene)
    {
        font = GetComponentInParent<Canvas>().GetComponentsInChildren<Text>(true)
            .Select(text => text.font).FirstOrDefault(candidate => candidate != null)
            ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        BuildEnergyHud();
        BuildEnergyShop();
        if (scene.name == "Main")
        {
            BuildNotificationSettings(scene);
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.ExplorationEnergyChanged += RefreshEnergy;
        }
        if (EnergyMonetizationService.Instance != null)
        {
            EnergyMonetizationService.Instance.StatusChanged += RefreshShopStatus;
        }
        if (NotificationService.Instance != null)
            NotificationService.Instance.PreferencesChanged += RefreshNotificationPreferences;
        RefreshEnergy();
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.ExplorationEnergyChanged -= RefreshEnergy;
        }
        if (EnergyMonetizationService.Instance != null)
        {
            EnergyMonetizationService.Instance.StatusChanged -= RefreshShopStatus;
        }
        if (NotificationService.Instance != null)
            NotificationService.Instance.PreferencesChanged -= RefreshNotificationPreferences;
        if (activeInstance == this)
        {
            activeInstance = null;
        }
    }

    private void BuildEnergyHud()
    {
        GameObject hud = CreatePanel("EnergyHud", transform, new Color(0.13f, 0.1f, 0.22f, 0.92f));
        RectTransform rect = hud.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-28f, -28f);
        rect.sizeDelta = new Vector2(300f, 96f);

        Button button = hud.AddComponent<Button>();
        button.targetGraphic = hud.GetComponent<Image>();
        button.onClick.AddListener(() => OpenEnergyShop(string.Empty));
        energyText = CreateText("EnergyText", hud.transform, "⚡ 3/3", 30, TextAnchor.MiddleCenter);
        Stretch(energyText.rectTransform, 8f);
    }

    private void BuildEnergyShop()
    {
        shopPanel = CreatePanel("EnergyShopPanel", transform, new Color(0.08f, 0.06f, 0.14f, 0.97f));
        RectTransform rect = shopPanel.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(800f, 570f);

        Text title = CreateText("Title", shopPanel.transform, "탐험 에너지", 38, TextAnchor.MiddleCenter);
        Place(title.rectTransform, 0f, 218f, 700f, 64f);
        shopEnergyText = CreateText("Energy", shopPanel.transform, "3/3", 46, TextAnchor.MiddleCenter);
        Place(shopEnergyText.rectTransform, 0f, 135f, 700f, 70f);

        Button adButton = CreateButton(
            "RewardedAdButton",
            shopPanel.transform,
            "광고 보고 에너지 +1",
            new Vector2(0f, 35f),
            new Vector2(650f, 82f));
        adButton.onClick.AddListener(() =>
        {
            if (EnergyMonetizationService.Instance != null)
            {
                EnergyMonetizationService.Instance.ShowRewardedEnergyAd();
            }
        });

        string price = EnergyMonetizationService.Instance == null
            ? "₩1,000"
            : EnergyMonetizationService.Instance.LocalizedEnergyPrice;
        Button purchaseButton = CreateButton(
            "PurchaseEnergyButton",
            shopPanel.transform,
            price + " · 에너지 +3",
            new Vector2(0f, -65f),
            new Vector2(650f, 82f));
        purchaseButton.onClick.AddListener(() =>
        {
            if (EnergyMonetizationService.Instance != null)
            {
                EnergyMonetizationService.Instance.PurchaseEnergyPack();
            }
        });

        shopStatusText = CreateText("Status", shopPanel.transform, string.Empty, 24, TextAnchor.MiddleCenter);
        Place(shopStatusText.rectTransform, 0f, -150f, 700f, 70f);

        Button closeButton = CreateButton(
            "Close",
            shopPanel.transform,
            "닫기",
            new Vector2(0f, -235f),
            new Vector2(280f, 64f));
        closeButton.onClick.AddListener(() => shopPanel.SetActive(false));
        shopPanel.SetActive(false);
    }

    private void BuildNotificationSettings(Scene scene)
    {
        GameObject settingsPanel = Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(item => item != null && item.name == "Panel_Setting" && item.scene == scene);
        if (settingsPanel == null || settingsPanel.transform.Find("DailyNotificationSettings") != null)
        {
            return;
        }

        Button plannerSettings = CreateButton("TodoPlannerSettings", settingsPanel.transform,
            "할 일 · 루틴 설정", new Vector2(0f, 480f), new Vector2(800f, 75f), true);
        plannerSettings.onClick.AddListener(() =>
        {
            ScheduleManager manager = Resources.FindObjectsOfTypeAll<ScheduleManager>()
                .FirstOrDefault(item => item != null && item.gameObject.scene == scene);
            if (manager != null) manager.OpenPlannerSettings();
        });

        GameObject panel = CreatePanel(
            "DailyNotificationSettings",
            settingsPanel.transform,
            new Color(0.14f, 0.11f, 0.22f, 0.94f));
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 90f);
        rect.sizeDelta = new Vector2(880f, 330f);
        notificationStatusText = CreateText("NotificationStatus", settingsPanel.transform, string.Empty, 24, TextAnchor.MiddleCenter);
        notificationStatusText.rectTransform.anchorMin = notificationStatusText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        notificationStatusText.rectTransform.anchoredPosition = new Vector2(0f, 45f);
        notificationStatusText.rectTransform.sizeDelta = new Vector2(880f, 72f);

        Text title = CreateText("Title", panel.transform, "하루 한 번 투두 알림", 32, TextAnchor.MiddleCenter);
        Place(title.rectTransform, 0f, 265f, 760f, 50f, true);

        NotificationPreferences preferences = NotificationService.Instance == null
            ? new NotificationPreferences()
            : NotificationService.Instance.Preferences;
        notificationHour = preferences.hour;
        notificationMinute = preferences.minute;
        notificationToggle = CreateToggle(panel.transform, "알림 켜기", preferences.enabled);

        Button hourButton = CreateButton(
            "Hour",
            panel.transform,
            string.Empty,
            new Vector2(-180f, 125f),
            new Vector2(280f, 70f),
            true);
        notificationHourText = hourButton.GetComponentInChildren<Text>();
        hourButton.onClick.AddListener(() =>
        {
            notificationHour = (notificationHour + 1) % 24;
            RefreshNotificationTimeText();
        });

        Button minuteButton = CreateButton(
            "Minute",
            panel.transform,
            string.Empty,
            new Vector2(180f, 125f),
            new Vector2(280f, 70f),
            true);
        notificationMinuteText = minuteButton.GetComponentInChildren<Text>();
        minuteButton.onClick.AddListener(() =>
        {
            notificationMinute = (notificationMinute + 5) % 60;
            RefreshNotificationTimeText();
        });

        Button saveButton = CreateButton(
            "SaveNotification",
            panel.transform,
            "알림 설정 저장",
            new Vector2(0f, 40f),
            new Vector2(500f, 70f),
            true);
        saveButton.onClick.AddListener(SaveNotificationSettings);
        RefreshNotificationTimeText();
    }

    private Toggle CreateToggle(Transform parent, string label, bool isOn)
    {
        GameObject root = new GameObject("NotificationToggle", typeof(RectTransform), typeof(Toggle));
        root.transform.SetParent(parent, false);
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -100f);
        rect.sizeDelta = new Vector2(430f, 60f);

        GameObject background = CreatePanel("Background", root.transform, new Color(1f, 1f, 1f, 0.3f));
        Place(background.GetComponent<RectTransform>(), -175f, 0f, 54f, 54f);
        GameObject checkmark = CreatePanel("Checkmark", background.transform, new Color(0.45f, 0.9f, 0.6f, 1f));
        Stretch(checkmark.GetComponent<RectTransform>(), 10f);
        Text text = CreateText("Label", root.transform, label, 28, TextAnchor.MiddleLeft);
        Place(text.rectTransform, 55f, 0f, 300f, 60f);

        Toggle toggle = root.GetComponent<Toggle>();
        toggle.targetGraphic = background.GetComponent<Image>();
        toggle.graphic = checkmark.GetComponent<Image>();
        toggle.isOn = isOn;
        return toggle;
    }

    private void SaveNotificationSettings()
    {
        if (NotificationService.Instance != null)
        {
            NotificationService.Instance.SetPreferences(
                notificationToggle != null && notificationToggle.isOn,
                notificationHour,
                notificationMinute);
        }
    }

    private void RefreshNotificationTimeText()
    {
        if (notificationHourText != null)
        {
            notificationHourText.text = "시  " + notificationHour.ToString("00");
        }
        if (notificationMinuteText != null)
        {
            notificationMinuteText.text = "분  " + notificationMinute.ToString("00");
        }
    }

    private void RefreshNotificationPreferences()
    {
        NotificationService service = NotificationService.Instance;
        if (service == null || notificationToggle == null) return;
        notificationToggle.SetIsOnWithoutNotify(service.Preferences.enabled);
        notificationHour = service.Preferences.hour;
        notificationMinute = service.Preferences.minute;
        RefreshNotificationTimeText();
        if (notificationStatusText != null) notificationStatusText.text = service.LastStatus;
    }

    private void OpenEnergyShop(string message)
    {
        if (shopPanel == null)
        {
            return;
        }

        shopPanel.SetActive(true);
        shopPanel.transform.SetAsLastSibling();
        if (shopStatusText != null)
        {
            shopStatusText.text = message ?? string.Empty;
        }
        RefreshEnergy();
    }

    private void RefreshEnergy()
    {
        GameManager manager = GameManager.Instance;
        string value = manager == null ? "0/3" : manager.GetExplorationEnergyDisplay();
        int remaining = manager == null ? 0 : manager.GetRemainingDailyExplorations();
        if (energyText != null)
        {
            energyText.text = "에너지 " + value + "\n오늘 탐험 " + remaining + "/6회 남음";
            energyText.fontSize = 23;
        }
        if (shopEnergyText != null)
        {
            shopEnergyText.text = value + " · 오늘 " + remaining + "회 남음";
        }
    }

    private void RefreshShopStatus()
    {
        RefreshEnergy();
        if (shopStatusText != null && EnergyMonetizationService.Instance != null)
        {
            shopStatusText.text = EnergyMonetizationService.Instance.LastStatus;
        }
    }

    private GameObject CreatePanel(string name, Transform parent, Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(parent, false);
        panel.GetComponent<Image>().color = color;
        return panel;
    }

    private Text CreateText(string name, Transform parent, string value, int size, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        Text text = textObject.GetComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.color = Color.white;
        text.alignment = alignment;
        text.text = value;
        text.raycastTarget = false;
        return text;
    }

    private Button CreateButton(
        string name,
        Transform parent,
        string label,
        Vector2 position,
        Vector2 size,
        bool topAnchored = false)
    {
        GameObject buttonObject = CreatePanel(name, parent, new Color(0.35f, 0.25f, 0.55f, 1f));
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = topAnchored ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = topAnchored ? new Vector2(position.x, -position.y) : position;
        rect.sizeDelta = size;
        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = buttonObject.GetComponent<Image>();
        Text text = CreateText("Text", buttonObject.transform, label, 27, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform, 8f);
        return button;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height, bool topAnchored = false)
    {
        rect.anchorMin = rect.anchorMax = topAnchored ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = topAnchored ? new Vector2(x, -y) : new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Stretch(RectTransform rect, float padding)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(padding, padding);
        rect.offsetMax = new Vector2(-padding, -padding);
    }
}
