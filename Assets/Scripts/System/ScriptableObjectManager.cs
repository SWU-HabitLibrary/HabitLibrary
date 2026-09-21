using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class ScriptableObjectManager : MonoBehaviour
{
    private const string ObjectAddressStart = "Assets/ScriptableObjects/";
    private const string ObjectAddressEnd = ".asset";

    public void InitializeScriptableObject<T>(UnityEngine.Object asset, string objectName)
    {
#if UNITY_EDITOR
        string objectAddress = ObjectAddressStart + objectName + ObjectAddressEnd;
        AssetDatabase.DeleteAsset(objectAddress);
        AssetDatabase.CreateAsset(asset, objectAddress);
        AssetDatabase.SaveAssets();
#else
        Debug.LogWarning("ScriptableObject assets can only be created in the Unity Editor.");
#endif
    }

    public void SaveScriptableObjectAtPath(string objectName)
    {
#if UNITY_EDITOR
        string objectAddress = ObjectAddressStart + objectName + ObjectAddressEnd;
        UnityEngine.Object scriptableObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(objectAddress);
        if (scriptableObject != null)
        {
            EditorUtility.SetDirty(scriptableObject);
        }
#else
        Debug.LogWarning("ScriptableObject assets can only be saved in the Unity Editor.");
#endif
    }

    public void GetScriptableObjectToObjectList<T>(
        string address,
        string range,
        long sheetID,
        Action<List<T>> onDataLoaded)
    {
        SpreadSheetManager spreadsheetManager = GetComponent<SpreadSheetManager>();
        if (spreadsheetManager == null)
        {
            Debug.LogError("SpreadSheetManager is missing.");
            onDataLoaded?.Invoke(new List<T>());
            return;
        }

        spreadsheetManager.GetSpreadSheetDataToObject<T>(address, range, sheetID, onDataLoaded);
    }
}
