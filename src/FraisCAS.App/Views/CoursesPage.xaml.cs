using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Page listing the saved courses.</summary>
public partial class CoursesPage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly CoursesViewModel _vm;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public CoursesPage(CoursesViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    /// <summary>Reloads the courses each time the page appears (e.g. after editing one).</summary>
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
