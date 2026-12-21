namespace FraisCAS.Services;

public sealed class SettingsService(IPreferences preferences)
{
    /// <summary>"fr", "de", "it" ou "" (langue du système).</summary>
    public string Language
    {
        get => preferences.Get("language", "");
        set => preferences.Set("language", value);
    }

    public Guid? DefaultSectionId
    {
        get => Guid.TryParse(preferences.Get("defaultSection", ""), out var id) ? id : null;
        set => preferences.Set("defaultSection", value?.ToString() ?? "");
    }
}
