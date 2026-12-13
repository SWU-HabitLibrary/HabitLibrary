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
        if (successButton == null || failButton == null)
        {
            Debug.LogError("Schedule item success and fail children must each have a Button component.");
            return;
        }

        Text successLabel = successButton.GetComponentInChildren<Text>();
        Text incompleteLabel = failButton.GetComponentInChildren<Text>();
        if (successLabel != null) successLabel.text = "완료";
        if (incompleteLabel != null) incompleteLabel.text = "미완료 처리";
        successButton.onClick.AddListener(() => UpdateSchedule(ProgressType.Successful));
        failButton.onClick.AddListener(() =>
        {
            GameObject managerObject = GameObject.FindWithTag("ScheduleManager");
            ScheduleManager view = managerObject == null ? null : managerObject.GetComponent<ScheduleManager>();
            if (view != null) view.OpenIncompleteMenu(scheduleId, false);
        });
    }

    private void UpdateSchedule(ProgressType progressType)
    {
        if (isProcessing)
        {
            return;
        }

        GameObject managerObject = GameObject.FindWithTag("ScheduleManager");
        ScheduleManager scheduleManager = managerObject == null ? null : managerObject.GetComponent<ScheduleManager>();
        Schedule schedule = scheduleManager == null ? null : scheduleManager.GetScheduleDataById(scheduleId);
        if (schedule == null)
        {
            Debug.LogWarning("The selected todo no longer exists.");
            return;
        }

        isProcessing = true;
        SetButtonsInteractable(false);

        // Classification is kept private. Daily growth is calculated after the day ends.
        int amount = progressType == ProgressType.Successful ? 1 : 0;

        if (!scheduleManager.TryResolveSchedule(scheduleId, progressType, NLPManager.UnclassifiedStat, amount))
        {
            isProcessing = false;
            SetButtonsInteractable(true);
        }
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
