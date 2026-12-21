using FraisCAS.ViewModels;

namespace FraisCAS.Views;

public partial class SectionEditPage : ContentPage
{
    public SectionEditPage(SectionEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
