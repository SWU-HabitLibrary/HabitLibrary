using UnityEngine;

public class CharacterAppearence : MonoBehaviour
{
    public SpriteRenderer characterSpriteRenderer;
    public Sprite girlLittleSprite;
    public Sprite girlMiddleSprite;
    public Sprite girlBigSprite;
    public Sprite boyLittleSprite;
    public Sprite boyMiddleSprite;
    public Sprite boyBigSprite;

    private void Start()
    {
        UpdateCharacterAppearance();
    }

    public void UpdateCharacterAppearance()
    {
        if (GameManager.Instance == null || GameManager.Instance.curCharacter == null || characterSpriteRenderer == null)
        {
            return;
        }

        Character character = GameManager.Instance.curCharacter;
        int stage = GetAgeStageIndex(character.age);
        bool isGirl = character.gender == "소녀";
        characterSpriteRenderer.sprite = GetSprite(isGirl, stage);

        Animator animator = GetComponent<Animator>();
        if (animator != null)
        {
            animator.enabled = false;
        }

        CharacterAnimation characterAnimation = GetComponent<CharacterAnimation>();
        if (characterAnimation != null)
        {
            characterAnimation.ReloadAppearance();
        }
    }

    private Sprite GetSprite(bool isGirl, int stage)
    {
        if (isGirl)
        {
            if (stage == 0) return girlLittleSprite;
            if (stage == 1) return girlMiddleSprite;
            return girlBigSprite;
        }

        if (stage == 0) return boyLittleSprite;
        if (stage == 1) return boyMiddleSprite;
        return boyBigSprite;
    }

    private static int GetAgeStageIndex(int age)
    {
        if (age <= 13) return 0;
        if (age <= 16) return 1;
        return 2;
    }

    public static bool IsAnimationControllerCompatible(Character character)
    {
        return character != null && character.gender == "소녀" && GetAgeStageIndex(character.age) == 2;
    }

    public static string GetResourceAppearanceName(Character character)
    {
        if (character == null)
        {
            return string.Empty;
        }

        string genderPrefix = character.gender == "소녀" ? "F" : "M";
        string agePrefix;
        switch (GetAgeStageIndex(character.age))
        {
            case 0: agePrefix = "Little"; break;
            case 1: agePrefix = "Middle"; break;
            default: agePrefix = "Big"; break;
        }

        return genderPrefix + agePrefix;
    }
}
