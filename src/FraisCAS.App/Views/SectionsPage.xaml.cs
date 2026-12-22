using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Page listing the user's sections.</summary>
public partial class SectionsPage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly SectionsViewModel _vm;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public SectionsPage(SectionsViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    /// <summary>Reloads the sections each time the page appears (e.g. after editing one).</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            await _vm.LoadAsync();
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void lifecycle override: must not close the app
        }
    }
}
