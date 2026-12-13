using UnityEngine;
using UnityEngine.UI;

public class EndingManager : MonoBehaviour
{
    // Keep the scene's existing references and font; no replacement art is required.
    public Text typingText;
    public GameObject endingImage;

    private EndingContinuationView continuationView;

    private void Start()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.curCharacter == null)
        {
            Debug.LogError("Ending needs a current character.");
            return;
        }

        Canvas canvas = typingText == null ? FindObjectOfType<Canvas>() : typingText.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("Ending canvas is missing.");
            return;
        }
        if (typingText != null) typingText.gameObject.SetActive(false);
        if (endingImage != null) endingImage.SetActive(false);
        continuationView = EndingContinuationView.Create(canvas.transform, typingText == null ? null : typingText.font);
        bool endingSaved = manager.EnsureCurrentEndingRecorded();
        continuationView.Show(
            EndingLetter.GetResultTitle(manager.curCharacter, manager.endingObject == null ? null : manager.endingObject.dataList),
            EndingLetter.Build(manager.curCharacter, manager.endingObject == null ? null : manager.endingObject.dataList),
            ContinueWithCurrentCharacter,
            StartNewCharacter);
        if (!endingSaved) continuationView.SetStatus("엔딩을 저장하지 못했어요. 다시 선택하면 저장을 재시도합니다.");
    }

    public void ContinueWithCurrentCharacter()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || !manager.TryContinueWithCurrentCharacter())
        {
            if (continuationView != null) continuationView.SetStatus("저장하지 못했어요. 편지는 남아 있으니 다시 시도해주세요.");
            return;
        }
        if (manager.sceneChanger != null) manager.sceneChanger.ChangeScene("Main");
    }

    public void StartNewCharacter()
    {
        if (GameManager.Instance != null) GameManager.Instance.RequestNewCharacter();
    }
}
