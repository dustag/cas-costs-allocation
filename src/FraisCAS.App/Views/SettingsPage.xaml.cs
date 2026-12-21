using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Settings page (language, version).</summary>
public partial class SettingsPage : ContentPage
{
    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public SettingsPage(SettingsViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
