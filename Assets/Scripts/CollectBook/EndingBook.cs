using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class EndingBook : MonoBehaviour
{
    public GameObject[] ItemContents;
    public GameObject Item_Ending;
    public List<Ending> endings;
    public Sprite[] Item_Icons;
    public List<ItemData> endingPlayerDatas;

    private const int MaxPerContent = 3;
    private int pageIndex;

    private int PageSize => Mathf.Max(1, ItemContents.Length * MaxPerContent);

    private void Start()
    {
        endings = GameManager.Instance.endingObject.dataList ?? new List<Ending>();
        endingPlayerDatas = GameManager.Instance.EndingDatas ?? new List<ItemData>();
        ShowEndingItem();
    }

    public string ShowPlayerData(int index)
    {
        if (index < 0 || index >= endings.Count)
        {
            return "?";
        }
        return HasPlayerData(index) ? endings[index].name : "?";
    }

    public void ShowEndingItem()
    {
        pageIndex = 0;
        DisplayPage();
    }

    public void DisableChildren()
    {
        foreach (GameObject content in ItemContents)
        {
            foreach (Transform child in content.transform)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }
    }

    private void DisplayPage()
    {
        DisableChildren();
        int dataIndex = pageIndex * PageSize;
        for (int contentIndex = 0; contentIndex < ItemContents.Length; contentIndex++)
        {
            for (int slot = 0; slot < MaxPerContent && dataIndex < endings.Count; slot++, dataIndex++)
            {
                SetItemContent(contentIndex, dataIndex);
            }
        }
    }

    private bool HasPlayerData(int index)
    {
        return endingPlayerDatas.Any(data => data.id == endings[index].id && data.count > 0);
    }

    private void SetItemContent(int contentIndex, int dataIndex)
    {
        GameObject newItem = Instantiate(Item_Ending, ItemContents[contentIndex].transform);
        bool unlocked = HasPlayerData(dataIndex);
        bool hasIcon = Item_Icons != null && dataIndex < Item_Icons.Length && Item_Icons[dataIndex] != null;
        GameObject iconObject = newItem.transform.GetChild(0).gameObject;
        GameObject lockedTextObject = newItem.transform.GetChild(1).gameObject;

        iconObject.SetActive(unlocked && hasIcon);
        lockedTextObject.SetActive(!unlocked || !hasIcon);
        if (unlocked && hasIcon)
        {
            iconObject.GetComponent<Image>().sprite = Item_Icons[dataIndex];
        }
        else
        {
            lockedTextObject.GetComponent<Text>().text = unlocked ? endings[dataIndex].name : "?";
        }
    }

    public void ShowNextEndingItem()
    {
        if ((pageIndex + 1) * PageSize >= endings.Count)
        {
            return;
        }
        pageIndex++;
        DisplayPage();
    }

    public void ShowBeforeEndingItem()
    {
        if (pageIndex == 0)
        {
            return;
        }
        pageIndex--;
        DisplayPage();
    }
}
