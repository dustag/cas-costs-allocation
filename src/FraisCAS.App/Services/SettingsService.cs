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

    /// <summary>Gets or sets whether the guided tour was seen (finished, quit or declined); it then no longer starts by itself.</summary>
    public bool TourSeen
    {
        get => preferences.Get("tourSeen", false);
        set => preferences.Set("tourSeen", value);
    }

    /// <summary>
    /// Gets or sets whether the online mode is on: courses can be shared through the server. Off by default, and only
    /// switched on after the user agreed to the data sharing (<see cref="OnlineConsentAt"/>).
    /// </summary>
    public bool OnlineMode
    {
        get => preferences.Get("onlineMode", false);
        set => preferences.Set("onlineMode", value);
    }

    /// <summary>Gets or sets when the user last agreed to the data sharing of the online mode (UTC), or null.</summary>
    public DateTime? OnlineConsentAt
    {
        get => DateTime.TryParse(preferences.Get("onlineConsentAt", ""), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : null;
        set => preferences.Set("onlineConsentAt", value?.ToString("o", System.Globalization.CultureInfo.InvariantCulture) ?? "");
    }
}
