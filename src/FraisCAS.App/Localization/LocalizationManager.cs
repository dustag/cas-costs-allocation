using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace FraisCAS.Localization;

/// <summary>
/// Provides the translated texts (fr, de, it) and allows switching language at runtime:
/// all {loc:Translate} bindings are refreshed.
/// </summary>
public sealed class LocalizationManager : INotifyPropertyChanged
{
    /// <summary>Two-letter codes of the languages available in the .resx files.</summary>
    public static readonly string[] SupportedLanguages = ["fr", "de", "it"];

    /// <summary>Gets the single instance used by XAML bindings and code.</summary>
    public static LocalizationManager Instance { get; } = new();

    /// <summary>UI culture of the device, captured at startup before the app overrides it.</summary>
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    /// <summary>Resource manager reading the AppResources.*.resx files.</summary>
    private readonly ResourceManager _resources =
        new("FraisCAS.Resources.Strings.AppResources", typeof(LocalizationManager).Assembly);

    /// <summary>Raised when the language changes, so that bindings on the indexer are refreshed.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the current culture (always a Swiss variant: fr-CH, de-CH or it-CH).</summary>
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("fr-CH");

    /// <summary>Gets the translated text of a resource key in the current culture.</summary>
    /// <param name="key">The resource key.</param>
    /// <returns>The translated text, or the key itself if it is missing.</returns>
    public string this[string key] => _resources.GetString(key, Culture) ?? key;

    /// <summary>Sets the chosen language: "fr", "de", "it" or empty to follow the system.</summary>
    /// <param name="language">The two-letter language code, or null/empty for the system language. Unsupported languages fall back to French.</param>
    public void SetLanguage(string? language)
    {
        var lang = string.IsNullOrEmpty(language) ? SystemCulture.TwoLetterISOLanguageName : language;
        if (!SupportedLanguages.Contains(lang)) lang = "fr";

        // Swiss variant so that numbers and dates use Swiss conventions.
        Culture = CultureInfo.GetCultureInfo(lang + "-CH");
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentCulture = Culture;

        // Notify with an empty name and "Item[]": MAUI refreshes indexer bindings ([Key]) only with these.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised after a language change, for texts built in code (which must be recomputed).</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>Gets the translated text of a resource key.</summary>
    /// <param name="key">The resource key.</param>
    /// <returns>The translated text, or the key itself if it is missing.</returns>
    public static string T(string key) => Instance[key];

    /// <summary>Gets the translated text of a resource key, formatted with the given arguments.</summary>
    /// <param name="key">The resource key of a composite format string.</param>
    /// <param name="args">The format arguments.</param>
    /// <returns>The formatted, translated text.</returns>
    public static string T(string key, params object?[] args) =>
        string.Format(Instance.Culture, Instance[key], args);
}
