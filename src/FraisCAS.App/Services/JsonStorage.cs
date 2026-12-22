using System.Text.Json;

namespace FraisCAS.Services;

/// <summary>Reads and writes JSON files on local storage.</summary>
internal static class JsonStorage
{
    /// <summary>Serializer options shared by all stores (indented for readability of the files).</summary>
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Reads and deserializes a JSON file.</summary>
    /// <typeparam name="T">The type to deserialize.</typeparam>
    /// <param name="path">The file path.</param>
    /// <returns>The deserialized value, or default if the file does not exist or is not valid JSON.</returns>
    /// <exception cref="IOException">The file stayed unreadable after several attempts.</exception>
    public static async Task<T?> ReadAsync<T>(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (!File.Exists(path)) return default;
            try
            {
                // FileShare.Delete lets a concurrent WriteAsync replace the file while it is being read
                // (Windows refuses to replace a file opened without it: "access denied"); this reader keeps the old content.
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<T>(stream, Options);
            }
            catch (JsonException)
            {
                return default; // corrupted file: ignored rather than blocking the app
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < MaxAttempts)
            {
                // The file is being replaced or briefly locked (antivirus, indexer): try again shortly.
                await Task.Delay(RetryDelay);
            }
        }
    }

    /// <summary>Number of attempts for a read or write that fails because the file is briefly locked.</summary>
    private const int MaxAttempts = 5;

    /// <summary>Delay between two attempts.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>Atomic write: writes to a temporary file, then replaces the target.</summary>
    /// <typeparam name="T">The type to serialize.</typeparam>
    /// <param name="path">The target file path; its folder is created if needed.</param>
    /// <param name="value">The value to serialize.</param>
    /// <returns>A task that completes when the file has been replaced.</returns>
    /// <exception cref="IOException">The target stayed locked after several attempts.</exception>
    /// <exception cref="UnauthorizedAccessException">The target stayed inaccessible after several attempts.</exception>
    public static async Task WriteAsync<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // A unique temporary name, so that two concurrent writes of the same file never share it.
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            // The stream must be closed before the move, hence the explicit using block.
            await using (var stream = File.Create(tmp))
                await JsonSerializer.SerializeAsync(stream, value, Options);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(tmp, path, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < MaxAttempts)
                {
                    // On Windows the target cannot be replaced while another handle has it open without
                    // FileShare.Delete (antivirus, indexer, a reader of an older version): try again shortly.
                    await Task.Delay(RetryDelay);
                }
            }
        }
        finally
        {
            // Left only if serialization or every move attempt failed.
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
