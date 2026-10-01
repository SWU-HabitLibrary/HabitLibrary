using System;
using System.IO;
using UnityEngine;

public interface IJsonFileWriter
{
    bool Write(string filePath, string json);
}

public sealed class AtomicJsonFileWriter : IJsonFileWriter
{
    public bool Write(string filePath, string json)
    {
        string temporaryPath = filePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            using (FileStream stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write))
            {
                using (StreamWriter writer = new StreamWriter(stream, System.Text.Encoding.UTF8, 1024, true))
                {
                    writer.Write(json);
                    writer.Flush();
                }
                stream.Flush(true);
            }

            if (File.Exists(filePath))
            {
                try
                {
                    File.Replace(temporaryPath, filePath, filePath + ".backup");
                }
                catch (PlatformNotSupportedException)
                {
                    // Preserve the previous file before overwriting on platforms without Replace.
                    File.Copy(filePath, filePath + ".backup", true);
                    File.Copy(temporaryPath, filePath, true);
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
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch (Exception exception) { Debug.LogWarning("Could not remove temporary save: " + exception.Message); }
        }
    }
}
