using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Owns the durable transaction snapshot and validates it before touching player files.
internal sealed class JsonTransactionJournal
{
    private const string TransactionName = "__pending_transaction";
    private readonly JsonSavePaths paths;
    private readonly IJsonFileWriter fileWriter;
    private readonly string journalPath;

    public JsonTransactionJournal(JsonSavePaths paths, IJsonFileWriter fileWriter)
    {
        this.paths = paths;
        this.fileWriter = fileWriter;
        journalPath = paths.GetFilePath(TransactionName);
    }

    public bool HasPendingTransaction => File.Exists(journalPath);

    public bool Save(JsonSaveEntry[] entries)
    {
        if (entries == null || entries.Length == 0 || !PrepareForWrite()) return false;
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonSaveEntry entry in entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.json)) return false;
            entry.fileName = JsonSavePaths.NormalizeFileName(entry.fileName);
            if (IsReservedName(entry.fileName) || !names.Add(entry.fileName))
                throw new ArgumentException("Duplicate or reserved transaction file name.");
            entry.checksum = ComputeChecksum(entry.json);
        }

        Transaction transaction = new Transaction { entries = new List<JsonSaveEntry>(entries) };
        if (!fileWriter.Write(journalPath, JsonUtility.ToJson(transaction, true))) return false;

        Recover();
        // Successful journal persistence commits the complete snapshot even if a file needs retry.
        return true;
    }

    public bool PrepareForWrite()
    {
        try { return Recover(); }
        catch (Exception exception)
        {
            // Callers receive a failed save so they can roll back in-memory mutations.
            Debug.LogError("Pending transaction could not be recovered; writes are blocked: " + exception.Message);
            return false;
        }
    }

    public bool Recover()
    {
        if (!HasPendingTransaction) return true;
        Transaction transaction = ReadValidatedTransaction();
        foreach (JsonSaveEntry entry in transaction.entries)
        {
            if (!fileWriter.Write(paths.GetFilePath(entry.fileName), entry.json)) return false;
        }
        try { File.Delete(journalPath); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        return true;
    }

    public bool TryReadPending(string normalizedName, out string json)
    {
        json = null;
        if (Recover()) return false;
        JsonSaveEntry pending = ReadValidatedTransaction().entries.Find(entry =>
            string.Equals(entry.fileName, normalizedName, StringComparison.OrdinalIgnoreCase));
        if (pending == null) return false;
        json = pending.json;
        return true;
    }

    private Transaction ReadValidatedTransaction()
    {
        Transaction transaction = JsonUtility.FromJson<Transaction>(File.ReadAllText(journalPath));
        if (transaction == null || transaction.entries == null || transaction.entries.Count == 0)
            throw new InvalidDataException("Transaction journal is invalid; saved data was not reset.");

        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonSaveEntry entry in transaction.entries)
        {
            if (entry == null || entry.fileName != JsonSavePaths.NormalizeFileName(entry.fileName) ||
                IsReservedName(entry.fileName) || string.IsNullOrEmpty(entry.json) ||
                entry.checksum != ComputeChecksum(entry.json) || !names.Add(entry.fileName))
                throw new InvalidDataException("Invalid transaction entry; saved data was not reset.");
        }
        return transaction;
    }

    private static bool IsReservedName(string normalizedName)
    {
        return normalizedName.StartsWith("__", StringComparison.Ordinal);
    }

    private static string ComputeChecksum(string json)
    {
        using (SHA256 hash = SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(json)));
    }

    [Serializable]
    private sealed class Transaction
    {
        public List<JsonSaveEntry> entries;
    }
}
