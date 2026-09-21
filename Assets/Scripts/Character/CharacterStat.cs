using UnityEngine;
using UnityEngine.UI;

public class CharacterStat : MonoBehaviour
{
    public Text[] characterStates;

    private const int HpIndex = 0;
    private const int MpIndex = 1;
    private const int IntelligenceIndex = 2;
    private const int GoldIndex = 3;
    private Text extendedStatsText;

    private void OnEnable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.CharacterDataChanged += UpdateCharacterStats;
        }

        UpdateCharacterStats();
    }

    private void OnDisable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.CharacterDataChanged -= UpdateCharacterStats;
        }
    }

    public void UpdateCharacterStats()
    {
        if (GameManager.Instance == null || GameManager.Instance.curCharacter == null ||
            characterStates == null || characterStates.Length <= GoldIndex)
        {
            return;
        }

        Character character = GameManager.Instance.curCharacter;
        characterStates[HpIndex].text = character.hp.ToString();
        characterStates[MpIndex].text = character.mp.ToString();
        characterStates[IntelligenceIndex].text = character.intelligence.ToString();
        characterStates[GoldIndex].text = character.gold + " G";

        EnsureExtendedStatsText();
        if (extendedStatsText != null)
        {
            extendedStatsText.text = string.Format(
                "집중력 {0}  창의력 {1}  사교력 {2}\n" +
                "성실성 {3}  공감성 {4}\n" +
                "마력 {5}  검술 {6}  마법 {7}\n" +
                "신성력 {8}  연금술 {9}  생존술 {10}",
                character.mp,
                character.creativity,
                character.social,
                character.discipline,
                character.empathy,
                character.mana,
                character.swordsmanship,
                character.magic,
                character.divinity,
                character.alchemy,
                character.survival);
        }
    }

    private void EnsureExtendedStatsText()
    {
        if (extendedStatsText != null || characterStates == null || characterStates.Length == 0 ||
            characterStates[0] == null)
        {
            return;
        }

        Transform statePanel = characterStates[0].transform.parent == null
            ? null
            : characterStates[0].transform.parent.parent;
        if (statePanel == null)
        {
            return;
        }

        GameObject textObject = new GameObject(
            "ExtendedStats",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Text),
            typeof(LayoutElement));
        textObject.transform.SetParent(statePanel, false);

        LayoutElement layoutElement = textObject.GetComponent<LayoutElement>();
        layoutElement.ignoreLayout = true;

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 12f);
        rect.sizeDelta = new Vector2(-100f, 240f);

        extendedStatsText = textObject.GetComponent<Text>();
        Text template = characterStates[0];
        extendedStatsText.font = template.font;
        extendedStatsText.fontSize = Mathf.Max(24, template.fontSize - 14);
        extendedStatsText.color = template.color;
        extendedStatsText.alignment = TextAnchor.MiddleCenter;
        extendedStatsText.raycastTarget = false;
    }
}
