using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>
/// Edit card of an expense. The fields shown depend on the kind (IsCar, IsOvernight…).
/// Amounts are entered as text to accept "12.50" as well as "12,50".
/// </summary>
public partial class ExpenseItemViewModel : ObservableObject
{
    /// <summary>The course view model that owns this item and must be notified of changes.</summary>
    private readonly CourseEditViewModel _owner;

    /// <summary>True while the constructor sets the initial values, to ignore change callbacks.</summary>
    private bool _loading;

    /// <summary>Creates the edit card of an expense and fills the text fields from the model.</summary>
    /// <param name="expense">The expense to edit.</param>
    /// <param name="owner">The course view model (provides people, parameters and recalculation).</param>
    public ExpenseItemViewModel(Expense expense, CourseEditViewModel owner)
    {
        Expense = expense;
        _owner = owner;
        CanEdit = owner.CanEdit;
        _loading = true;
        // Backing fields are set directly so that no OnXxxChanged callback runs during construction.
        switch (expense)
        {
            case CarExpense c:
                kilometers = Num(c.Kilometers);
                extras = Num(c.Extras);
                break;
            case LeaderOvernightExpense o:
                nights = o.Nights.ToString(CultureInfo.InvariantCulture);
                pricePerNight = Num(o.PricePerNight);
                label = o.Place ?? "";
                break;
            case LeaderPublicTransportExpense t:
                amount = Num(t.Amount);
                label = t.Route ?? "";
                break;
            case LeaderLiftExpense l:
                amount = Num(l.Amount);
                label = l.Place ?? "";
                break;
            case GuideExpense g:
                amount = Num(g.Amount);
                label = g.GuideName ?? "";
                break;
            case OtherExpense x:
                amount = Num(x.Amount);
                label = x.Label;
                splitIndex = x.Split == SplitGroup.Everyone ? 1 : 0;
                break;
        }
        payer = owner.People.FirstOrDefault(p => p.Person.Id == expense.PayerId);
        _loading = false;
    }

    /// <summary>Gets the edited expense.</summary>
    public Expense Expense { get; }

    /// <summary>
    /// Gets whether the course can be changed on this phone. Read when the item is built: the page rebuilds its items
    /// when the edit right changes.
    /// </summary>
    public bool CanEdit { get; }

    /// <summary>Gets the kind of the expense.</summary>
    public ExpenseKind Kind => Expense.Kind;

    /// <summary>Gets whether the expense is a car (shows km and extras fields).</summary>
    public bool IsCar => Kind == ExpenseKind.Car;

    /// <summary>Gets whether the expense is a leader overnight stay (shows nights and price per night fields).</summary>
    public bool IsOvernight => Kind == ExpenseKind.LeaderOvernight;

    /// <summary>
    /// Gets whether the actual price per night is entered. Not when the section reimburses the leaders: it pays a
    /// flat rate per night whatever the price (Neuchâtel art. 6.2a).
    /// </summary>
    public bool HasPricePerNight => IsOvernight && !_owner.Parameters.SectionReimbursesLeaders;

    /// <summary>Gets whether the expense has a single amount field.</summary>
    public bool HasAmount => Kind is ExpenseKind.LeaderPublicTransport or ExpenseKind.LeaderLift or ExpenseKind.Guide or ExpenseKind.Other;

    /// <summary>Gets whether the expense is a free-form expense (shows the split selector).</summary>
    public bool IsOther => Kind == ExpenseKind.Other;

    /// <summary>Gets whether the expense is a leader expense (Yverdon art. 8.3/8.4), paid by a leader.</summary>
    public bool IsLeaderExpense => Kind is ExpenseKind.LeaderOvernight or ExpenseKind.LeaderPublicTransport or ExpenseKind.LeaderLift;

    /// <summary>Gets whether the payer can be chosen. For a car, the payer (driver) is set by the person's "car" checkbox.</summary>
    public bool CanChoosePayer => !IsCar;

    /// <summary>Gets the translated name of the expense kind.</summary>
    public string KindLabel => KindName(Kind);

    /// <summary>Gets the placeholder of the label field, depending on the kind.</summary>
    public string LabelPlaceholder => Kind switch
    {
        ExpenseKind.LeaderOvernight => T("Expense_PlacePlaceholder"),
        ExpenseKind.LeaderPublicTransport => T("Expense_RoutePlaceholder"),
        ExpenseKind.LeaderLift => T("Expense_LiftPlaceholder"),
        ExpenseKind.Guide => T("Expense_GuidePlaceholder"),
        _ => T("Expense_LabelPlaceholder"),
    };

    /// <summary>Gets the caption of the payer picker ("Leader" for leader expenses, "Paid by" otherwise).</summary>
    public string PayerLabel => IsLeaderExpense ? T("Expense_Leader") : T("Expense_PaidBy");

    /// <summary>Gets the payer choices: the leaders for their own expenses (Yverdon art. 8.3/8.4), otherwise everyone.</summary>
    public ObservableCollection<PersonItemViewModel> PayerCandidates => IsLeaderExpense ? _owner.Leaders : _owner.People;

    /// <summary>Gets the split choices; the index matches <see cref="SplitIndex"/> (0 = participants, 1 = everyone).</summary>
    public string[] SplitOptions { get; } = [T("Split_Participants"), T("Split_Everyone")];

    /// <summary>Person who advanced the money.</summary>
    [ObservableProperty] private PersonItemViewModel? payer;

    /// <summary>Distance driven, as entered (car).</summary>
    [ObservableProperty] private string kilometers = "";

    /// <summary>Parking, toll, tunnel… costs, as entered (car).</summary>
    [ObservableProperty] private string extras = "";

    /// <summary>Number of nights, as entered (overnight stay).</summary>
    [ObservableProperty] private string nights = "";

    /// <summary>Actual price per night, as entered (overnight stay).</summary>
    [ObservableProperty] private string pricePerNight = "";

    /// <summary>Amount, as entered (public transport, guide, other).</summary>
    [ObservableProperty] private string amount = "";

    /// <summary>Place, route, guide name or label, depending on the kind.</summary>
    [ObservableProperty] private string label = "";

    /// <summary>Selected split for an other expense: 0 = participants, 1 = everyone.</summary>
    [ObservableProperty] private int splitIndex;

    /// <summary>Gets the card title: "Car of X" for cars, otherwise the kind followed by the label if any.</summary>
    public string Title => IsCar
        ? T("Expense_CarOf", Payer?.Name ?? "?")
        : string.IsNullOrWhiteSpace(Label) ? KindLabel : $"{KindLabel} – {Label}";

    /// <summary>Gets the formatted amount of the expense, rounded to the centime.</summary>
    public string AmountText => Money.Format(Math.Round(Expense.ComputeAmount(_owner.Parameters), 2));

    /// <summary>Gets the computation detail, e.g. "120 km × 0.50 + 12.00".</summary>
    public string Detail => Expense switch
    {
        CarExpense c => T("Expense_CarDetail", c.Kilometers.ToString("0.##", CultureInfo.InvariantCulture), Money.FormatNumber(_owner.Parameters.RatePerKm))
                        + (c.Extras > 0 ? " + " + Money.FormatNumber(c.Extras) : ""),
        LeaderOvernightExpense o when _owner.Parameters.SectionReimbursesLeaders =>
            T("Expense_OvernightFlatDetail", o.Nights, Money.FormatNumber(o.EffectivePricePerNight(_owner.Parameters))) + " · " + SplitDescription,
        LeaderOvernightExpense o => T("Expense_OvernightDetail", o.Nights, Money.FormatNumber(o.EffectivePricePerNight(_owner.Parameters)))
                                    + (o.IsCapped(_owner.Parameters) ? " " + T("Expense_Capped", Money.FormatNumber(_owner.Parameters.MaxOvernightPerNight)) : ""),
        _ => SplitDescription,
    };

    /// <summary>Gets the description of who shares the expense (or that the section reimburses a leader expense).</summary>
    public string SplitDescription =>
        IsLeaderExpense && _owner.Parameters.SectionReimbursesLeaders ? T("Split_SectionReimburses")
        : Expense.GetSplitGroup(_owner.Parameters) == SplitGroup.Everyone ? T("Split_EveryoneLong")
        : T("Split_ParticipantsLong");

    /// <summary>Gets whether a warning must be shown (no payer selected).</summary>
    public bool HasWarning => Payer is null;

    /// <summary>Copies the new payer to the model and recomputes.</summary>
    /// <param name="value">The new payer, or null.</param>
    partial void OnPayerChanged(PersonItemViewModel? value)
    {
        if (_loading) return;
        Expense.PayerId = value?.Person.Id;
        Changed();
    }

    // Invalid input is ignored: the model keeps its last valid value until the text parses again.

    /// <summary>Copies the entered distance to the car expense.</summary>
    /// <param name="value">The entered text.</param>
    partial void OnKilometersChanged(string value) => Apply(() => { if (Expense is CarExpense c && Parse(value, out var v)) c.Kilometers = v; });

    /// <summary>Copies the entered extras to the car expense.</summary>
    /// <param name="value">The entered text.</param>
    partial void OnExtrasChanged(string value) => Apply(() => { if (Expense is CarExpense c && Parse(value, out var v)) c.Extras = v; });

    /// <summary>Copies the entered price per night to the overnight expense.</summary>
    /// <param name="value">The entered text.</param>
    partial void OnPricePerNightChanged(string value) => Apply(() => { if (Expense is LeaderOvernightExpense o && Parse(value, out var v)) o.PricePerNight = v; });

    /// <summary>Copies the entered number of nights to the overnight expense (non-negative integers only).</summary>
    /// <param name="value">The entered text.</param>
    partial void OnNightsChanged(string value) => Apply(() =>
    {
        if (Expense is LeaderOvernightExpense o && int.TryParse(value, out var n) && n >= 0) o.Nights = n;
    });

    /// <summary>Copies the entered amount to the expense, whatever its amount-based kind.</summary>
    /// <param name="value">The entered text.</param>
    partial void OnAmountChanged(string value) => Apply(() =>
    {
        if (!Parse(value, out var v)) return;
        switch (Expense)
        {
            case LeaderPublicTransportExpense t: t.Amount = v; break;
            case LeaderLiftExpense l: l.Amount = v; break;
            case GuideExpense g: g.Amount = v; break;
            case OtherExpense x: x.Amount = v; break;
        }
    });

    /// <summary>Copies the label to the matching property of the expense (place, route, guide name or label).</summary>
    /// <param name="value">The entered text.</param>
    partial void OnLabelChanged(string value) => Apply(() =>
    {
        switch (Expense)
        {
            case LeaderOvernightExpense o: o.Place = value; break;
            case LeaderPublicTransportExpense t: t.Route = value; break;
            case LeaderLiftExpense l: l.Place = value; break;
            case GuideExpense g: g.GuideName = value; break;
            case OtherExpense x: x.Label = value; break;
        }
    });

    /// <summary>Copies the selected split to the other expense.</summary>
    /// <param name="value">The selected index: 1 = everyone, anything else = participants.</param>
    partial void OnSplitIndexChanged(int value) => Apply(() =>
    {
        if (Expense is OtherExpense x) x.Split = value == 1 ? SplitGroup.Everyone : SplitGroup.Participants;
    });

    /// <summary>Applies a model update, then refreshes and recomputes (ignored during construction).</summary>
    /// <param name="update">The update to apply to the model.</param>
    private void Apply(Action update)
    {
        if (_loading) return;
        update();
        Changed();
    }

    /// <summary>Refreshes the derived texts and asks the owner to recompute the totals.</summary>
    private void Changed()
    {
        Refresh();
        _owner.Recalculate();
    }

    /// <summary>Recomputes the derived texts (after input, or a change of parameters or language).</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(SplitDescription));
        OnPropertyChanged(nameof(HasWarning));
        OnPropertyChanged(nameof(HasPricePerNight)); // the section mode may have changed with the parameters
    }

    /// <summary>Gets the translated name of an expense kind.</summary>
    /// <param name="kind">The expense kind.</param>
    /// <returns>The text of the "Kind_&lt;kind&gt;" resource.</returns>
    public static string KindName(ExpenseKind kind) => T("Kind_" + kind);

    /// <summary>Parses an amount entered by the user; negative values are rejected.</summary>
    /// <param name="text">The entered text.</param>
    /// <param name="value">The parsed amount.</param>
    /// <returns>true if the text is a valid, non-negative amount (empty counts as 0).</returns>
    private static bool Parse(string text, out decimal value) => Money.TryParse(text, out value) && value >= 0;

    /// <summary>Formats a number for an entry field; 0 gives an empty field so that the placeholder shows.</summary>
    /// <param name="value">The value to format.</param>
    /// <returns>The value with up to two decimals, or an empty string for 0.</returns>
    private static string Num(decimal value) => value == 0 ? "" : value.ToString("0.##", CultureInfo.InvariantCulture);
}
