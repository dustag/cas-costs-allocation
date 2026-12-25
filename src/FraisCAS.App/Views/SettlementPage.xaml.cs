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
        SizeChanged += (_, _) => vm.CompactBalances = Width > 0 && Width < BalancesMinimumWidth();
    }

    /// <summary>
    /// Smallest page width that shows a name beside the amounts in the balance table: page and card margins, the
    /// amount columns, the CdC chip and about 70 units for the name.
    /// </summary>
    /// <returns>The width, in device-independent units.</returns>
    private static double BalancesMinimumWidth()
    {
        var amounts = 2 * ColumnWidth("AmountColumnWidth") + ColumnWidth("NetColumnWidth");
        return 64 + amounts + 16 + 40 * Controls.FontScale.Factor + 70;

        // Width of a column resource set by App (0 if missing).
        static double ColumnWidth(string key) =>
            Application.Current?.Resources.TryGetValue(key, out var v) == true && v is GridLength g ? g.Value : 0;
    }
}
