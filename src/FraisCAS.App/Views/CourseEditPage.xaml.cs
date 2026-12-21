using FraisCAS.ViewModels;

namespace FraisCAS.Views;

public partial class CourseEditPage : ContentPage
{
    private readonly CourseEditViewModel _vm;

    public CourseEditPage(CourseEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        await _vm.SaveAsync(); // sauvegarde automatique en quittant la page
    }
}
