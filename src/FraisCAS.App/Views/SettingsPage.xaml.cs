using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Settings page (language, online mode, feedback, support, version).</summary>
public partial class SettingsPage : ContentPage
{
    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public SettingsPage(SettingsViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
        _vm = vm;
    }

    /// <summary>The page's view model.</summary>
    private readonly SettingsViewModel _vm;

    /// <summary>Asks the store for the tip prices when the page first appears.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await _vm.LoadTipsAsync();
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void: an exception here would close the app
        }
    }
}
