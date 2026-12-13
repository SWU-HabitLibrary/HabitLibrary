using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TypingText : MonoBehaviour
{
    public TMP_Text dialogueText;
    public Button nextBtn;
    public List<Scenario> dialogues;

    public event Action DialogueCompleted;

    private int currentIndex;
    private string currentDialogue = string.Empty;
    private Coroutine typingCoroutine;
    private bool hasCustomDialogues;

    private void Start()
    {
        if (nextBtn != null)
        {
            nextBtn.onClick.AddListener(OnNextButtonClick);
        }

        if (!hasCustomDialogues && GameManager.Instance != null && GameManager.Instance.scenarioObject != null)
        {
            dialogues = GameManager.Instance.scenarioObject.dataList;
        }

        if (dialogues == null)
        {
            dialogues = new List<Scenario>();
        }
    }

    private void OnNextButtonClick()
    {
        PrintDialogue();
    }

    public void ResetDialogue()
    {
        if (typingCoroutine != null)
        {
            StopCoroutine(typingCoroutine);
            typingCoroutine = null;
        }

        currentIndex = 0;
        currentDialogue = string.Empty;
        if (dialogueText != null)
        {
            dialogueText.text = string.Empty;
        }
    }

    public void SetDialogues(IEnumerable<string> lines)
    {
        ResetDialogue();
        hasCustomDialogues = true;
        dialogues = new List<Scenario>();
        if (lines == null)
        {
            return;
        }

        int id = 0;
        foreach (string line in lines)
        {
            dialogues.Add(new Scenario(id++, line ?? string.Empty));
        }
    }

    public void PrintDialogue()
    {
        if (typingCoroutine != null)
        {
            FinishCurrentLine();
            return;
        }

        if (dialogues == null || currentIndex >= dialogues.Count)
        {
            DialogueCompleted?.Invoke();
            return;
        }

        Scenario line = dialogues[currentIndex];
        currentDialogue = line == null ? string.Empty : line.content ?? string.Empty;
        // An empty line completes without yielding; assigning its completed Coroutine
        // handle would make the next click skip a second line.
        if (string.IsNullOrEmpty(currentDialogue) || dialogueText == null)
        {
            if (dialogueText != null) dialogueText.text = currentDialogue;
            currentIndex++;
            return;
        }
        typingCoroutine = StartCoroutine(TypeCurrentDialogue());
    }

    private void FinishCurrentLine()
    {
        StopCoroutine(typingCoroutine);
        typingCoroutine = null;
        if (dialogueText != null)
        {
            dialogueText.text = currentDialogue;
        }
        currentIndex++;
    }

    private IEnumerator TypeCurrentDialogue()
    {
        if (dialogueText != null)
        {
            dialogueText.text = string.Empty;
            foreach (char letter in currentDialogue)
            {
                dialogueText.text += letter;
                yield return new WaitForSeconds(0.05f);
            }
        }

        typingCoroutine = null;
        currentIndex++;
    }

    private void OnDisable()
    {
        // Disabling the GameObject stops its coroutines without clearing their handles.
        if (typingCoroutine != null) FinishCurrentLine();
    }

    private void OnDestroy()
    {
        if (nextBtn != null) nextBtn.onClick.RemoveListener(OnNextButtonClick);
    }
}
