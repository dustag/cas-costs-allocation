using System.Text.Json.Serialization;

namespace FraisCAS.Core.Models;

/// <summary>Kind of expense, used by the UI to pick labels and editors.</summary>
public enum ExpenseKind
{
    /// <summary>Use of a private car (mileage allowance plus extras).</summary>
    Car,
    /// <summary>Overnight stay of a leader.</summary>
    LeaderOvernight,
    /// <summary>Public transport of a leader (half-fare basis).</summary>
    LeaderPublicTransport,
    /// <summary>Mountain guide fees.</summary>
    Guide,
    /// <summary>Any other free-form expense.</summary>
    Other,
    /// <summary>Ski lifts / cable cars of a leader (half-fare basis).</summary>
    LeaderLift,
    /// <summary>Participants' contribution per day, computed (never entered) when the section reimburses the leaders.</summary>
    Contribution,
    /// <summary>Vehicle damage fund ("Casco"), computed (never entered) when the section reimburses the leaders.</summary>
    Casco,
}

/// <summary>People among whom an expense is split.</summary>
public enum SplitGroup
{
    /// <summary>Participants only (leaders are exempt).</summary>
    Participants,
    /// <summary>Everyone, leaders included.</summary>
    Everyone,
}

/// <summary>
/// An expense of the course. To add a new variant: derive from this class,
/// register it below with <see cref="JsonDerivedTypeAttribute"/> and add
/// a value to <see cref="ExpenseKind"/>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CarExpense), "car")]
[JsonDerivedType(typeof(LeaderOvernightExpense), "leaderOvernight")]
[JsonDerivedType(typeof(LeaderPublicTransportExpense), "leaderPublicTransport")]
[JsonDerivedType(typeof(GuideExpense), "guide")]
[JsonDerivedType(typeof(OtherExpense), "other")]
[JsonDerivedType(typeof(LeaderLiftExpense), "leaderLift")]
public abstract class Expense
{
    /// <summary>Gets or sets the unique identifier of the expense.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the number of the expense in a shared course (unique within the course only), or null.</summary>
    public int? ShareId { get; set; }

    /// <summary>Gets or sets the person who advanced the money and must be reimbursed.</summary>
    public Guid? PayerId { get; set; }

    /// <summary>Gets the kind of expense. Not serialized: the JSON type discriminator already carries it.</summary>
    [JsonIgnore]
    public abstract ExpenseKind Kind { get; }

    /// <summary>Computes the total amount in CHF, before splitting.</summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns>The total amount of the expense in CHF.</returns>
    public abstract decimal ComputeAmount(CostParameters p);

    /// <summary>Determines among whom the expense is split.</summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns>The group of people who share the expense.</returns>
    public abstract SplitGroup GetSplitGroup(CostParameters p);
}

/// <summary>A person's car: km × mileage allowance + extras (parking, toll, tunnel).</summary>
public sealed class CarExpense : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.Car;

    /// <summary>Gets or sets the distance driven, in km.</summary>
    public decimal Kilometers { get; set; }

    /// <summary>Gets or sets parking, toll, tunnel… costs in CHF.</summary>
    public decimal Extras { get; set; }

    /// <summary>Computes km × rate per km + extras.</summary>
    /// <param name="p">The cost parameters of the course (provides the rate per km).</param>
    /// <returns>The total car cost in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => Kilometers * p.RatePerKm + Extras;

    /// <summary>
    /// Car costs are borne by participants only (Yverdon art. 8.3), unless the section
    /// decided that leaders share them too.
    /// </summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns><see cref="SplitGroup.Everyone"/> if leaders share car costs, otherwise <see cref="SplitGroup.Participants"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) =>
        p.LeadersShareCarCosts ? SplitGroup.Everyone : SplitGroup.Participants;
}

/// <summary>A leader's overnight stay (hut, lodge), capped per night (Yverdon art. 8.4).</summary>
public sealed class LeaderOvernightExpense : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.LeaderOvernight;

    /// <summary>Gets or sets the number of nights.</summary>
    public int Nights { get; set; } = 1;

    /// <summary>Gets or sets the actual price per night, in CHF.</summary>
    public decimal PricePerNight { get; set; }

    /// <summary>Gets or sets the place of the stay (hut name, etc.).</summary>
    public string? Place { get; set; }

    /// <summary>Tells whether the price per night exceeds the section cap (Yverdon art. 8.4).</summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns>true if a cap is set and the price per night is above it; always false with a flat rate.</returns>
    public bool IsCapped(CostParameters p) =>
        !p.SectionReimbursesLeaders && p.MaxOvernightPerNight > 0 && PricePerNight > p.MaxOvernightPerNight;

    /// <summary>
    /// Gets the price per night actually reimbursed: the section's flat rate when the section reimburses the
    /// leaders (Neuchâtel art. 6.2a), otherwise the actual price limited to the cap (Yverdon art. 8.4).
    /// </summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns>The reimbursed price per night in CHF.</returns>
    public decimal EffectivePricePerNight(CostParameters p) =>
        p.SectionReimbursesLeaders ? p.OvernightFlatRate
        : IsCapped(p) ? p.MaxOvernightPerNight : PricePerNight;

    /// <summary>Computes nights × capped price per night (a negative number of nights counts as 0).</summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns>The reimbursed overnight cost in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => Math.Max(0, Nights) * EffectivePricePerNight(p);

    /// <summary>Leaders' overnight costs are always borne by participants (Yverdon art. 8.4).</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>Always <see cref="SplitGroup.Participants"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Participants;
}

/// <summary>A leader's public transport, on a half-fare basis (Yverdon art. 8.3).</summary>
public sealed class LeaderPublicTransportExpense : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.LeaderPublicTransport;

    /// <summary>Gets or sets the half-fare ticket amount, in CHF.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the route description (e.g. "Yverdon – Zermatt").</summary>
    public string? Route { get; set; }

    /// <summary>Returns the entered amount.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The ticket amount in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => Amount;

    /// <summary>Leaders' transport is always borne by participants (Yverdon art. 8.3).</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>Always <see cref="SplitGroup.Participants"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Participants;
}

/// <summary>Mountain guide fees.</summary>
public sealed class GuideExpense : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.Guide;

    /// <summary>Gets or sets the guide fee, in CHF.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the guide's name.</summary>
    public string? GuideName { get; set; }

    /// <summary>Returns the entered amount.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The guide fee in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => Amount;

    /// <summary>Guide fees are borne by participants, unless the section decided that leaders share them too.</summary>
    /// <param name="p">The cost parameters of the course.</param>
    /// <returns><see cref="SplitGroup.Everyone"/> if leaders share guide costs, otherwise <see cref="SplitGroup.Participants"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) =>
        p.LeadersShareGuideCosts ? SplitGroup.Everyone : SplitGroup.Participants;
}

/// <summary>Free-form expense (equipment, rental, shared meal…), with a selectable split.</summary>
public sealed class OtherExpense : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.Other;

    /// <summary>Gets or sets the label describing the expense.</summary>
    public string Label { get; set; } = "";

    /// <summary>Gets or sets the amount, in CHF.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the group among whom the expense is split.</summary>
    public SplitGroup Split { get; set; } = SplitGroup.Participants;

    /// <summary>Returns the entered amount.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The amount in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => Amount;

    /// <summary>Returns the split chosen by the user.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The value of <see cref="Split"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) => Split;
}

/// <summary>A leader's ski lift or cable car tickets, on a half-fare basis (Neuchâtel art. 6.1).</summary>
public sealed class LeaderLiftExpense : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.LeaderLift;

    /// <summary>Gets or sets the half-fare ticket amount, in CHF.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the lift or route description.</summary>
    public string? Place { get; set; }

    /// <summary>Returns the entered amount.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The ticket amount in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => Amount;

    /// <summary>Like the leaders' transport, borne by the participants (Yverdon art. 8.3) unless the section reimburses it.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>Always <see cref="SplitGroup.Participants"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Participants;
}

/// <summary>
/// Participants' fixed contribution per day of a technical course, paid to the main leader (Neuchâtel art. 9).
/// Built by the settlement calculator, never stored in a course.
/// </summary>
/// <param name="perDay">The contribution per participant and day, in CHF.</param>
/// <param name="days">The number of days of the course.</param>
/// <param name="participants">The number of participants who owe it.</param>
public sealed class ContributionExpense(decimal perDay, int days, int participants) : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.Contribution;

    /// <summary>Gets the contribution per participant and day, in CHF.</summary>
    public decimal PerDay { get; } = perDay;

    /// <summary>Gets the number of days of the course.</summary>
    public int Days { get; } = days;

    /// <summary>Gets the number of participants who owe the contribution.</summary>
    public int Participants { get; } = participants;

    /// <summary>Computes contribution × days × participants.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The total contribution in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => PerDay * Days * Participants;

    /// <summary>Only participants owe the contribution.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>Always <see cref="SplitGroup.Participants"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Participants;
}

/// <summary>
/// Vehicle damage fund ("Casco") paid by every person who rode in the cars, leaders included, collected by the main
/// leader for the section (Neuchâtel aide-mémoire § 2.3). Built by the settlement calculator, never stored in a course.
/// </summary>
/// <param name="perPerson">The amount per person, in CHF.</param>
/// <param name="people">The number of people who pay it.</param>
public sealed class CascoExpense(decimal perPerson, int people) : Expense
{
    /// <inheritdoc />
    public override ExpenseKind Kind => ExpenseKind.Casco;

    /// <summary>Gets the amount per person, in CHF.</summary>
    public decimal PerPerson { get; } = perPerson;

    /// <summary>Gets the number of people who pay it.</summary>
    public int People { get; } = people;

    /// <summary>Computes amount per person × people.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>The total Casco in CHF.</returns>
    public override decimal ComputeAmount(CostParameters p) => PerPerson * People;

    /// <summary>Everyone who rode in the cars pays it, leaders included.</summary>
    /// <param name="p">The cost parameters of the course (unused).</param>
    /// <returns>Always <see cref="SplitGroup.Everyone"/>.</returns>
    public override SplitGroup GetSplitGroup(CostParameters p) => SplitGroup.Everyone;
}
