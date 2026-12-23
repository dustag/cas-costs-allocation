using FraisCAS.ViewModels;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Views;

/// <summary>Page to edit the expense parameters of a section.</summary>
/// <remarks>
/// Unlike a course, which is saved automatically, a section is only saved with "Save": its parameters are copied
/// into new courses, so a half-typed value must not be stored. Leaving the page with unsaved changes asks what to do.
/// </remarks>
public partial class SectionEditPage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly SectionEditViewModel _vm;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public SectionEditPage(SectionEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    /// <summary>Starts watching the navigations, to catch any way of leaving the page.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Shell.Navigating covers the back arrow, the Android back button and a tab change alike.
        Shell.Current.Navigating += OnShellNavigating;
    }

    /// <summary>Stops watching the navigations once the page is left.</summary>
    protected override void OnDisappearing()
    {
        Shell.Current.Navigating -= OnShellNavigating;
        base.OnDisappearing();
    }

    /// <summary>
    /// Asks whether to save the changes before leaving the page: save, leave without saving, or stay on the page.
    /// </summary>
    /// <param name="sender">The Shell.</param>
    /// <param name="e">The navigation, which is held with a deferral while the user answers, and cancelled to stay.</param>
    private async void OnShellNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        if (!_vm.HasChanges || !e.CanCancel) return;

        var deferral = e.GetDeferral();
        try
        {
            string save = T("Common_Save"), discard = T("Common_Discard");
            var choice = await Dialogs.ChooseAsync(T("Common_UnsavedChanges"), discard, save);
            // Stay on the page when the user cancels, or when the input is invalid (the alert says why).
            if (choice is null || (choice == save && !await _vm.SaveChangesAsync()))
                e.Cancel();
        }
        catch (Exception ex)
        {
            // async void event handler: an exception here would close the app; stay on the page instead.
            MauiProgram.LogCrash(ex);
            e.Cancel();
        }
        finally
        {
            deferral.Complete();
        }
    }
}
