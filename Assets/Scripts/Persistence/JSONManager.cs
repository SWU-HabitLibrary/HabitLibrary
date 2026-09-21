using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class JSONManager
{
    private readonly string saveDirectory;
    private readonly bool migrateLegacyFiles;

    public JSONManager()
        : this(Path.Combine(Application.persistentDataPath, "Saves"), true)
    {
    }

    public JSONManager(string saveDirectory)
        : this(saveDirectory, false)
    {
    }

    private JSONManager(string saveDirectory, bool migrateLegacyFiles)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            throw new ArgumentException("A save directory is required.", nameof(saveDirectory));
        }

        this.saveDirectory = saveDirectory;
        this.migrateLegacyFiles = migrateLegacyFiles;
    }

    public bool CheckDataExists(string fileName)
    {
        string normalizedName = NormalizeFileName(fileName);
        string filePath = GetFilePath(normalizedName);
        TryMigrateLegacyFile(normalizedName, filePath);
        return File.Exists(filePath);
    }

    public T LoadData<T>(string fileName) where T : new()
    {
        string normalizedName = NormalizeFileName(fileName);
        string filePath = GetFilePath(normalizedName);
        TryMigrateLegacyFile(normalizedName, filePath);

        if (!File.Exists(filePath))
        {
            T newData = new T();
            SaveData(normalizedName, newData);
            return newData;
        }

        try
        {
            T data = JsonUtility.FromJson<T>(File.ReadAllText(filePath));
            return data == null ? new T() : data;
        }
        catch (Exception exception)
        {
            BackupCorruptedFile(filePath, exception);
            T newData = new T();
            SaveData(normalizedName, newData);
            return newData;
        }
    }

    public List<T> LoadDataList<T>(string fileName) where T : new()
    {
        string normalizedName = NormalizeFileName(fileName);
        string filePath = GetFilePath(normalizedName);
        TryMigrateLegacyFile(normalizedName, filePath);

        if (!File.Exists(filePath))
        {
            List<T> newDataList = new List<T>();
            SaveDataList(normalizedName, newDataList);
            return newDataList;
        }

        try
        {
            Wrapper<T> wrapper = JsonUtility.FromJson<Wrapper<T>>(File.ReadAllText(filePath));
            return wrapper != null && wrapper.datalist != null
                ? wrapper.datalist
                : new List<T>();
        }
        catch (Exception exception)
        {
            BackupCorruptedFile(filePath, exception);
            List<T> newDataList = new List<T>();
            SaveDataList(normalizedName, newDataList);
            return newDataList;
        }
    }

    public bool SaveData<T>(string fileName, T data)
    {
        string json = JsonUtility.ToJson(data, true);
        return WriteAtomically(GetFilePath(NormalizeFileName(fileName)), json);
    }

    public bool SaveDataList<T>(string fileName, List<T> dataList)
    {
        Wrapper<T> wrapper = new Wrapper<T>
        {
            datalist = dataList ?? new List<T>()
        };
        string json = JsonUtility.ToJson(wrapper, true);
        return WriteAtomically(GetFilePath(NormalizeFileName(fileName)), json);
    }

    private bool WriteAtomically(string filePath, string json)
    {
        string temporaryPath = filePath + ".tmp";
        string backupPath = filePath + ".backup";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            File.WriteAllText(temporaryPath, json);

            if (File.Exists(filePath))
            {
                try
                {
                    File.Replace(temporaryPath, filePath, backupPath);
                }
                catch (PlatformNotSupportedException)
                {
                    ReplaceWithFallback(temporaryPath, filePath, backupPath);
                }
                catch (IOException)
                {
                    ReplaceWithFallback(temporaryPath, filePath, backupPath);
                }
            }
            else
            {
                File.Move(temporaryPath, filePath);
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("Failed to save data to " + filePath + ": " + exception.Message);
            return false;
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static void ReplaceWithFallback(string temporaryPath, string filePath, string backupPath)
    {
        File.Copy(filePath, backupPath, true);
        File.Delete(filePath);
        File.Move(temporaryPath, filePath);
    }

    private string GetFilePath(string normalizedName)
    {
        return Path.Combine(saveDirectory, normalizedName + ".json");
    }

    private static string NormalizeFileName(string fileName)
    {
        string normalizedName = Path.GetFileName(fileName ?? string.Empty);
        while (normalizedName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            normalizedName = Path.GetFileNameWithoutExtension(normalizedName);
        }

        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            throw new ArgumentException("A save file name is required.", nameof(fileName));
        }

        return normalizedName;
    }

    private void TryMigrateLegacyFile(string normalizedName, string destinationPath)
    {
        if (!migrateLegacyFiles)
        {
            return;
        }

        if (File.Exists(destinationPath))
        {
            return;
        }

        string legacyDirectory = Path.Combine(Application.dataPath, "Saves");
        string[] legacyCandidates =
        {
            Path.Combine(legacyDirectory, normalizedName + ".json"),
            Path.Combine(legacyDirectory, normalizedName + ".json.json")
        };

        foreach (string legacyPath in legacyCandidates)
        {
            if (!File.Exists(legacyPath) || PathsAreEqual(legacyPath, destinationPath))
            {
                continue;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
                File.Copy(legacyPath, destinationPath, false);
                Debug.Log("Migrated legacy save file: " + Path.GetFileName(legacyPath));
                return;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not migrate legacy save file: " + exception.Message);
            }
        }
    }

    private static bool PathsAreEqual(string first, string second)
    {
        return string.Equals(
            Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
    }

    private static void BackupCorruptedFile(string filePath, Exception exception)
    {
        try
        {
            string corruptPath = filePath + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            File.Copy(filePath, corruptPath, true);
        }
        catch (Exception backupException)
        {
            Debug.LogWarning("Could not back up corrupted save data: " + backupException.Message);
        }

        Debug.LogError("Save data was corrupted and has been reset: " + exception.Message);
    }

    [Serializable]
    private class Wrapper<T>
    {
        public List<T> datalist;
    }
}
