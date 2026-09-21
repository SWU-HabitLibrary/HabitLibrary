using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class CombatItemBook : MonoBehaviour
{
    public GameObject[] ItemContents;
    public GameObject Item_CombatItem;
    public List<CombatItem> combatItems;
    public Sprite[] Item_Icons;
    public List<ItemData> combatPlayerDatas;

    private const int MaxPerContent = 3;
    private int pageIndex;

    private int PageSize => Mathf.Max(1, ItemContents.Length * MaxPerContent);

    private void Start()
    {
        combatItems = GameManager.Instance.combatItemObject.dataList ?? new List<CombatItem>();
        combatPlayerDatas = GameManager.Instance.CombatItemDatas ?? new List<ItemData>();
        ShowCombatItem();
    }

    public void ShowCombatItem()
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
            for (int slot = 0; slot < MaxPerContent && dataIndex < combatPlayerDatas.Count; slot++, dataIndex++)
            {
                SetItemContent(contentIndex, dataIndex);
            }
        }
    }

    private void SetItemContent(int contentIndex, int playerDataIndex)
    {
        ItemData playerData = combatPlayerDatas[playerDataIndex];
        int definitionIndex = combatItems.FindIndex(item => item.id == playerData.id);
        if (definitionIndex < 0)
        {
            return;
        }

        GameObject newItem = Instantiate(Item_CombatItem, ItemContents[contentIndex].transform);
        if (definitionIndex < Item_Icons.Length)
        {
            newItem.transform.GetChild(0).GetComponent<Image>().sprite = Item_Icons[definitionIndex];
        }
        newItem.transform.GetChild(1).GetComponent<Text>().text = combatItems[definitionIndex].name;
        newItem.transform.GetChild(2).GetComponent<Text>().text = "보유 수량 : " + playerData.count;
    }

    public void ShowNextCombatItem()
    {
        if ((pageIndex + 1) * PageSize >= combatPlayerDatas.Count)
        {
            return;
        }
        pageIndex++;
        DisplayPage();
    }

    public void ShowBeforeCombatItem()
    {
        if (pageIndex == 0)
        {
            return;
        }
        pageIndex--;
        DisplayPage();
    }
}
