using System.Text.Json;

namespace FraisCAS.Services;

internal static class JsonStorage
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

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
            return default; // fichier corrompu : ignoré plutôt que de bloquer l'app
        }
    }

    /// <summary>Écriture atomique (fichier temporaire puis remplacement).</summary>
    public static async Task WriteAsync<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        await using (var stream = File.Create(tmp))
            await JsonSerializer.SerializeAsync(stream, value, Options);
        File.Move(tmp, path, overwrite: true);
    }
}
