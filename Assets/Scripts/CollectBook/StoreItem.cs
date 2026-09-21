using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class StoreItem : MonoBehaviour
{
    public GameObject ItemContent;
    public GameObject Item_Store;
    public List<CombatItem> combatItems;
    public List<ItemData> combatPlayerDatas;
    public Sprite[] Item_Icons;
    public GameObject notice;
    public GameObject StorePanel;

    private const int MaxPerPage = 9;
    private readonly List<GameObject> itemObjects = new List<GameObject>();

    private void Start()
    {
        combatItems = GameManager.Instance.combatItemObject.dataList ?? new List<CombatItem>();
        combatPlayerDatas = GameManager.Instance.CombatItemDatas ?? new List<ItemData>();
        CreateItemObjects();
    }

    public void OpenStorePanel()
    {
        if (StorePanel != null)
        {
            StorePanel.SetActive(true);
        }
        ShowStoreItem();
    }

    private void CreateItemObjects()
    {
        if (ItemContent == null || Item_Store == null || itemObjects.Count > 0)
        {
            return;
        }

        for (int i = 0; i < MaxPerPage; i++)
        {
            itemObjects.Add(Instantiate(Item_Store, ItemContent.transform));
        }
    }

    public void ShowStoreItem()
    {
        CreateItemObjects();
        List<int> indices = Enumerable.Range(0, combatItems.Count)
            .Where(index => combatItems[index] != null && combatItems[index].storeAvailable)
            .ToList();
        Shuffle(indices);
        int visibleCount = Mathf.Min(MaxPerPage, indices.Count);

        for (int i = 0; i < itemObjects.Count; i++)
        {
            bool visible = i < visibleCount;
            itemObjects[i].SetActive(visible);
            if (visible)
            {
                UpdateItemObject(itemObjects[i], indices[i]);
            }
        }
    }

    private static void Shuffle(List<int> values)
    {
        for (int i = values.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            int temporary = values[i];
            values[i] = values[swapIndex];
            values[swapIndex] = temporary;
        }
    }

    private void UpdateItemObject(GameObject itemObject, int itemIndex)
    {
        CombatItem combatItem = combatItems[itemIndex];
        if (Item_Icons != null && itemIndex < Item_Icons.Length)
        {
            itemObject.transform.GetChild(0).GetComponent<Image>().sprite = Item_Icons[itemIndex];
        }
        itemObject.transform.GetChild(1).GetComponent<Text>().text = combatItem.name;
        itemObject.transform.GetChild(2).GetComponent<Text>().text = combatItem.explanation;
        itemObject.transform.GetChild(3).GetComponent<Text>().text = combatItem.price + " G";

        Button button = itemObject.GetComponent<Button>();
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => BuyStoreItem(itemIndex));
    }

    public void BuyStoreItem(int itemIndex)
    {
        if (itemIndex < 0 || itemIndex >= combatItems.Count || GameManager.Instance.curCharacter == null)
        {
            return;
        }

        CombatItem item = combatItems[itemIndex];
        Character character = GameManager.Instance.curCharacter;
        if (character.gold < item.price)
        {
            ShowNotice("골드가 부족합니다.");
            return;
        }

        ItemData playerItem = combatPlayerDatas.Find(data => data.id == item.id);
        bool addedNewItem = playerItem == null;
        if (addedNewItem)
        {
            playerItem = new ItemData(item.id, 0);
            combatPlayerDatas.Add(playerItem);
        }

        int previousGold = character.gold;
        character.gold -= item.price;
        playerItem.count++;
        GameManager.Instance.CombatItemDatas = combatPlayerDatas;

        bool itemsSaved = GameManager.Instance.SaveCombatItems();
        bool characterSaved = itemsSaved && GameManager.Instance.SaveCurrentCharacter();
        if (!characterSaved)
        {
            character.gold = previousGold;
            playerItem.count--;
            if (addedNewItem)
            {
                combatPlayerDatas.Remove(playerItem);
            }
            GameManager.Instance.SaveCombatItems();
            ShowNotice("구매 내용을 저장하지 못했습니다.");
            return;
        }

        ShowNotice(item.name + " 구매 완료");
    }

    private void ShowNotice(string message)
    {
        if (notice == null)
        {
            return;
        }

        Text noticeText = notice.GetComponentInChildren<Text>(true);
        if (noticeText != null)
        {
            noticeText.text = message;
        }
        notice.SetActive(true);
    }
}
