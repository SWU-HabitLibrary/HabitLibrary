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
        GameManager manager = GameManager.Instance;
        combatItems = manager == null || manager.combatItemObject == null
            ? new List<CombatItem>() : manager.combatItemObject.dataList ?? new List<CombatItem>();
        combatPlayerDatas = manager == null
            ? new List<ItemData>() : manager.CombatItemDatas ?? new List<ItemData>();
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
        if (combatItems == null) return;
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
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.curCharacter == null || combatItems == null ||
            combatPlayerDatas == null || itemIndex < 0 || itemIndex >= combatItems.Count)
        {
            return;
        }

        CombatItem item = combatItems[itemIndex];
        if (item == null || !item.storeAvailable || item.price < 0)
        {
            ShowNotice("구매할 수 없는 아이템입니다.");
            return;
        }

        Character character = manager.curCharacter;
        if (character.gold < item.price)
        {
            ShowNotice("골드가 부족합니다.");
            return;
        }

        ItemData playerItem = combatPlayerDatas.Find(data => data != null && data.id == item.id);
        if (playerItem != null && (playerItem.count < 0 || playerItem.count == int.MaxValue))
        {
            ShowNotice("더 이상 이 아이템을 보관할 수 없습니다.");
            return;
        }
        bool addedNewItem = playerItem == null;
        if (addedNewItem)
        {
            playerItem = new ItemData(item.id, 0);
            combatPlayerDatas.Add(playerItem);
        }

        int previousGold = character.gold;
        character.gold -= item.price;
        playerItem.count++;
        manager.CombatItemDatas = combatPlayerDatas;

        bool characterSaved = manager.SavePlayerState(includeInventory: true);
        if (!characterSaved)
        {
            character.gold = previousGold;
            playerItem.count--;
            if (addedNewItem)
            {
                combatPlayerDatas.Remove(playerItem);
            }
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
