using FraisCAS.Core.Models;

namespace FraisCAS.Services;

/// <summary>The user's sections, each with its own expense parameters, stored in a single JSON file.</summary>
/// <param name="settings">The settings service, used to read and update the default section.</param>
public sealed class SectionStore(SettingsService settings)
{
    /// <summary>Path of the sections file.</summary>
    private readonly string _path = Path.Combine(FileSystem.AppDataDirectory, "sections.json");

    /// <summary>In-memory copy of the sections, loaded on first access.</summary>
    private List<Section>? _cache;

    /// <summary>Loads all sections, adding the built-in sections on first use and after an update that adds some.</summary>
    /// <returns>The sections sorted by name.</returns>
    public async Task<IReadOnlyList<Section>> GetAllAsync()
    {
        if (_cache is null)
        {
            _cache = await JsonStorage.ReadAsync<List<Section>>(_path) ?? [];
            if (settings.PresetsVersion < SectionPresets.Version)
            {
                // Only the missing presets are added: a section with the same name (created or edited by the user)
                // is kept as it is, and a preset deleted afterwards is not added again (the version is stored).
                foreach (var preset in SectionPresets.Create())
                    if (!_cache.Any(s => string.Equals(s.Name, preset.Name, StringComparison.CurrentCultureIgnoreCase)))
                        _cache.Add(preset);
                if (settings.DefaultSectionId is not { } id || _cache.All(s => s.Id != id))
                    settings.DefaultSectionId = _cache.FirstOrDefault(s => s.Name == SectionPresets.YverdonName)?.Id ?? _cache[0].Id;
                await PersistAsync();
                settings.PresetsVersion = SectionPresets.Version;
            }
        }
        return _cache.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Gets a section by identifier.</summary>
    /// <param name="id">The section identifier.</param>
    /// <returns>The section, or null if not found.</returns>
    public async Task<Section?> GetAsync(Guid id) => (await GetAllAsync()).FirstOrDefault(s => s.Id == id);

    /// <summary>Finds a section by name, ignoring case (used to detect an import that would replace a section).</summary>
    /// <param name="name">The section name.</param>
    /// <returns>The section with this name, or null if there is none.</returns>
    public async Task<Section?> FindByNameAsync(string name) =>
        (await GetAllAsync()).FirstOrDefault(s => string.Equals(s.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Gets the default section.</summary>
    /// <returns>The default section, or the first one if no default is set, or null if there is none.</returns>
    public async Task<Section?> GetDefaultAsync()
    {
        var all = await GetAllAsync();
        return all.FirstOrDefault(s => s.Id == settings.DefaultSectionId) ?? all.FirstOrDefault();
    }

    /// <summary>Adds or replaces a section and persists the list.</summary>
    /// <param name="section">The section to save.</param>
    /// <returns>A task that completes when the file has been written.</returns>
    public async Task SaveAsync(Section section)
    {
        await GetAllAsync(); // ensures the cache is loaded
        _cache!.RemoveAll(s => s.Id == section.Id);
        _cache.Add(section);
        await PersistAsync();
    }

    /// <summary>Deletes a section; if it was the default one, the first remaining section becomes the default.</summary>
    /// <param name="id">The section identifier.</param>
    /// <returns>A task that completes when the file has been written.</returns>
    public async Task DeleteAsync(Guid id)
    {
        await GetAllAsync(); // ensures the cache is loaded
        _cache!.RemoveAll(s => s.Id == id);
        if (settings.DefaultSectionId == id) settings.DefaultSectionId = _cache.FirstOrDefault()?.Id;
        await PersistAsync();
    }

    /// <summary>Writes the cached sections to disk.</summary>
    /// <returns>A task that completes when the file has been written.</returns>
    private Task PersistAsync() => JsonStorage.WriteAsync(_path, _cache);
}
