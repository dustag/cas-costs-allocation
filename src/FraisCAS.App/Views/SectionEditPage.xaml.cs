using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Page to edit the expense parameters of a section.</summary>
public partial class SectionEditPage : ContentPage
{
    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public SectionEditPage(SectionEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
