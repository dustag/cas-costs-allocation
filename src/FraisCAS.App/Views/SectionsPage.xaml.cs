using FraisCAS.ViewModels;

namespace FraisCAS.Views;

public partial class SectionsPage : ContentPage
{
    private readonly SectionsViewModel _vm;

    public SectionsPage(SectionsViewModel vm)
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
