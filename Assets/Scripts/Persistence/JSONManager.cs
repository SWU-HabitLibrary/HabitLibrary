using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

public class JSONManager
{
    private readonly JsonSavePaths paths;
    private readonly bool migrateLegacyFiles;
    private readonly IJsonFileWriter fileWriter;
    private readonly JsonTransactionJournal transactionJournal;

    public JSONManager()
        : this(Path.Combine(Application.persistentDataPath, "Saves"), true)
    {
    }

    public JSONManager(string saveDirectory)
        : this(saveDirectory, false)
    {
    }

    public JSONManager(string saveDirectory, IJsonFileWriter fileWriter)
        : this(saveDirectory, false, fileWriter)
    {
    }

    private JSONManager(string saveDirectory, bool migrateLegacyFiles, IJsonFileWriter fileWriter = null)
    {
        paths = new JsonSavePaths(saveDirectory);
        this.migrateLegacyFiles = migrateLegacyFiles;
        this.fileWriter = fileWriter ?? new AtomicJsonFileWriter();
        transactionJournal = new JsonTransactionJournal(paths, this.fileWriter);
    }

    public bool CheckDataExists(string fileName)
    {
        string normalizedName = NormalizePlayerFileName(fileName);
        if (transactionJournal.TryReadPending(normalizedName, out _)) return true;
        string filePath = paths.GetFilePath(normalizedName);
        TryMigrateLegacyFile(normalizedName, filePath);
        return File.Exists(filePath);
    }

    public T LoadData<T>(string fileName) where T : new()
    {
        return LoadWithRecovery(fileName, json =>
        {
            T data = JsonUtility.FromJson<T>(json);
            if (data == null) throw new InvalidDataException("Empty JSON object.");
            return data;
        }, () => new T(), data => JsonUtility.ToJson(data, true));
    }

    public List<T> LoadDataList<T>(string fileName) where T : new()
    {
        return LoadWithRecovery(fileName, ParseList<T>, () => new List<T>(),
            data => JsonSaveEntry.List(fileName, data).json);
    }

    public bool SaveData<T>(string fileName, T data)
    {
        return SaveJson(fileName, JsonUtility.ToJson(data, true));
    }

    public bool SaveDataList<T>(string fileName, List<T> dataList)
    {
        return SaveJson(fileName, JsonSaveEntry.List(fileName, dataList).json);
    }

    // True means the complete transaction is durable, even if materializing a file
    // must be retried. Reads use the journal snapshot until all files are written.
    public bool SaveBatch(params JsonSaveEntry[] entries)
    {
        return transactionJournal.Save(entries);
    }

    public bool RecoverPendingTransaction()
    {
        return transactionJournal.Recover();
    }

    private bool SaveJson(string fileName, string json)
    {
        string normalizedName = NormalizePlayerFileName(fileName);
        return transactionJournal.PrepareForWrite() &&
            fileWriter.Write(paths.GetFilePath(normalizedName), json);
    }

    private static string NormalizePlayerFileName(string fileName)
    {
        string name = JsonSavePaths.NormalizeFileName(fileName);
        if (name.StartsWith("__", StringComparison.Ordinal))
            throw new ArgumentException("Reserved internal save file name.", nameof(fileName));
        return name;
    }

    private static List<T> ParseList<T>(string json)
    {
        // JsonUtility can initialize a missing list as empty, hiding a damaged save.
        if (!Regex.IsMatch(json, @"^\s*\{\s*""datalist""\s*:\s*\["))
            throw new InvalidDataException("Missing datalist in save file.");
        JsonList<T> wrapper = JsonUtility.FromJson<JsonList<T>>(json);
        if (wrapper == null || wrapper.datalist == null)
            throw new InvalidDataException("Missing datalist in save file.");
        return wrapper.datalist;
    }

    private T LoadWithRecovery<T>(string fileName, Func<string, T> parse, Func<T> create, Func<T, string> serialize)
    {
        string normalizedName = NormalizePlayerFileName(fileName);
        string filePath = paths.GetFilePath(normalizedName);
        if (transactionJournal.TryReadPending(normalizedName, out string pendingJson))
            return parse(pendingJson);
        TryMigrateLegacyFile(normalizedName, filePath);

        Exception corruption = null;
        if (File.Exists(filePath))
        {
            // Read errors such as permission denial are not corruption and must not erase data.
            string json = File.ReadAllText(filePath);
            try { return parse(json); }
            catch (ArgumentException exception) { corruption = exception; }
            catch (InvalidDataException exception) { corruption = exception; }
            BackupCorruptedFile(filePath);
        }

        if (TryRestoreBackup(normalizedName, filePath, parse, out T restored))
            return restored;

        if (corruption != null)
            Debug.LogError("Save data was corrupted and has been reset: " + corruption.Message);
        T empty = create();
        // Do not overwrite files belonging to a transaction that could not be materialized.
        if (!transactionJournal.HasPendingTransaction) fileWriter.Write(filePath, serialize(empty));
        return empty;
    }

    private bool TryRestoreBackup<T>(string normalizedName, string filePath, Func<string, T> parse, out T restored)
    {
        restored = default(T);
        string backupPath = filePath + ".backup";
        if (!File.Exists(backupPath)) return false;

        string backup = File.ReadAllText(backupPath);
        try { restored = parse(backup); }
        catch (ArgumentException) { return false; }
        catch (InvalidDataException) { return false; }
        if (restored == null) return false;

        fileWriter.Write(filePath, backup);
        Debug.LogWarning("Recovered save data from backup: " + normalizedName);
        return true;
    }

    private void TryMigrateLegacyFile(string normalizedName, string destinationPath)
    {
        if (!migrateLegacyFiles || File.Exists(destinationPath)) return;

        string legacyDirectory = Path.Combine(Application.dataPath, "Saves");
        string[] legacyCandidates =
        {
            Path.Combine(legacyDirectory, normalizedName + ".json"),
            Path.Combine(legacyDirectory, normalizedName + ".json.json")
        };

        foreach (string legacyPath in legacyCandidates)
        {
            if (!File.Exists(legacyPath) || PathsAreEqual(legacyPath, destinationPath)) continue;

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

    private static void BackupCorruptedFile(string filePath)
    {
        // Move first so recovery cannot overwrite the last known good .backup file.
        File.Move(filePath, filePath + ".corrupt-" + Guid.NewGuid().ToString("N"));
    }
}
