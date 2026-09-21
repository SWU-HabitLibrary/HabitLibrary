using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public class BottonBar : MonoBehaviour
{
    public GameObject SchedulePanel;

    private SceneChange sceneChanger;

    private void Start()
    {
        sceneChanger = GameManager.Instance.sceneChanger;
        if (SceneManager.GetActiveScene().name != "Main")
        {
            return;
        }

        string requestedPanel = GameManager.Instance.ConsumeRequestedMainPanel();
        if (requestedPanel == "Schedule")
        {
            OpenSchedulePanel();
        }
        else if (requestedPanel == "Collection")
        {
            OpenCollectBook();
        }
        else if (requestedPanel == "Stats")
        {
            OpenStats();
        }
    }

    public void MoveExplorationScene()
    {
        string message = "게임 데이터를 불러오지 못했습니다.";
        if (GameManager.Instance == null || !GameManager.Instance.TryConsumeExplorationEnergy(out message))
        {
            GameServicesUI.ShowEnergyShop(message);
            return;
        }

        sceneChanger.ChangeScene("Exploration");
    }

    public void MoveMainScene()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.EndExplorationRun();
        }

        sceneChanger.ChangeScene("Main");
    }

    public void OpenSchedulePanel()
    {
        if (SchedulePanel != null)
        {
            SchedulePanel.SetActive(true);
            return;
        }

        ReturnToMainAndOpen("Schedule");
    }

    public void CloseSchedulePanel()
    {
        if (SchedulePanel != null)
        {
            SchedulePanel.SetActive(false);
        }
    }

    public void OpenCollectBook()
    {
        ChangeCategory category = FindObjectOfType<ChangeCategory>();
        if (category != null)
        {
            category.OpenCollectBook();
            return;
        }

        ReturnToMainAndOpen("Collection");
    }

    public void OpenStats()
    {
        GameObject statPanel = Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(candidate =>
                candidate.name == "Panel_Stat" &&
                candidate.scene == gameObject.scene);
        if (statPanel != null)
        {
            statPanel.SetActive(true);
            return;
        }

        ReturnToMainAndOpen("Stats");
    }

    private void ReturnToMainAndOpen(string panelName)
    {
        if (SceneManager.GetActiveScene().name == "Main")
        {
            Debug.LogWarning("The requested panel is missing from Main: " + panelName);
            return;
        }

        GameManager.Instance.RequestMainPanel(panelName);
        sceneChanger.ChangeScene("Main");
    }
}
