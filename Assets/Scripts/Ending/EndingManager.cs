using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class EndingManager : MonoBehaviour
{
    public Text typingText;
    public GameObject endingImage;
    private SceneChange sceneChange;

    private string[] endingTexts;
    private string endingAchievedMessage;

    private void Start()
    {
        if (typingText == null || endingImage == null)
        {
            Debug.LogError("Ending UI references are missing.");
            return;
        }

        typingText.text = "";
        sceneChange = GameManager.Instance == null ? null : GameManager.Instance.sceneChanger;
        ConfigureEndingText();
        StartCoroutine(PlayEndingSequence());
    }

    private void ConfigureEndingText()
    {
        Ending ending = null;
        Ending relationshipEnding = null;
        bool isMarriageEnding = false;
        if (GameManager.Instance != null && GameManager.Instance.endingObject != null)
        {
            int careerEndingId = GameManager.Instance.LastEndingId != 0
                ? GameManager.Instance.LastEndingId
                : GameManager.Instance.curCharacter == null ? 0 : GameManager.Instance.curCharacter.careerEndingId;
            int romanceEndingId = GameManager.Instance.LastRomanceEndingId != 0
                ? GameManager.Instance.LastRomanceEndingId
                : GameManager.Instance.curCharacter == null ? 0 : GameManager.Instance.curCharacter.romanceEndingId;
            ending = GameManager.Instance.endingObject.dataList.FirstOrDefault(item =>
                item.id == careerEndingId);
            int friendshipEndingId = GameManager.Instance.LastFriendshipEndingId != 0
                ? GameManager.Instance.LastFriendshipEndingId
                : GameManager.Instance.curCharacter == null ? 0 : GameManager.Instance.curCharacter.friendshipEndingId;
            relationshipEnding = GameManager.Instance.endingObject.dataList.FirstOrDefault(item =>
                item.id == romanceEndingId);
            isMarriageEnding = relationshipEnding != null;
            if (relationshipEnding == null)
            {
                relationshipEnding = GameManager.Instance.endingObject.dataList.FirstOrDefault(item =>
                    item.id == friendshipEndingId);
            }
        }

        if (ending == null)
        {
            ending = new Ending
            {
                id = 5000,
                name = "마을의 견습생",
                description = "작은 약속을 지키며 자신에게 맞는 모험의 길을 찾기 시작했습니다."
            };
        }

        endingTexts = relationshipEnding == null
            ? new[]
            {
                "30일 동안 쌓아온 작은 실천이 하나의 길이 되었습니다.",
                ending.description
            }
            : new[]
            {
                "30일 동안 쌓아온 작은 실천이 하나의 길이 되었습니다.",
                ending.description,
                relationshipEnding.description
            };
        endingAchievedMessage = relationshipEnding == null
            ? "직업 엔딩 · " + ending.name
            : "직업 엔딩 · " + ending.name + "\n" +
              (isMarriageEnding ? "결혼 엔딩 · " : "친구 엔딩 · ") + relationshipEnding.name;
    }

    private IEnumerator PlayEndingSequence()
    {
        foreach (string text in endingTexts)
        {
            yield return StartCoroutine(TypeText(text));
            yield return new WaitForSeconds(1.0f); // 다음 텍스트 출력 전 잠시 대기
        }

        yield return StartCoroutine(FadeInEndingImage());
        yield return StartCoroutine(TypeText(endingAchievedMessage));
        yield return new WaitForSeconds(2.0f);
        if (sceneChange != null)
        {
            sceneChange.ChangeScene("Title");
        }
    }

    private IEnumerator TypeText(string text)
    {
        typingText.text = "";

        foreach (char letter in text.ToCharArray())
        {
            typingText.text += letter;
            yield return new WaitForSeconds(0.05f); // 타이핑 속도 조절
        }

        yield return new WaitForSeconds(1.0f); // 다음 텍스트 출력 전 잠시 대기
    }

    private IEnumerator FadeInEndingImage()
    {
        endingImage.SetActive(true);
        Image imageComponent = endingImage.GetComponent<Image>();
        float duration = 2.0f;
        float currentTime = 0.0f;

        while (currentTime < duration)
        {
            currentTime += Time.deltaTime;
            float alpha = Mathf.Clamp01(currentTime / duration);
            imageComponent.color = new Color(imageComponent.color.r, imageComponent.color.g, imageComponent.color.b, alpha);
            yield return null;
        }
    }
}
