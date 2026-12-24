using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Localization;
using FraisCAS.Services;

namespace FraisCAS.ViewModels;

/// <summary>Application settings: language, feedback links and version information.</summary>
public partial class SettingsViewModel : ObservableObject
{
    /// <summary>Language codes, in the same order as <see cref="Languages"/> ("" = system language).</summary>
    private static readonly string[] Codes = ["", "fr", "de", "it"];

    /// <summary>The public GitHub repository of the application.</summary>
    private const string RepositoryUrl = "https://github.com/dustag/cas-costs-allocation";

    /// <summary>The settings service where the language is saved.</summary>
    private readonly SettingsService _settings;

    /// <summary>The guided tour, restarted from this page.</summary>
    private readonly TourService _tour;

    /// <summary>Creates the view model and selects the saved language.</summary>
    /// <param name="settings">The settings service.</param>
    /// <param name="tour">The guided tour service.</param>
    public SettingsViewModel(SettingsService settings, TourService tour)
    {
        _settings = settings;
        _tour = tour;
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
        if (_refreshingLanguages || value < 0 || value >= Codes.Length) return;
        _settings.Language = Codes[value];
        LocalizationManager.Instance.SetLanguage(Codes[value]);

        // The "system language" entry is translated: rebuild the list in the new language. The picker clears its
        // selection when its items change (pushing -1 back through the binding), so restore it afterwards.
        _refreshingLanguages = true;
        try
        {
            OnPropertyChanged(nameof(Languages));
            languageIndex = value;
            OnPropertyChanged(nameof(LanguageIndex));
        }
        finally
        {
            _refreshingLanguages = false;
        }
    }

    /// <summary>True while <see cref="Languages"/> is being rebuilt, so the selection changes it causes are ignored.</summary>
    private bool _refreshingLanguages;

    /// <summary>Restarts the guided tour.</summary>
    /// <returns>A task that completes when the first step of the tour is shown.</returns>
    [RelayCommand]
    private Task StartTourAsync() => _tour.StartAsync();

    /// <summary>Opens the GitHub bug report form, with the version and platform filled in.</summary>
    /// <returns>A task that completes when the browser has been asked to open the page.</returns>
    [RelayCommand]
    private Task ReportBugAsync() => OpenNewIssueAsync("bug_report.yml");

    /// <summary>Opens the GitHub request form (e.g. the rules of another section), with the version and platform filled in.</summary>
    /// <returns>A task that completes when the browser has been asked to open the page.</returns>
    [RelayCommand]
    private Task RequestFeatureAsync() => OpenNewIssueAsync("feature_request.yml");

    /// <summary>Opens the GitHub repository in the browser.</summary>
    /// <returns>A task that completes when the browser has been asked to open the page.</returns>
    [RelayCommand]
    private Task OpenRepositoryAsync() => Launcher.Default.TryOpenAsync(new Uri(RepositoryUrl));

    /// <summary>Opens a GitHub issue form of .github/ISSUE_TEMPLATE, with its "version" field filled in.</summary>
    /// <param name="template">The file name of the issue form (its labels are set by the form).</param>
    /// <returns>A task that completes when the browser has been asked to open the page.</returns>
    private Task OpenNewIssueAsync(string template)
    {
        // GitHub fills an issue form field from the query parameter named after its id.
        var version = $"{Version} · {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}";
        var url = $"{RepositoryUrl}/issues/new?template={template}&version={Uri.EscapeDataString(version)}";
        // TryOpenAsync rather than OpenAsync: the button simply does nothing when no browser is available.
        return Launcher.Default.TryOpenAsync(new Uri(url));
    }
}
