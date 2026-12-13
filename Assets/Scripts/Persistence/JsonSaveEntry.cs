using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class JsonSaveEntry
{
    public string fileName;
    public string json;
    public string checksum;

    public static JsonSaveEntry Data<T>(string fileName, T data)
    {
        return new JsonSaveEntry { fileName = fileName, json = JsonUtility.ToJson(data, true) };
    }

    public static JsonSaveEntry List<T>(string fileName, List<T> data)
    {
        return Data(fileName, new JsonList<T> { datalist = data ?? new List<T>() });
    }
}

// Shared by list reads, single-file saves, and transaction snapshots.
[Serializable]
internal sealed class JsonList<T>
{
    public List<T> datalist;
}
