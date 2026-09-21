using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class FadeManager : MonoBehaviour
{
    public float fadeDuration = 0.5f;
    private Image fadeImage;
    private SceneChange sceneChange;

    private void Awake()
    {
        fadeImage = GetComponent<Image>();
        if (fadeImage != null)
        {
            StartCoroutine(FadeIn());
        }
    }

    void Start()
    {
        sceneChange = GameManager.Instance.GetComponent<SceneChange>();
    }

    public IEnumerator FadeIn()
    {
        if (fadeImage == null)
        {
            yield break;
        }

        fadeImage.raycastTarget = true;
        float elapsedTime = 0.0f;
        Color c = fadeImage.color;

        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.unscaledDeltaTime;
            c.a = 1.0f - Mathf.Clamp01(elapsedTime / fadeDuration);
            fadeImage.color = c;
            yield return null;
        }

        c.a = 0f;
        fadeImage.color = c;
        fadeImage.raycastTarget = false;
    }

    public IEnumerator FadeOut()
    {
        if (fadeImage == null)
        {
            yield break;
        }

        fadeImage.raycastTarget = true;
        float elapsedTime = 0.0f;
        Color c = fadeImage.color;

        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.unscaledDeltaTime;
            c.a = Mathf.Clamp01(elapsedTime / fadeDuration);
            fadeImage.color = c;
            yield return null;
        }

        c.a = 1f;
        fadeImage.color = c;
    }

    public IEnumerator FadeOutAndLoadScene(string sceneName)
    {
        yield return FadeOut();
        sceneChange.ChangeScene(sceneName);
        Destroy(gameObject);  // 페이드 아웃 후 오브젝트 삭제
    }

    public void FadeInPanel(GameObject panel)
    {
        StartCoroutine(FadeInPanelCoroutine(panel));
    }

    private IEnumerator FadeInPanelCoroutine(GameObject panel)
    {
        Image panelImage = panel.GetComponent<Image>();
        panel.SetActive(true);

        float elapsedTime = 0.0f;
        Color c = panelImage.color;

        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.deltaTime;
            c.a = Mathf.Clamp01(elapsedTime / fadeDuration);
            panelImage.color = c;
            yield return null;
        }
    }
}
