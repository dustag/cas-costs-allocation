using System.Text.Json.Serialization;

namespace FraisCAS.Core.Models;

public enum ExpenseKind
{
    Car,
    LeaderOvernight,
    LeaderPublicTransport,
    Guide,
    Other,
}

/// <summary>Personnes entre lesquelles un frais est réparti.</summary>
public enum SplitGroup
{
    /// <summary>Participants seulement (les chefs de course sont exonérés).</summary>
    Participants,
    /// <summary>Tout le monde, chefs compris.</summary>
    Everyone,
}

/// <summary>
/// Un frais de la course. Pour ajouter une nouvelle variante : dériver de cette classe,
/// l'enregistrer ci-dessous avec <see cref="JsonDerivedTypeAttribute"/> et ajouter
/// une valeur à <see cref="ExpenseKind"/>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CarExpense), "car")]
[JsonDerivedType(typeof(LeaderOvernightExpense), "leaderOvernight")]
[JsonDerivedType(typeof(LeaderPublicTransportExpense), "leaderPublicTransport")]
[JsonDerivedType(typeof(GuideExpense), "guide")]
[JsonDerivedType(typeof(OtherExpense), "other")]
public abstract class Expense
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Personne qui a avancé l'argent et doit être remboursée.</summary>
    public Guid? PayerId { get; set; }

    [JsonIgnore]
    public abstract ExpenseKind Kind { get; }

    /// <summary>Montant total en CHF, avant répartition.</summary>
    public abstract decimal ComputeAmount(CostParameters p);

    public abstract SplitGroup GetSplitGroup(CostParameters p);
}

/// <summary>Voiture d'une personne : km × indemnité kilométrique + frais annexes (parking, péage, tunnel).</summary>
public sealed class CarExpense : Expense
{
    public override ExpenseKind Kind => ExpenseKind.Car;

    public decimal Kilometers { get; set; }

    /// <summary>Parking, péage, tunnel… en CHF.</summary>
    public decimal Extras { get; set; }

    public override decimal ComputeAmount(CostParameters p) => Kilometers * p.RatePerKm + Extras;

    public override SplitGroup GetSplitGroup(CostParameters p) =>
        p.LeadersShareCarCosts ? SplitGroup.Everyone : SplitGroup.Participants;
}

/// <summary>Nuitée d'un chef de course (cabane, gîte), plafonnée par nuit (art. 8.4).</summary>
public sealed class LeaderOvernightExpense : Expense
{
    public override ExpenseKind Kind => ExpenseKind.LeaderOvernight;

    public int Nights { get; set; } = 1;
    public decimal PricePerNight { get; set; }
    public string? Place { get; set; }

    public bool IsCapped(CostParameters p) => p.MaxOvernightPerNight > 0 && PricePerNight > p.MaxOvernightPerNight;

    public decimal EffectivePricePerNight(CostParameters p) =>
        IsCapped(p) ? p.MaxOvernightPerNight : PricePerNight;

    public override decimal ComputeAmount(CostParameters p) => Math.Max(0, Nights) * EffectivePricePerNight(p);

    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Participants;
}

/// <summary>Transport public d'un chef de course, sur la base du demi-tarif (art. 8.3).</summary>
public sealed class LeaderPublicTransportExpense : Expense
{
    public override ExpenseKind Kind => ExpenseKind.LeaderPublicTransport;

    public decimal Amount { get; set; }
    public string? Route { get; set; }

    public override decimal ComputeAmount(CostParameters p) => Amount;

    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Participants;
}

public sealed class GuideExpense : Expense
{
    public override ExpenseKind Kind => ExpenseKind.Guide;

    public decimal Amount { get; set; }
    public string? GuideName { get; set; }

    public override decimal ComputeAmount(CostParameters p) => Amount;

    public override SplitGroup GetSplitGroup(CostParameters p) =>
        p.LeadersShareGuideCosts ? SplitGroup.Everyone : SplitGroup.Participants;
}

/// <summary>Frais libre (matériel, location, repas commun…), répartition au choix.</summary>
public sealed class OtherExpense : Expense
{
    public override ExpenseKind Kind => ExpenseKind.Other;

    public string Label { get; set; } = "";
    public decimal Amount { get; set; }
    public SplitGroup Split { get; set; } = SplitGroup.Participants;

    public override decimal ComputeAmount(CostParameters p) => Amount;

    public override SplitGroup GetSplitGroup(CostParameters p) => Split;
}
