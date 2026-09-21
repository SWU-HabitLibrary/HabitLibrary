using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneChange : MonoBehaviour
{
    private bool isChangingScene;

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        isChangingScene = false;
        GameObject fadeImageObject = GameObject.FindWithTag("FadeImage");
        FadeManager fadeManager = fadeImageObject == null
            ? null
            : fadeImageObject.GetComponent<FadeManager>();
        if (fadeManager != null)
        {
            StartCoroutine(fadeManager.FadeIn());
        }
    }

    public void ChangeScene(string sceneName)
    {
        if (isChangingScene || string.IsNullOrWhiteSpace(sceneName))
        {
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError("Scene is not available in Build Settings: " + sceneName);
            return;
        }

        isChangingScene = true;
        StartCoroutine(FadeOutAndChangeScene(sceneName));
    }

    private IEnumerator FadeOutAndChangeScene(string sceneName)
    {
        GameObject fadeImageObject = GameObject.FindWithTag("FadeImage");
        FadeManager fadeManager = fadeImageObject == null
            ? null
            : fadeImageObject.GetComponent<FadeManager>();
        if (fadeManager != null)
        {
            yield return StartCoroutine(fadeManager.FadeOut());
        }

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
        while (operation != null && !operation.isDone)
        {
            yield return null;
        }
    }
}
