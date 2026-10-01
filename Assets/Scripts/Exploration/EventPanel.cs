using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class EventPanel : MonoBehaviour
{
    public GameObject eventPanel;

    private TypingText typingText;
    private RectTransform choiceContainer;
    private ExplorationEventDefinition currentEvent;
    private string currentRewardId;
    private bool currentResultSaved;
    private EventState state;

    private enum EventState
    {
        Closed,
        Introduction,
        Choosing,
        Result
    }

    private void Awake()
    {
        typingText = GetComponent<TypingText>();
        if (typingText != null)
        {
            typingText.DialogueCompleted += OnDialogueCompleted;
        }
    }

    private void OnDestroy()
    {
        if (typingText != null)
        {
            typingText.DialogueCompleted -= OnDialogueCompleted;
        }
    }

    public void OpenEventPanel()
    {
        OpenEventPanel(gameObject.name);
    }

    public void OpenEventPanel(string triggerId)
    {
        if (state != EventState.Closed) return;
        currentRewardId = System.Guid.NewGuid().ToString("N");
        currentEvent = GameManager.Instance == null
            ? null
            : GameManager.Instance.SelectExplorationEvent();
        currentResultSaved = false;
        state = EventState.Introduction;
        SetChoiceContainerVisible(false);

        if (eventPanel != null)
        {
            eventPanel.SetActive(true);
        }

        SetNextButtonVisible(true);
        if (typingText == null)
        {
            Debug.LogError("TypingText is missing from EventManager.");
            CloseEventPanel();
            return;
        }

        if (currentEvent == null)
        {
            typingText.SetDialogues(new List<string>
            {
                "갈림길을 살펴보았지만 특별한 흔적은 발견하지 못했다."
            });
        }
        else
        {
            typingText.SetDialogues(BuildIntroductionLines(currentEvent));
        }
        typingText.PrintDialogue();
    }

    private void OnDialogueCompleted()
    {
        if (state == EventState.Introduction)
        {
            if (currentEvent != null && currentEvent.choices != null && currentEvent.choices.Count > 0)
            {
                ShowChoices();
            }
            else
            {
                FinishEvent(false);
            }
            return;
        }

        if (state == EventState.Result)
        {
            if (!currentResultSaved)
            {
                ShowChoices();
                return;
            }
            FinishEvent(currentResultSaved);
        }
    }

    private List<string> BuildIntroductionLines(ExplorationEventDefinition definition)
    {
        List<string> lines = new List<string> { "〈" + definition.title + "〉" };
        NpcDefinition npc = ExplorationStoryCatalog.GetNpc(definition.npcId);
        if (npc != null)
        {
            lines.Add(npc.name + " · " + npc.role);
        }

        if (definition.dialogue != null)
        {
            foreach (string line in definition.dialogue)
            {
                lines.Add(ReplaceTokens(line));
            }
        }
        return lines;
    }

    private string ReplaceTokens(string text)
    {
        string playerName = GameManager.Instance != null && GameManager.Instance.curCharacter != null
            ? GameManager.Instance.curCharacter.name
            : "당신";
        return (text ?? string.Empty).Replace("{player}", playerName);
    }

    private void ShowChoices()
    {
        state = EventState.Choosing;
        SetNextButtonVisible(false);
        EnsureChoiceContainer();
        ClearChoiceButtons();
        choiceContainer.gameObject.SetActive(true);

        foreach (ExplorationChoiceDefinition choice in currentEvent.choices)
        {
            ExplorationChoiceDefinition capturedChoice = choice;
            Button button = CreateChoiceButton(ReplaceTokens(choice.text));
            button.onClick.AddListener(() => SelectChoice(capturedChoice));
        }
    }

    private void SelectChoice(ExplorationChoiceDefinition choice)
    {
        if (state != EventState.Choosing)
        {
            return;
        }

        state = EventState.Result;
        SetChoiceButtonsInteractable(false);
        ExplorationChoiceOutcome outcome = null;
        currentResultSaved = GameManager.Instance != null &&
                             GameManager.Instance.ApplyExplorationChoice(currentEvent, choice, currentRewardId, out outcome);

        List<string> resultLines = new List<string>();
        if (!currentResultSaved)
        {
            resultLines.Add(outcome == null || string.IsNullOrEmpty(outcome.errorMessage)
                ? "탐험 결과를 저장하지 못했다. 잠시 후 다시 시도해 주세요."
                : outcome.errorMessage);
        }
        else
        {
            resultLines.Add(ReplaceTokens(outcome.resultText));
            string rewardSummary = BuildRewardSummary(outcome);
            if (!string.IsNullOrEmpty(rewardSummary))
            {
                resultLines.Add(rewardSummary);
            }
        }

        SetChoiceContainerVisible(false);
        SetNextButtonVisible(true);
        typingText.SetDialogues(resultLines);
        typingText.PrintDialogue();
    }

    private static string BuildRewardSummary(ExplorationChoiceOutcome outcome)
    {
        List<string> rewards = new List<string>();
        if (!string.IsNullOrEmpty(outcome.statName) && outcome.statAmount != 0)
        {
            rewards.Add(GetStatDisplayName(outcome.statName) + " " + FormatSigned(outcome.statAmount));
        }
        if (outcome.goldAmount != 0)
        {
            rewards.Add("골드 " + FormatSigned(outcome.goldAmount));
        }
        if (outcome.itemId > 0 && outcome.itemAmount > 0)
        {
            rewards.Add(GetItemDisplayName(outcome.itemId) + " x" + outcome.itemAmount);
        }
        if (!string.IsNullOrEmpty(outcome.npcId) && outcome.affinityAmount != 0)
        {
            NpcDefinition npc = ExplorationStoryCatalog.GetNpc(outcome.npcId);
            string npcName = npc == null ? "NPC" : npc.name;
            rewards.Add(npcName + " 호감도 " + FormatSigned(outcome.affinityAmount));
        }

        return rewards.Count == 0 ? string.Empty : "획득 · " + string.Join("  /  ", rewards);
    }

    private static string GetItemDisplayName(int itemId)
    {
        if (GameManager.Instance != null && GameManager.Instance.combatItemObject != null)
        {
            CombatItem item = GameManager.Instance.combatItemObject.dataList.Find(entry => entry.id == itemId);
            if (item != null)
            {
                return item.name;
            }
        }
        return "탐험 아이템";
    }

    private static string FormatSigned(int value)
    {
        return value > 0 ? "+" + value : value.ToString();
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
            default: return statName;
        }
    }

    private void FinishEvent(bool countAsCompleted)
    {
        bool shouldReturnHome = false;
        if (countAsCompleted && GameManager.Instance != null)
        {
            shouldReturnHome = GameManager.Instance.RegisterExplorationEvent();
        }

        if (shouldReturnHome)
        {
            SetNextButtonVisible(false);
            StartCoroutine(ReturnHomeAfterRun());
            return;
        }

        CloseEventPanel();
    }

    private IEnumerator ReturnHomeAfterRun()
    {
        if (typingText != null && typingText.dialogueText != null)
        {
            typingText.dialogueText.text = "아, 힘들었다. 오늘 탐험은 여기까지 하고 집으로 돌아가자.";
        }

        yield return new WaitForSecondsRealtime(1.8f);
        MoveMainScene();
    }

    public void CloseEventPanel()
    {
        state = EventState.Closed;
        currentEvent = null;
        currentResultSaved = false;
        SetChoiceContainerVisible(false);
        SetNextButtonVisible(true);

        if (eventPanel != null)
        {
            eventPanel.SetActive(false);
        }

        GameObject player = GameObject.FindWithTag("Player");
        Explore explore = player == null ? null : player.GetComponent<Explore>();
        if (explore != null)
        {
            explore.EndEvent();
        }
    }

    public void MoveMainScene()
    {
        CloseEventPanel();
        if (GameManager.Instance != null && GameManager.Instance.sceneChanger != null)
        {
            GameManager.Instance.EndExplorationRun();
            GameManager.Instance.sceneChanger.ChangeScene("Main");
        }
    }

    private void EnsureChoiceContainer()
    {
        if (choiceContainer != null)
        {
            return;
        }

        Transform parent = typingText != null && typingText.dialogueText != null
            ? typingText.dialogueText.transform.parent
            : eventPanel.transform;
        GameObject containerObject = new GameObject(
            "ChoiceContainer",
            typeof(RectTransform),
            typeof(VerticalLayoutGroup));
        choiceContainer = containerObject.GetComponent<RectTransform>();
        choiceContainer.SetParent(parent, false);
        choiceContainer.anchorMin = new Vector2(0.08f, 0.04f);
        choiceContainer.anchorMax = new Vector2(0.92f, 0.48f);
        choiceContainer.offsetMin = Vector2.zero;
        choiceContainer.offsetMax = Vector2.zero;

        VerticalLayoutGroup layout = containerObject.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 14f;
        layout.padding = new RectOffset(12, 12, 12, 12);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = true;
        layout.childForceExpandWidth = true;
    }

    private Button CreateChoiceButton(string label)
    {
        GameObject buttonObject = new GameObject(
            "ChoiceButton",
            typeof(RectTransform),
            typeof(Image),
            typeof(Button),
            typeof(LayoutElement));
        buttonObject.transform.SetParent(choiceContainer, false);

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.16f, 0.12f, 0.2f, 0.94f);
        Button button = buttonObject.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.3f, 0.22f, 0.38f, 1f);
        colors.pressedColor = new Color(0.1f, 0.08f, 0.14f, 1f);
        button.colors = colors;
        button.targetGraphic = image;
        buttonObject.GetComponent<LayoutElement>().minHeight = 78f;

        GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.SetParent(buttonObject.transform, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(24f, 8f);
        textRect.offsetMax = new Vector2(-24f, -8f);

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.text = label;
        text.font = typingText.dialogueText.font;
        text.fontSize = 31f;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return button;
    }

    private void ClearChoiceButtons()
    {
        if (choiceContainer == null)
        {
            return;
        }

        for (int i = choiceContainer.childCount - 1; i >= 0; i--)
        {
            Destroy(choiceContainer.GetChild(i).gameObject);
        }
    }

    private void SetChoiceButtonsInteractable(bool interactable)
    {
        if (choiceContainer == null)
        {
            return;
        }

        foreach (Button button in choiceContainer.GetComponentsInChildren<Button>())
        {
            button.interactable = interactable;
        }
    }

    private void SetChoiceContainerVisible(bool visible)
    {
        if (choiceContainer != null)
        {
            choiceContainer.gameObject.SetActive(visible);
        }
    }

    private void SetNextButtonVisible(bool visible)
    {
        if (typingText != null && typingText.nextBtn != null)
        {
            typingText.nextBtn.gameObject.SetActive(visible);
            typingText.nextBtn.interactable = visible;
        }
    }
}
