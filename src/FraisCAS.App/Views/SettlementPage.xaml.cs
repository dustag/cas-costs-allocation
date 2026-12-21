using FraisCAS.ViewModels;

namespace FraisCAS.Views;

public partial class SettlementPage : ContentPage
{
    public SettlementPage(SettlementViewModel vm)
    {
        InitializeComponent();
        vm.ReceiptView = Receipt;
        BindingContext = vm;
    }
}
