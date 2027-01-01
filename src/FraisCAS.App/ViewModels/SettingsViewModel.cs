using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Localization;
using FraisCAS.Services;

namespace FraisCAS.ViewModels;

/// <summary>Application settings: language, online mode, guided tour, feedback links and version information.</summary>
public partial class SettingsViewModel : ObservableObject
{
    /// <summary>Language codes, in the same order as <see cref="Languages"/> ("" = system language).</summary>
    private static readonly string[] Codes = ["", "fr", "de", "it"];

    /// <summary>The public GitHub repository of the application.</summary>
    private const string RepositoryUrl = "https://github.com/dustag/cas-costs-allocation";

    /// <summary>The GitHub Sponsors page of the developer, also listed in .github/FUNDING.yml.</summary>
    private const string SponsorsUrl = "https://github.com/sponsors/dustag";

    /// <summary>
    /// Whether the GitHub Sponsors button is shown: only where the app is not sold through a store (Windows). Google
    /// Play and the App Store require their own billing for money given to the developer inside the app.
    /// </summary>
    public bool ShowSponsors => !TipService.IsSupported;

    /// <summary>Whether the in-app purchase tips are shown: on Android and iOS, once the store has listed them.</summary>
    public bool ShowTips => Tips.Count > 0;

    /// <summary>Whether the text asking for support is shown: with the GitHub Sponsors button or the tips.</summary>
    public bool ShowSupportHelp => ShowSponsors || ShowTips;

    /// <summary>The tip buttons, with the store price once it is known.</summary>
    public ObservableCollection<TipButton> Tips { get; } = [];

    /// <summary>The store tips.</summary>
    private readonly TipService _tips;

    /// <summary>Whether the tip prices were already asked to the store (once per page).</summary>
    private bool _tipsLoaded;

    /// <summary>The settings service where the language is saved.</summary>
    private readonly SettingsService _settings;

    /// <summary>The guided tour, restarted from this page.</summary>
    private readonly TourService _tour;

    /// <summary>The online mode, switched on and off from this page.</summary>
    private readonly OnlineService _online;

    /// <summary>Creates the view model and selects the saved language.</summary>
    /// <param name="settings">The settings service.</param>
    /// <param name="tour">The guided tour service.</param>
    /// <param name="online">The online mode service.</param>
    /// <param name="tips">The store tips service.</param>
    public SettingsViewModel(SettingsService settings, TourService tour, OnlineService online, TipService tips)
    {
        _tips = tips;
        _settings = settings;
        _tour = tour;
        _online = online;
        // Set the backing fields so that the initial values do not re-apply the language or re-ask the consent.
        languageIndex = Math.Max(0, Array.IndexOf(Codes, settings.Language));
        onlineMode = online.IsEnabled;
    }

    /// <summary>Asks the store for the tip prices, the first time the page appears (Android, iOS).</summary>
    /// <returns>A task that completes when the buttons show the prices, or when the store did not answer.</returns>
    public async Task LoadTipsAsync()
    {
        if (!TipService.IsSupported || _tipsLoaded) return;
        _tipsLoaded = true;
        SetTips(await _tips.GetProductsAsync());
    }

    /// <summary>Replaces the tip buttons.</summary>
    /// <param name="products">The tips the store sells, with their prices.</param>
    private void SetTips(IEnumerable<TipProduct> products)
    {
        Tips.Clear();
        foreach (var product in products)
        {
            var name = LocalizationManager.T(product.ProductId switch
            {
                TipService.Small => "Tip_Small",
                TipService.Medium => "Tip_Medium",
                _ => "Tip_Large",
            });
            Tips.Add(new TipButton(product.ProductId,
                product.Price is null ? name : LocalizationManager.T("Tip_WithPrice", name, product.Price)));
        }
        OnPropertyChanged(nameof(ShowTips));
        OnPropertyChanged(nameof(ShowSupportHelp));
    }

    /// <summary>Pays a tip through the store, then thanks the user or explains why it did not work.</summary>
    /// <param name="productId">The product id of the tip.</param>
    /// <returns>A task that completes when the store sheet is closed and the message shown.</returns>
    [RelayCommand]
    private async Task BuyTipAsync(string productId)
    {
        TipResult result;
        try
        {
            result = await _tips.BuyAsync(productId);
        }
        catch (Exception ex)
        {
            // A command exception would close the app: a failed tip is only reported.
            MauiProgram.LogCrash(ex);
            result = TipResult.Unavailable;
        }
        var message = result switch
        {
            TipResult.Thanks => "Tip_Thanks",
            TipResult.Pending => "Tip_Pending",
            TipResult.Unavailable => "Tip_Unavailable",
            _ => null, // cancelled: the user closed the store sheet on purpose, nothing to say
        };
        if (message is not null)
            await Dialogs.AlertAsync(LocalizationManager.T("Settings_Support"), LocalizationManager.T(message));
    }

    /// <summary>Whether the online mode is on, as shown by the switch.</summary>
    [ObservableProperty] private bool onlineMode;

    /// <summary>True while the switch is being set back to the real state, so that this change is not handled again.</summary>
    private bool _syncingOnlineMode;

    /// <summary>
    /// Asks for the consent (on) or what to do with the courses put online (off) when the switch is toggled. The switch
    /// shows the real state afterwards: back off if the consent was declined, back on if switching off was cancelled.
    /// </summary>
    /// <param name="value">The new position of the switch.</param>
    partial void OnOnlineModeChanged(bool value)
    {
        if (_syncingOnlineMode || value == _online.IsEnabled) return;
        // The dialogs cannot be awaited inside the property setter: run them next, then align the switch.
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                if (value) await _online.EnableAsync();
                else await _online.DisableAsync();
            }
            catch (Exception ex)
            {
                MauiProgram.LogCrash(ex); // must not close the app
            }
            _syncingOnlineMode = true;
            OnlineMode = _online.IsEnabled;
            _syncingOnlineMode = false;
        });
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

    /// <summary>Opens the GitHub Sponsors page, to help pay the store fees.</summary>
    /// <returns>A task that completes when the browser has been asked to open the page.</returns>
    [RelayCommand]
    private Task OpenSponsorsAsync() => Launcher.Default.TryOpenAsync(new Uri(SponsorsUrl));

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

/// <summary>A tip button of the Settings page.</summary>
/// <param name="ProductId">The product id of the tip, passed to the purchase command.</param>
/// <param name="Text">The button text: the tip's name and, once known, its price.</param>
public sealed record TipButton(string ProductId, string Text);
