using System.Collections.Generic;
using System.Linq;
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

    private void Start()
    {
        sceneChanger = GameManager.Instance.sceneChanger;
        UpdateGenderText();
        UpdateAgeText();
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

        Character newCharacter = new Character(
            GetNextCharacterId(),
            characterName,
            genders[currentGenderIndex],
            currentAge);

        GameManager.Instance.curCharacter = newCharacter;
        GameManager.Instance.CharacterDatas.Add(newCharacter);
        if (!GameManager.Instance.SaveCurrentCharacter())
        {
            GameManager.Instance.CharacterDatas.Remove(newCharacter);
            GameManager.Instance.curCharacter = null;
            return;
        }

        sceneChanger.ChangeScene("Main");
    }

    private int GetNextCharacterId()
    {
        List<Character> characters = GameManager.Instance.CharacterDatas;
        return characters == null || characters.Count == 0
            ? 1
            : characters.Max(character => character.id) + 1;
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
        List<Character> characters = GameManager.Instance.CharacterDatas;
        if (characters == null || characters.Count == 0 || characters[characters.Count - 1].endingAchieved)
        {
            OpenCreateCharacterPanel();
            return;
        }

        GameManager.Instance.curCharacter = characters[characters.Count - 1];
        sceneChanger.ChangeScene("Main");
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
        if (InputCharacterName != null && InputCharacterName.placeholder is Text placeholder)
        {
            placeholder.text = "이름을 입력해주세요";
        }
    }
}
