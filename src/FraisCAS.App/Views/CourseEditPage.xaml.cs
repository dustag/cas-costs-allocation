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

    /// <summary>Saves the course automatically when leaving the page.</summary>
    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        await _vm.SaveAsync(); // auto-save when leaving the page (async void: lifecycle override)
    }
}
