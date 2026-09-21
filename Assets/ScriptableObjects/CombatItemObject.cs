using UnityEngine;
using System.Collections.Generic;
using System;
using System.Linq;

[CreateAssetMenu(fileName = "DataTable", menuName = "Scriptable Object Asset/CombatItem")]
public class CombatItemObject : ScriptableObject
{

    private static string spreadSheetAddress = "16PoscIM42RF6yYUzTUV820FSRDbwENgn5JS9fQDwrZQ";
    private static long spreadSheetWorksheet = 0;
    private static string spreadSheetRange = "A2:D";
    private static string objectName = "CombatItem";

    public List<CombatItem> dataList = new List<CombatItem>();

    public void UpdateCombatItemData(Action onUpdateComplete)
    {
        // CombatItem 스크립터블 오브젝트 데이터를 업데이트하는 함수

        GameManager.Instance.GetComponent<ScriptableObjectManager>().GetScriptableObjectToObjectList<CombatItem>(spreadSheetAddress, spreadSheetRange, spreadSheetWorksheet, (_loadedDataList) =>
        {
            if (_loadedDataList != null && _loadedDataList.Count > 0)
            {
                List<CombatItem> explorationOnlyItems = (dataList ?? new List<CombatItem>())
                    .Where(item => item != null && !item.storeAvailable)
                    .ToList();
                dataList = _loadedDataList;
                foreach (CombatItem explorationItem in explorationOnlyItems)
                {
                    int existingIndex = dataList.FindIndex(item => item.id == explorationItem.id);
                    if (existingIndex >= 0)
                    {
                        dataList[existingIndex] = explorationItem;
                    }
                    else
                    {
                        dataList.Add(explorationItem);
                    }
                }
                GameManager.Instance.GetComponent<ScriptableObjectManager>().SaveScriptableObjectAtPath(objectName);
            }
            else
            {
                Debug.LogError("Combat item data was not updated because the downloaded data was empty or invalid.");
            }
            onUpdateComplete?.Invoke(); //onUpdateComplete 콜백 호출
        });
    }

    public void InitializeCombatItemData()
    {
        // CombatItem 스크립터블 오브젝트를 삭제하고 재생성하는 함수

        GameManager.Instance.GetComponent<ScriptableObjectManager>().InitializeScriptableObject<CombatItemObject>(CreateInstance<CombatItemObject>(), objectName);
    }
}
