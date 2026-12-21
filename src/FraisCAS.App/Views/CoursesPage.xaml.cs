using FraisCAS.ViewModels;

namespace FraisCAS.Views;

public partial class CoursesPage : ContentPage
{
    private readonly CoursesViewModel _vm;

    public CoursesPage(CoursesViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
    }
}
