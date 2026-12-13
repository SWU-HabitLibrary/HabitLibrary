using System;
using System.IO;

// Single files and transaction entries must use the same canonical names.
internal sealed class JsonSavePaths
{
    private readonly string saveDirectory;

    public JsonSavePaths(string saveDirectory)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory))
            throw new ArgumentException("A save directory is required.", nameof(saveDirectory));
        this.saveDirectory = saveDirectory;
    }

    public string GetFilePath(string normalizedName)
    {
        return Path.Combine(saveDirectory, normalizedName + ".json");
    }

    public static string NormalizeFileName(string fileName)
    {
        // Use the same basename rules on Windows and iOS; ':' must never open an NTFS stream.
        string candidate = (fileName ?? string.Empty).Replace('\\', '/');
        if (candidate.IndexOf(':') >= 0)
            throw new ArgumentException("A save name cannot contain a volume or stream separator.", nameof(fileName));
        string normalizedName = Path.GetFileName(candidate);
        while (normalizedName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            normalizedName = Path.GetFileNameWithoutExtension(normalizedName);

        if (string.IsNullOrWhiteSpace(normalizedName) || normalizedName == "." || normalizedName == ".." ||
            normalizedName.EndsWith(".", StringComparison.Ordinal) ||
            normalizedName.EndsWith(" ", StringComparison.Ordinal) ||
            normalizedName.IndexOfAny(new[] { '<', '>', ':', '"', '|', '?', '*' }) >= 0 ||
            Array.Exists(normalizedName.ToCharArray(), char.IsControl))
            throw new ArgumentException("A save file name is required.", nameof(fileName));
        string deviceName = normalizedName.Split('.')[0].ToUpperInvariant();
        if (deviceName == "CON" || deviceName == "PRN" || deviceName == "AUX" || deviceName == "NUL" ||
            deviceName.Length == 4 && (deviceName.StartsWith("COM", StringComparison.Ordinal) ||
                deviceName.StartsWith("LPT", StringComparison.Ordinal)) && deviceName[3] >= '1' && deviceName[3] <= '9')
            throw new ArgumentException("Reserved save file name.", nameof(fileName));
        return normalizedName;
    }
}
