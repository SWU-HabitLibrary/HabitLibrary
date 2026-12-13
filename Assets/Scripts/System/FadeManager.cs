using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class FadeManager : MonoBehaviour
{
    public float fadeDuration = 0.5f;
    private Image fadeImage;
    private int fadeVersion;

    private void Awake()
    {
        fadeImage = GetComponent<Image>();
        if (fadeImage != null)
        {
            StartCoroutine(FadeIn());
        }
    }

    public IEnumerator FadeIn()
    {
        if (fadeImage == null)
        {
            yield break;
        }

        int version = ++fadeVersion;
        fadeImage.raycastTarget = true;
        float elapsedTime = 0.0f;
        Color c = fadeImage.color;

        while (elapsedTime < fadeDuration)
        {
            if (version != fadeVersion) yield break;
            elapsedTime += Time.unscaledDeltaTime;
            c.a = 1.0f - Mathf.Clamp01(elapsedTime / fadeDuration);
            fadeImage.color = c;
            yield return null;
        }

        if (version != fadeVersion) yield break;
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

        int version = ++fadeVersion;
        fadeImage.raycastTarget = true;
        float elapsedTime = 0.0f;
        Color c = fadeImage.color;

        while (elapsedTime < fadeDuration)
        {
            if (version != fadeVersion) yield break;
            elapsedTime += Time.unscaledDeltaTime;
            c.a = Mathf.Clamp01(elapsedTime / fadeDuration);
            fadeImage.color = c;
            yield return null;
        }

        if (version != fadeVersion) yield break;
        c.a = 1f;
        fadeImage.color = c;
    }

    public IEnumerator FadeOutAndLoadScene(string sceneName)
    {
        // SceneChange performs the fade before loading. Do not destroy its overlay mid-transition.
        SceneChange sceneChange = GameManager.Instance == null ? null : GameManager.Instance.sceneChanger;
        if (sceneChange != null) sceneChange.ChangeScene(sceneName);
        yield break;
    }

    public void FadeInPanel(GameObject panel)
    {
        StartCoroutine(FadeInPanelCoroutine(panel));
    }

    private IEnumerator FadeInPanelCoroutine(GameObject panel)
    {
        if (panel == null) yield break;
        Image panelImage = panel.GetComponent<Image>();
        panel.SetActive(true);
        if (panelImage == null) yield break;

        float elapsedTime = 0.0f;
        Color c = panelImage.color;

        while (elapsedTime < fadeDuration)
        {
            if (panelImage == null) yield break;
            elapsedTime += Time.unscaledDeltaTime;
            c.a = Mathf.Clamp01(elapsedTime / fadeDuration);
            panelImage.color = c;
            yield return null;
        }
        if (panelImage != null)
        {
            c.a = 1f;
            panelImage.color = c;
        }
    }
}
