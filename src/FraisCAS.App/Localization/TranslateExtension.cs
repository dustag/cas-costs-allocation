using Microsoft.Maui.Controls.Xaml;

namespace FraisCAS.Localization;

/// <summary>XAML markup extension for translated texts. Usage: Text="{loc:Translate Courses_Title}".</summary>
[ContentProperty(nameof(Key))]
[AcceptEmptyServiceProvider]
public sealed class TranslateExtension : IMarkupExtension<BindingBase>
{
    /// <summary>Gets or sets the resource key to translate.</summary>
    public string Key { get; set; } = "";

    /// <summary>
    /// Creates a one-way binding to the <see cref="LocalizationManager"/> indexer, so that the
    /// text is updated when the language changes.
    /// </summary>
    /// <param name="serviceProvider">The XAML service provider (unused).</param>
    /// <returns>A binding to <c>LocalizationManager.Instance[Key]</c>.</returns>
    public BindingBase ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]", BindingMode.OneWay, source: LocalizationManager.Instance);

    /// <summary>Non-generic implementation forwarding to <see cref="ProvideValue(IServiceProvider)"/>.</summary>
    /// <param name="serviceProvider">The XAML service provider (unused).</param>
    /// <returns>The binding to the translated text.</returns>
    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
