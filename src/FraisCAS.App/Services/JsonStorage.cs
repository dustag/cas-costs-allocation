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
    public static async Task<T?> ReadAsync<T>(string path)
    {
        if (!File.Exists(path)) return default;
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, Options);
        }
        catch (JsonException)
        {
            return default; // corrupted file: ignored rather than blocking the app
        }
    }

    /// <summary>Atomic write: writes to a temporary file, then replaces the target.</summary>
    /// <typeparam name="T">The type to serialize.</typeparam>
    /// <param name="path">The target file path; its folder is created if needed.</param>
    /// <param name="value">The value to serialize.</param>
    /// <returns>A task that completes when the file has been replaced.</returns>
    public static async Task WriteAsync<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        // The stream must be closed before the move, hence the explicit using block.
        await using (var stream = File.Create(tmp))
            await JsonSerializer.SerializeAsync(stream, value, Options);
        File.Move(tmp, path, overwrite: true);
    }
}
