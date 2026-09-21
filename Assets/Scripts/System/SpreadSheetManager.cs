using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

public class SpreadSheetManager : MonoBehaviour
{
    private const string DefaultAddress = "https://docs.google.com/spreadsheets/d/";

    public void GetSpreadSheetDataToObject<T>(
        string address,
        string range,
        long sheetID,
        Action<List<T>> callback)
    {
        StartCoroutine(GetSpreadSheetDataToText<T>(address, range, sheetID, request =>
        {
            if (request == null)
            {
                callback?.Invoke(null);
                return;
            }

            callback?.Invoke(GetSpreadSheetDatas<T>(request.downloadHandler.text));
        }));
    }

    public List<T> GetSpreadSheetDatas<T>(string data)
    {
        List<T> result = new List<T>();
        if (string.IsNullOrWhiteSpace(data))
        {
            return result;
        }

        string[] rows = data.Split('\n');
        foreach (string row in rows)
        {
            string trimmedRow = row.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(trimmedRow))
            {
                continue;
            }

            string[] values = trimmedRow.Split('\t');
            if (TryGetSpreadSheetData(values, out T parsed))
            {
                result.Add(parsed);
            }
        }
        return result;
    }

    private bool TryGetSpreadSheetData<T>(string[] values, out T parsed)
    {
        object data = Activator.CreateInstance(typeof(T));
        FieldInfo[] fields = typeof(T).GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        if (values.Length > fields.Length)
        {
            Debug.LogError("Spreadsheet row has more columns than " + typeof(T).Name + ".");
            parsed = default(T);
            return false;
        }

        try
        {
            for (int i = 0; i < values.Length; i++)
            {
                string value = values[i].Trim();
                if (string.IsNullOrEmpty(value))
                {
                    continue;
                }

                Type type = fields[i].FieldType;
                if (type == typeof(int))
                    fields[i].SetValue(data, int.Parse(value, CultureInfo.InvariantCulture));
                else if (type == typeof(long))
                    fields[i].SetValue(data, long.Parse(value, CultureInfo.InvariantCulture));
                else if (type == typeof(float))
                    fields[i].SetValue(data, float.Parse(value, CultureInfo.InvariantCulture));
                else if (type == typeof(bool))
                    fields[i].SetValue(data, bool.Parse(value));
                else if (type == typeof(string))
                    fields[i].SetValue(data, value);
                else if (type.IsEnum)
                    fields[i].SetValue(data, Enum.Parse(type, value, true));
                else
                    throw new InvalidOperationException("Unsupported spreadsheet field type: " + type.Name);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("Spreadsheet row could not be parsed: " + exception.Message);
            parsed = default(T);
            return false;
        }

        parsed = (T)data;
        return true;
    }

    public IEnumerator GetSpreadSheetDataToText<T>(
        string address,
        string range,
        long sheetID,
        Action<UnityWebRequest> callback)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(GetTSVAddress(address, range, sheetID)))
        {
            request.timeout = 20;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Spreadsheet download failed: " + request.error);
                callback?.Invoke(null);
                yield break;
            }

            callback?.Invoke(request);
        }
    }

    public static string GetTSVAddress(string address, string range, long sheetID)
    {
        return DefaultAddress + address + "/export?format=tsv&range=" +
               UnityWebRequest.EscapeURL(range) + "&gid=" + sheetID;
    }
}
