using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class ScheduleItem : MonoBehaviour
{
    public long scheduleId;

    private bool isProcessing;
    private Button successButton;
    private Button failButton;

    private void Start()
    {
        if (transform.childCount < 4)
        {
            Debug.LogError("Schedule item prefab must have text, edit, success, and fail children.");
            return;
        }

        successButton = transform.GetChild(2).GetComponent<Button>();
        failButton = transform.GetChild(3).GetComponent<Button>();
        successButton.onClick.AddListener(() => UpdateSchedule(ProgressType.Successful));
        failButton.onClick.AddListener(() => UpdateSchedule(ProgressType.Failed));
    }

    private void UpdateSchedule(ProgressType progressType)
    {
        if (isProcessing)
        {
            return;
        }

        ScheduleManager scheduleManager = FindScheduleManager();
        Schedule schedule = scheduleManager == null ? null : scheduleManager.GetScheduleDataById(scheduleId);
        if (schedule == null)
        {
            Debug.LogWarning("The selected todo no longer exists.");
            return;
        }

        isProcessing = true;
        SetButtonsInteractable(false);

        NLPManager nlpManager = NLPManager.Instance;
        if (nlpManager == null)
        {
            CompleteResolution(
                scheduleManager,
                progressType,
                Tuple.Create(NLPManager.UnclassifiedStat, 0f));
            return;
        }

        StartCoroutine(nlpManager.AnalyzeText(
            schedule.content,
            result => CompleteResolution(scheduleManager, progressType, result)));
    }

    private void CompleteResolution(
        ScheduleManager scheduleManager,
        ProgressType progressType,
        Tuple<string, float> classification)
    {
        string statName = classification == null
            ? NLPManager.UnclassifiedStat
            : classification.Item1;

        float score = classification == null ? 0f : classification.Item2;
        int magnitude = statName == NLPManager.UnclassifiedStat
            ? 1
            : Mathf.Clamp(Mathf.RoundToInt(score), 1, 3);
        int amount = progressType == ProgressType.Successful ? magnitude : 0;

        if (!scheduleManager.TryResolveSchedule(scheduleId, progressType, statName, amount))
        {
            isProcessing = false;
            SetButtonsInteractable(true);
        }
    }

    private ScheduleManager FindScheduleManager()
    {
        GameObject managerObject = GameObject.FindWithTag("ScheduleManager");
        return managerObject == null ? null : managerObject.GetComponent<ScheduleManager>();
    }

    private void SetButtonsInteractable(bool interactable)
    {
        if (successButton != null)
        {
            successButton.interactable = interactable;
        }

        if (failButton != null)
        {
            failButton.interactable = interactable;
        }
    }
}
