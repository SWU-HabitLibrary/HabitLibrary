using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public class JSONManager
{
    private readonly string saveDirectory;
    private readonly bool migrateLegacyFiles;
    private readonly IJsonFileWriter fileWriter;
    private const string TransactionName = "__pending_transaction";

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
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            throw new ArgumentException("A save directory is required.", nameof(saveDirectory));
        }

        this.saveDirectory = saveDirectory;
        this.migrateLegacyFiles = migrateLegacyFiles;
        this.fileWriter = fileWriter ?? new AtomicJsonFileWriter();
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
        return LoadWithRecovery(fileName, json =>
        {
            T data = JsonUtility.FromJson<T>(json);
            if (data == null) throw new InvalidDataException("Empty JSON object.");
            return data;
        }, () => new T(), data => JsonUtility.ToJson(data, true));
    }

    public List<T> LoadDataList<T>(string fileName) where T : new()
    {
        return LoadWithRecovery(fileName, json =>
        {
            // JsonUtility initializes a missing list to an empty list on some Unity versions.
            // Our list format has exactly one root property, so check its shape before parsing.
            if (!Regex.IsMatch(json, @"^\s*\{\s*""datalist""\s*:\s*\["))
                throw new InvalidDataException("Missing datalist in save file.");
            Wrapper<T> wrapper = JsonUtility.FromJson<Wrapper<T>>(json);
            if (wrapper == null || wrapper.datalist == null)
                throw new InvalidDataException("Missing datalist in save file.");
            return wrapper.datalist;
        }, () => new List<T>(), data => JsonSaveEntry.List(fileName, data).json);
    }

    public bool SaveData<T>(string fileName, T data)
    {
        string json = JsonUtility.ToJson(data, true);
        return PrepareForWrite() && fileWriter.Write(GetFilePath(NormalizeFileName(fileName)), json);
    }

    public bool SaveDataList<T>(string fileName, List<T> dataList)
    {
        Wrapper<T> wrapper = new Wrapper<T>
        {
            datalist = dataList ?? new List<T>()
        };
        string json = JsonUtility.ToJson(wrapper, true);
        return PrepareForWrite() && fileWriter.Write(GetFilePath(NormalizeFileName(fileName)), json);
    }

    // True means the complete transaction is durable, even if materializing a file
    // must be retried. Reads use the journal snapshot until all files are written.
    public bool SaveBatch(params JsonSaveEntry[] entries)
    {
        if (entries == null || entries.Length == 0) return false;
        if (!PrepareForWrite()) return false;
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonSaveEntry entry in entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.json)) return false;
            entry.fileName = NormalizeFileName(entry.fileName);
            if (entry.fileName.StartsWith("__", StringComparison.Ordinal) || !names.Add(entry.fileName))
                throw new ArgumentException("Duplicate or reserved transaction file name.");
            entry.checksum = ComputeChecksum(entry.json);
        }

        Transaction transaction = new Transaction { entries = new List<JsonSaveEntry>(entries) };
        if (!fileWriter.Write(GetFilePath(TransactionName), JsonUtility.ToJson(transaction, true)))
            return false;

        RecoverPendingTransaction();
        return true;
    }

    private bool PrepareForWrite()
    {
        try { return RecoverPendingTransaction(); }
        catch (Exception exception)
        {
            // Callers must receive a failed save so they can roll back their in-memory mutation.
            Debug.LogError("Pending transaction could not be recovered; writes are blocked: " + exception.Message);
            return false;
        }
    }

    private static string ComputeChecksum(string json)
    {
        using (SHA256 hash = SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(json)));
    }

    public bool RecoverPendingTransaction()
    {
        string path = GetFilePath(TransactionName);
        if (!File.Exists(path)) return true;
        Transaction transaction = ReadTransaction();
        foreach (JsonSaveEntry entry in transaction.entries)
        {
            if (!fileWriter.Write(GetFilePath(entry.fileName), entry.json)) return false;
        }
        try { File.Delete(path); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        return true;
    }

    private Transaction ReadTransaction()
    {
        Transaction transaction = JsonUtility.FromJson<Transaction>(File.ReadAllText(GetFilePath(TransactionName)));
        if (transaction == null || transaction.entries == null || transaction.entries.Count == 0)
            throw new InvalidDataException("Transaction journal is invalid; saved data was not reset.");
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonSaveEntry entry in transaction.entries)
        {
            if (entry == null || entry.fileName != NormalizeFileName(entry.fileName) ||
                entry.fileName.StartsWith("__", StringComparison.Ordinal) ||
                string.IsNullOrEmpty(entry.json) || entry.checksum != ComputeChecksum(entry.json) ||
                !names.Add(entry.fileName))
                throw new InvalidDataException("Invalid transaction entry; saved data was not reset.");
        }
        return transaction;
    }

    private T LoadWithRecovery<T>(string fileName, Func<string, T> parse, Func<T> create, Func<T, string> serialize)
    {
        string normalizedName = NormalizeFileName(fileName);
        string filePath = GetFilePath(normalizedName);
        if (!RecoverPendingTransaction())
        {
            JsonSaveEntry pending = ReadTransaction().entries.Find(entry => entry.fileName == normalizedName);
            if (pending != null) return parse(pending.json);
        }
        TryMigrateLegacyFile(normalizedName, filePath);

        Exception corruption = null;
        if (File.Exists(filePath))
        {
            // Read errors such as permission denial are not corruption and must not erase data.
            string json = File.ReadAllText(filePath);
            try { return parse(json); }
            catch (ArgumentException exception) { corruption = exception; }
            catch (InvalidDataException exception) { corruption = exception; }
            BackupCorruptedFile(filePath, corruption);
        }

        string backupPath = filePath + ".backup";
        if (File.Exists(backupPath))
        {
            string backup = File.ReadAllText(backupPath);
            T restored;
            try { restored = parse(backup); }
            catch (ArgumentException) { restored = default(T); }
            catch (InvalidDataException) { restored = default(T); }
            if (restored != null)
            {
                fileWriter.Write(filePath, backup);
                Debug.LogWarning("Recovered save data from backup: " + normalizedName);
                return restored;
            }
        }

        if (corruption != null)
            Debug.LogError("Save data was corrupted and has been reset: " + corruption.Message);
        T empty = create();
        // Do not overwrite files belonging to a transaction that could not be materialized.
        if (!File.Exists(GetFilePath(TransactionName))) fileWriter.Write(filePath, serialize(empty));
        return empty;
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
        // Move first so recovery cannot overwrite the last known good .backup file.
        string corruptPath = filePath + ".corrupt-" + Guid.NewGuid().ToString("N");
        File.Move(filePath, corruptPath);
    }

    [Serializable]
    private sealed class Transaction
    {
        public List<JsonSaveEntry> entries;
    }

    [Serializable]
    private class Wrapper<T>
    {
        public List<T> datalist;
    }
}
