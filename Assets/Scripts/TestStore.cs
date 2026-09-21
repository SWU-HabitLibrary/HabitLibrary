using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class TestStore : MonoBehaviour
{
    public GameObject event1Object;
    public GameObject event2Object;
    public Text eventText;

    private Coroutine eventCoroutine;
    private bool introPlayed;

    private void OnEnable()
    {
        if (event2Object != null)
        {
            event2Object.SetActive(introPlayed);
        }

        if (!introPlayed && eventCoroutine == null)
        {
            eventCoroutine = StartCoroutine(EventSequence());
        }
    }

    private void OnDisable()
    {
        if (eventCoroutine != null)
        {
            StopCoroutine(eventCoroutine);
            eventCoroutine = null;
        }
    }

    private IEnumerator EventSequence()
    {
        if (event1Object == null || event2Object == null || eventText == null)
        {
            Debug.LogError("Store intro references are missing.");
            eventCoroutine = null;
            yield break;
        }

        event2Object.SetActive(false);
        event1Object.SetActive(true);
        yield return StartCoroutine(FadeIn(event1Object, 1f));
        yield return StartCoroutine(TypeText(eventText, "똑똑-", 1f));
        yield return StartCoroutine(TypeText(eventText, "자네, 물건 살 생각 있나?", 2f));
        yield return new WaitForSeconds(1f);
        yield return StartCoroutine(FadeOut(event1Object, 1f));
        event1Object.SetActive(false);

        event2Object.SetActive(true);
        eventText.text = "";
        introPlayed = true;
        eventCoroutine = null;
    }

    private IEnumerator FadeIn(GameObject obj, float duration)
    {
        CanvasGroup canvasGroup = obj.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = obj.AddComponent<CanvasGroup>();
        }

        float startTime = Time.time;
        while (Time.time < startTime + duration)
        {
            canvasGroup.alpha = (Time.time - startTime) / duration;
            yield return null;
        }
        canvasGroup.alpha = 1f;
    }

    private IEnumerator FadeOut(GameObject obj, float duration)
    {
        CanvasGroup canvasGroup = obj.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = obj.AddComponent<CanvasGroup>();
        }

        float startTime = Time.time;
        while (Time.time < startTime + duration)
        {
            canvasGroup.alpha = 1f - (Time.time - startTime) / duration;
            yield return null;
        }
        canvasGroup.alpha = 0f;
    }

    private IEnumerator TypeText(Text textComponent, string textToType, float duration)
    {
        textComponent.text = "";
        float interval = textToType.Length == 0 ? 0f : duration / textToType.Length;
        foreach (char letter in textToType.ToCharArray())
        {
            textComponent.text += letter;
            yield return new WaitForSeconds(interval);
        }
    }
}
