using FraisCAS.Services;
using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Page listing the user's sections.</summary>
public partial class SectionsPage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly SectionsViewModel _vm;

    /// <summary>The service that imports section files, observed to reload the list after an import.</summary>
    private readonly SectionImporter _importer;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    /// <param name="importer">The section importer, provided by dependency injection.</param>
    public SectionsPage(SectionsViewModel vm, SectionImporter importer)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
        _importer = importer;
    }

    /// <summary>Reloads the sections each time the page appears (e.g. after editing one) and listens to imports.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Subscribed only while visible, so that the singleton importer never keeps a hidden page alive.
        _importer.Imported += OnImported;
        await ReloadAsync();
    }

    /// <summary>Stops listening to imports when the page is hidden.</summary>
    protected override void OnDisappearing()
    {
        _importer.Imported -= OnImported;
        base.OnDisappearing();
    }

    /// <summary>Reloads the list after a section was imported while the page is visible.</summary>
    /// <param name="sender">The importer.</param>
    /// <param name="e">Empty event data.</param>
    private async void OnImported(object? sender, EventArgs e) => await ReloadAsync();

    /// <summary>Reloads the section list; errors are logged rather than closing the app.</summary>
    /// <returns>A task that completes when the list is reloaded.</returns>
    private async Task ReloadAsync()
    {
        try
        {
            await _vm.LoadAsync();
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // called from async void handlers: must not close the app
        }
    }
}
