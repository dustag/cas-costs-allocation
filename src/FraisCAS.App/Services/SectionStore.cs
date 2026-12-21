using FraisCAS.Core.Models;

namespace FraisCAS.Services;

/// <summary>Sections de l'utilisateur, chacune avec ses paramètres de défraiement.</summary>
public sealed class SectionStore(SettingsService settings)
{
    private readonly string _path = Path.Combine(FileSystem.AppDataDirectory, "sections.json");
    private List<Section>? _cache;

    public async Task<IReadOnlyList<Section>> GetAllAsync()
    {
        if (_cache is null)
        {
            _cache = await JsonStorage.ReadAsync<List<Section>>(_path) ?? [];
            if (_cache.Count == 0)
            {
                // Première utilisation : section d'exemple, à adapter au programme annuel.
                var yverdon = new Section
                {
                    Name = "Yverdon",
                    Parameters = new CostParameters { RatePerKm = 0.50m, RoundingStep = 0.05m },
                };
                _cache.Add(yverdon);
                settings.DefaultSectionId = yverdon.Id;
                await PersistAsync();
            }
        }
        return _cache.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<Section?> GetAsync(Guid id) => (await GetAllAsync()).FirstOrDefault(s => s.Id == id);

    public async Task<Section?> GetDefaultAsync()
    {
        var all = await GetAllAsync();
        return all.FirstOrDefault(s => s.Id == settings.DefaultSectionId) ?? all.FirstOrDefault();
    }

    public async Task SaveAsync(Section section)
    {
        await GetAllAsync();
        _cache!.RemoveAll(s => s.Id == section.Id);
        _cache.Add(section);
        await PersistAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        await GetAllAsync();
        _cache!.RemoveAll(s => s.Id == id);
        if (settings.DefaultSectionId == id) settings.DefaultSectionId = _cache.FirstOrDefault()?.Id;
        await PersistAsync();
    }

    private Task PersistAsync() => JsonStorage.WriteAsync(_path, _cache);
}
