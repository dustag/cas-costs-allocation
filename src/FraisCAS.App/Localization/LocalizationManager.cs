using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace FraisCAS.Localization;

/// <summary>
/// Fournit les textes traduits (fr, de, it) et permet de changer de langue à chaud :
/// toutes les liaisons {loc:Translate} se mettent à jour.
/// </summary>
public sealed class LocalizationManager : INotifyPropertyChanged
{
    public static readonly string[] SupportedLanguages = ["fr", "de", "it"];

    public static LocalizationManager Instance { get; } = new();

    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    private readonly ResourceManager _resources =
        new("FraisCAS.Resources.Strings.AppResources", typeof(LocalizationManager).Assembly);

    public event PropertyChangedEventHandler? PropertyChanged;

    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("fr-CH");

    public string this[string key] => _resources.GetString(key, Culture) ?? key;

    /// <summary>Langue choisie : "fr", "de", "it" ou vide pour suivre le système.</summary>
    public void SetLanguage(string? language)
    {
        var lang = string.IsNullOrEmpty(language) ? SystemCulture.TwoLetterISOLanguageName : language;
        if (!SupportedLanguages.Contains(lang)) lang = "fr";

        Culture = CultureInfo.GetCultureInfo(lang + "-CH");
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentCulture = Culture;

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Pour les textes construits dans le code (à recalculer).</summary>
    public event EventHandler? LanguageChanged;

    public static string T(string key) => Instance[key];

    public static string T(string key, params object?[] args) =>
        string.Format(Instance.Culture, Instance[key], args);
}
