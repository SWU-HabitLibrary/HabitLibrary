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
    private List<Ending> sourceEndings;

    private int PageSize => Mathf.Max(1, ItemContents.Length * MaxPerContent);

    private void Start()
    {
        sourceEndings = GameManager.Instance.endingObject.dataList ?? new List<Ending>();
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
        if (sourceEndings != null) endings = GetVisibleEndings(sourceEndings, endingPlayerDatas);
        pageIndex = 0;
        DisplayPage();
    }

    public static List<Ending> GetVisibleEndings(IEnumerable<Ending> definitions, IEnumerable<ItemData> unlockedRecords)
    {
        HashSet<int> unlockedIds = new HashSet<int>((unlockedRecords ?? Enumerable.Empty<ItemData>())
            .Where(record => record != null && record.count > 0).Select(record => record.id));
        return (definitions ?? Enumerable.Empty<Ending>()).Where(ending => ending != null &&
            (string.IsNullOrEmpty(ending.npcId) || ExplorationStoryCatalog.GetNpc(ending.npcId) != null ||
             unlockedIds.Contains(ending.id))).ToList();
    }

    private Sprite GetIcon(Ending ending)
    {
        // Filtering retired NPC slots must not shift the icons of the remaining endings.
        int index = sourceEndings == null ? endings.IndexOf(ending) : sourceEndings.FindIndex(item => item != null && item.id == ending.id);
        return Item_Icons != null && index >= 0 && index < Item_Icons.Length ? Item_Icons[index] : null;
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
        Sprite icon = GetIcon(endings[dataIndex]);
        bool hasIcon = icon != null;
        GameObject iconObject = newItem.transform.GetChild(0).gameObject;
        GameObject lockedTextObject = newItem.transform.GetChild(1).gameObject;

        iconObject.SetActive(unlocked && hasIcon);
        lockedTextObject.SetActive(!unlocked || !hasIcon);
        if (unlocked && hasIcon)
        {
            iconObject.GetComponent<Image>().sprite = icon;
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
