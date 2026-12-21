using CommunityToolkit.Mvvm.ComponentModel;
using FraisCAS.Localization;
using FraisCAS.Services;

namespace FraisCAS.ViewModels;

/// <summary>Application settings: language and version information.</summary>
public partial class SettingsViewModel : ObservableObject
{
    /// <summary>Language codes, in the same order as <see cref="Languages"/> ("" = system language).</summary>
    private static readonly string[] Codes = ["", "fr", "de", "it"];

    /// <summary>The settings service where the language is saved.</summary>
    private readonly SettingsService _settings;

    /// <summary>Creates the view model and selects the saved language.</summary>
    /// <param name="settings">The settings service.</param>
    public SettingsViewModel(SettingsService settings)
    {
        _settings = settings;
        // Set the backing field so that the initial selection does not re-apply the language.
        languageIndex = Math.Max(0, Array.IndexOf(Codes, settings.Language));
    }

    /// <summary>Gets the language names, each in its own language (they do not depend on the chosen language), except the translated "system" entry.</summary>
    public string[] Languages => [LocalizationManager.T("Settings_LanguageSystem"), "Français", "Deutsch", "Italiano"];

    /// <summary>Gets the application version and build number.</summary>
    public string Version => $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})";

    /// <summary>Index of the selected language in <see cref="Languages"/>.</summary>
    [ObservableProperty] private int languageIndex;

    /// <summary>Saves and applies the selected language.</summary>
    /// <param name="value">The selected index; out-of-range values (e.g. -1 while the picker resets) are ignored.</param>
    partial void OnLanguageIndexChanged(int value)
    {
        if (value < 0 || value >= Codes.Length) return;
        _settings.Language = Codes[value];
        LocalizationManager.Instance.SetLanguage(Codes[value]);
    }
}
