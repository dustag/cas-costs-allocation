using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Page to edit a course: details, people, cars and other expenses.</summary>
public partial class CourseEditPage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly CourseEditViewModel _vm;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public CourseEditPage(CourseEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    /// <summary>Starts the synchronisation of a shared course while the page is visible.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _vm.OnAppearing();
    }

    /// <summary>Saves the course automatically when leaving the page and stops its synchronisation.</summary>
    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.OnDisappearing();
        try
        {
            await _vm.SaveAsync(); // auto-save when leaving the page
        }
        catch (Exception ex)
        {
            // async void lifecycle override: an exception here would close the app. The course was
            // already auto-saved after the last change, so logging is enough.
            MauiProgram.LogCrash(ex);
        }
    }
}
