using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>
/// Carte d'édition d'un frais. Les champs affichés dépendent du type (IsCar, IsOvernight…).
/// Les montants sont saisis en texte pour accepter « 12.50 » comme « 12,50 ».
/// </summary>
public partial class ExpenseItemViewModel : ObservableObject
{
    private readonly CourseEditViewModel _owner;
    private bool _loading;

    public ExpenseItemViewModel(Expense expense, CourseEditViewModel owner)
    {
        Expense = expense;
        _owner = owner;
        _loading = true;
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

    public Expense Expense { get; }
    public ExpenseKind Kind => Expense.Kind;

    public bool IsCar => Kind == ExpenseKind.Car;
    public bool IsOvernight => Kind == ExpenseKind.LeaderOvernight;
    public bool HasAmount => Kind is ExpenseKind.LeaderPublicTransport or ExpenseKind.Guide or ExpenseKind.Other;
    public bool IsOther => Kind == ExpenseKind.Other;
    public bool IsLeaderExpense => Kind is ExpenseKind.LeaderOvernight or ExpenseKind.LeaderPublicTransport;

    /// <summary>Pour une voiture, le payeur (conducteur) est fixé par la case « voiture » de la personne.</summary>
    public bool CanChoosePayer => !IsCar;

    public string KindLabel => KindName(Kind);

    public string LabelPlaceholder => Kind switch
    {
        ExpenseKind.LeaderOvernight => T("Expense_PlacePlaceholder"),
        ExpenseKind.LeaderPublicTransport => T("Expense_RoutePlaceholder"),
        ExpenseKind.Guide => T("Expense_GuidePlaceholder"),
        _ => T("Expense_LabelPlaceholder"),
    };

    public string PayerLabel => IsLeaderExpense ? T("Expense_Leader") : T("Expense_PaidBy");

    /// <summary>Choix du payeur : les chefs pour leurs frais (art. 8.3/8.4), sinon tout le monde.</summary>
    public ObservableCollection<PersonItemViewModel> PayerCandidates => IsLeaderExpense ? _owner.Leaders : _owner.People;

    public string[] SplitOptions { get; } = [T("Split_Participants"), T("Split_Everyone")];

    [ObservableProperty] private PersonItemViewModel? payer;
    [ObservableProperty] private string kilometers = "";
    [ObservableProperty] private string extras = "";
    [ObservableProperty] private string nights = "";
    [ObservableProperty] private string pricePerNight = "";
    [ObservableProperty] private string amount = "";
    [ObservableProperty] private string label = "";
    [ObservableProperty] private int splitIndex;

    public string Title => IsCar
        ? T("Expense_CarOf", Payer?.Name ?? "?")
        : string.IsNullOrWhiteSpace(Label) ? KindLabel : $"{KindLabel} – {Label}";

    public string AmountText => Money.Format(Math.Round(Expense.ComputeAmount(_owner.Parameters), 2));

    /// <summary>Détail du calcul, ex. « 120 km × 0.50 + 12.00 ».</summary>
    public string Detail => Expense switch
    {
        CarExpense c => T("Expense_CarDetail", c.Kilometers.ToString("0.##", CultureInfo.InvariantCulture), Money.FormatNumber(_owner.Parameters.RatePerKm))
                        + (c.Extras > 0 ? " + " + Money.FormatNumber(c.Extras) : ""),
        LeaderOvernightExpense o => T("Expense_OvernightDetail", o.Nights, Money.FormatNumber(o.EffectivePricePerNight(_owner.Parameters)))
                                    + (o.IsCapped(_owner.Parameters) ? " " + T("Expense_Capped", Money.FormatNumber(_owner.Parameters.MaxOvernightPerNight)) : ""),
        _ => SplitDescription,
    };

    public string SplitDescription => Expense.GetSplitGroup(_owner.Parameters) == SplitGroup.Everyone
        ? T("Split_EveryoneLong")
        : T("Split_ParticipantsLong");

    public bool HasWarning => Payer is null;

    partial void OnPayerChanged(PersonItemViewModel? value)
    {
        if (_loading) return;
        Expense.PayerId = value?.Person.Id;
        Changed();
    }

    partial void OnKilometersChanged(string value) => Apply(() => { if (Expense is CarExpense c && Parse(value, out var v)) c.Kilometers = v; });
    partial void OnExtrasChanged(string value) => Apply(() => { if (Expense is CarExpense c && Parse(value, out var v)) c.Extras = v; });
    partial void OnPricePerNightChanged(string value) => Apply(() => { if (Expense is LeaderOvernightExpense o && Parse(value, out var v)) o.PricePerNight = v; });
    partial void OnNightsChanged(string value) => Apply(() =>
    {
        if (Expense is LeaderOvernightExpense o && int.TryParse(value, out var n) && n >= 0) o.Nights = n;
    });

    partial void OnAmountChanged(string value) => Apply(() =>
    {
        if (!Parse(value, out var v)) return;
        switch (Expense)
        {
            case LeaderPublicTransportExpense t: t.Amount = v; break;
            case GuideExpense g: g.Amount = v; break;
            case OtherExpense x: x.Amount = v; break;
        }
    });

    partial void OnLabelChanged(string value) => Apply(() =>
    {
        switch (Expense)
        {
            case LeaderOvernightExpense o: o.Place = value; break;
            case LeaderPublicTransportExpense t: t.Route = value; break;
            case GuideExpense g: g.GuideName = value; break;
            case OtherExpense x: x.Label = value; break;
        }
    });

    partial void OnSplitIndexChanged(int value) => Apply(() =>
    {
        if (Expense is OtherExpense x) x.Split = value == 1 ? SplitGroup.Everyone : SplitGroup.Participants;
    });

    private void Apply(Action update)
    {
        if (_loading) return;
        update();
        Changed();
    }

    private void Changed()
    {
        Refresh();
        _owner.Recalculate();
    }

    /// <summary>Recalcule les textes dérivés (après saisie, changement de paramètres ou de langue).</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(AmountText));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(SplitDescription));
        OnPropertyChanged(nameof(HasWarning));
    }

    public static string KindName(ExpenseKind kind) => T("Kind_" + kind);

    private static bool Parse(string text, out decimal value) => Money.TryParse(text, out value) && value >= 0;

    private static string Num(decimal value) => value == 0 ? "" : value.ToString("0.##", CultureInfo.InvariantCulture);
}
