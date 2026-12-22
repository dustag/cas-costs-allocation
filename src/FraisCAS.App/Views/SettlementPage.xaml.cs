using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Page showing the settlement of a course and the sending options.</summary>
public partial class SettlementPage : ContentPage
{
    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The view model, provided by dependency injection.</param>
    public SettlementPage(SettlementViewModel vm)
    {
        InitializeComponent();
        // The view model renders this element as an image when sharing.
        vm.ReceiptView = Receipt;
        BindingContext = vm;
    }
}
