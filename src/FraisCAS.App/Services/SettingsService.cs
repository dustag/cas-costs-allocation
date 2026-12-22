namespace FraisCAS.Services;

/// <summary>User settings persisted in the platform preferences.</summary>
/// <param name="preferences">The platform preferences store.</param>
public sealed class SettingsService(IPreferences preferences)
{
    /// <summary>Gets or sets the UI language: "fr", "de", "it" or "" (system language).</summary>
    public string Language
    {
        get => preferences.Get("language", "");
        set => preferences.Set("language", value);
    }

    /// <summary>Gets or sets the version of the built-in sections already added (see <see cref="Core.Models.SectionPresets.Version"/>).</summary>
    public int PresetsVersion
    {
        get => preferences.Get("presetsVersion", 0);
        set => preferences.Set("presetsVersion", value);
    }

    /// <summary>Gets or sets the identifier of the section preselected for new courses (stored as a string, empty when null).</summary>
    public Guid? DefaultSectionId
    {
        get => Guid.TryParse(preferences.Get("defaultSection", ""), out var id) ? id : null;
        set => preferences.Set("defaultSection", value?.ToString() ?? "");
    }
}
