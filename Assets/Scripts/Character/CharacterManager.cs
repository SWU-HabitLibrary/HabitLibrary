using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class CharacterManager : MonoBehaviour
{
    public GameObject Panel_CreateCharacter;
    public InputField InputCharacterName;
    public Text GenderText;
    public Text AgeText;

    private const int MinAge = 10;
    private const int MaxAge = 19;
    private readonly string[] genders = { "소녀", "소년" };

    private SceneChange sceneChanger;
    private int currentAge = MinAge;
    private int currentGenderIndex;
    private Text creationStatus;

    private void Start()
    {
        sceneChanger = GameManager.Instance == null ? null : GameManager.Instance.sceneChanger;
        UpdateGenderText();
        UpdateAgeText();
        if (GameManager.Instance != null && GameManager.Instance.RequestedMainPanel == "CreateCharacter")
        {
            GameManager.Instance.ConsumeRequestedMainPanel();
            OpenCreateCharacterPanel();
        }
    }

    public void CreateCharacter()
    {
        string characterName = InputCharacterName == null
            ? string.Empty
            : InputCharacterName.text.Trim();
        if (string.IsNullOrEmpty(characterName))
        {
            ShowNameValidationMessage();
            return;
        }

        GameManager manager = GameManager.Instance;
        if (manager == null || !manager.TryCreateCharacter(characterName, genders[currentGenderIndex], currentAge))
        {
            ShowValidationMessage("저장하지 못했어요. 잠시 후 다시 시도해주세요");
            return;
        }

        if (creationStatus != null) creationStatus.text = string.Empty;
        if (sceneChanger != null) sceneChanger.ChangeScene("Main");
    }

    public void LeftButton_CharacterGender()
    {
        currentGenderIndex = currentGenderIndex == 0 ? genders.Length - 1 : currentGenderIndex - 1;
        UpdateGenderText();
    }

    public void RightButton_CharacterGender()
    {
        currentGenderIndex = (currentGenderIndex + 1) % genders.Length;
        UpdateGenderText();
    }

    public void UpdateGenderText()
    {
        if (GenderText != null)
        {
            GenderText.text = genders[currentGenderIndex];
        }
    }

    public void LeftButton_CharacterAge()
    {
        currentAge = currentAge <= MinAge ? MaxAge : currentAge - 1;
        UpdateAgeText();
    }

    public void RightButton_CharacterAge()
    {
        currentAge = currentAge >= MaxAge ? MinAge : currentAge + 1;
        UpdateAgeText();
    }

    public void UpdateAgeText()
    {
        if (AgeText != null)
        {
            AgeText.text = currentAge.ToString();
        }
    }

    public void StartButton()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null) return;
        if (manager.RequestedMainPanel == "CreateCharacter")
        {
            manager.ConsumeRequestedMainPanel();
            OpenCreateCharacterPanel();
            return;
        }
        List<Character> characters = manager.CharacterDatas;
        if (characters == null || characters.Count == 0 || characters[characters.Count - 1] == null)
        {
            OpenCreateCharacterPanel();
            return;
        }

        manager.curCharacter = characters[characters.Count - 1];
        if (sceneChanger != null)
        {
            bool endingChoicePending = manager.curCharacter.endingAchieved &&
                                       manager.curCharacter.lifeMode == CharacterLifeMode.Growing;
            sceneChanger.ChangeScene(endingChoicePending ? "Ending" : "Main");
        }
    }

    public void OpenCreateCharacterPanel()
    {
        if (Panel_CreateCharacter != null)
        {
            Panel_CreateCharacter.SetActive(true);
        }
    }

    public void CloseCreateCharacterPanel()
    {
        if (Panel_CreateCharacter != null)
        {
            Panel_CreateCharacter.SetActive(false);
        }
    }

    private void ShowNameValidationMessage()
    {
        ShowValidationMessage("이름을 입력해주세요");
    }

    private void ShowValidationMessage(string message)
    {
        if (InputCharacterName != null && InputCharacterName.placeholder is Text placeholder)
        {
            placeholder.text = message;
        }
        // A placeholder is hidden while a valid name is present, so save errors need their own label.
        if (InputCharacterName == null) return;
        if (creationStatus == null)
        {
            GameObject status = new GameObject("CharacterCreationStatus", typeof(RectTransform), typeof(Text));
            status.transform.SetParent(InputCharacterName.transform, false);
            creationStatus = status.GetComponent<Text>();
            creationStatus.font = InputCharacterName.textComponent == null
                ? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") : InputCharacterName.textComponent.font;
            creationStatus.fontSize = 24;
            creationStatus.color = new Color(0.55f, 0.17f, 0.20f);
            creationStatus.alignment = TextAnchor.UpperCenter;
            creationStatus.raycastTarget = false;
            RectTransform rect = creationStatus.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(0f, -90f);
            rect.offsetMax = new Vector2(0f, -10f);
        }
        creationStatus.text = message;
    }
}
