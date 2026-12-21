using CommunityToolkit.Mvvm.ComponentModel;
using FraisCAS.Localization;
using FraisCAS.Services;

namespace FraisCAS.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private static readonly string[] Codes = ["", "fr", "de", "it"];
    private readonly SettingsService _settings;

    public SettingsViewModel(SettingsService settings)
    {
        _settings = settings;
        languageIndex = Math.Max(0, Array.IndexOf(Codes, settings.Language));
    }

    /// <summary>Noms des langues dans leur propre langue (ne dépendent pas de la langue choisie).</summary>
    public string[] Languages => [LocalizationManager.T("Settings_LanguageSystem"), "Français", "Deutsch", "Italiano"];

    public string Version => $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})";

    [ObservableProperty] private int languageIndex;

    partial void OnLanguageIndexChanged(int value)
    {
        if (value < 0 || value >= Codes.Length) return;
        _settings.Language = Codes[value];
        LocalizationManager.Instance.SetLanguage(Codes[value]);
    }
}
