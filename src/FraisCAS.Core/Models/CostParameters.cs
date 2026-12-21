namespace FraisCAS.Core.Models;

/// <summary>
/// Expense reimbursement parameters of a section (annual tour programme).
/// A copy is kept in every course so that editing the section does not
/// change settlements that have already been made.
/// </summary>
public sealed class CostParameters
{
    /// <summary>Gets or sets the mileage allowance for cars, in CHF per km.</summary>
    public decimal RatePerKm { get; set; } = 0.50m;

    /// <summary>Gets or sets the cap on leaders' overnight costs, in CHF per night. 0 means no cap.</summary>
    public decimal MaxOvernightPerNight { get; set; }

    /// <summary>
    /// Gets or sets whether leaders pay their share of car costs.
    /// false (default, art. 8.3): the leaders' transport share is split among the participants.
    /// true: leaders also pay their share of car costs.
    /// </summary>
    public bool LeadersShareCarCosts { get; set; }

    /// <summary>Gets or sets whether leaders also pay their share of guide costs.</summary>
    public bool LeadersShareGuideCosts { get; set; }

    /// <summary>
    /// Gets or sets whether autonomous participants (going to the start by their own means) pay their part of the
    /// leaders' share of car costs. true (default, usage of many sections): they only pay that part.
    /// false: they pay no car costs at all, and the leaders' share is split among the travelling participants.
    /// </summary>
    public bool AutonomousShareLeadersCarCosts { get; set; } = true;

    /// <summary>Gets or sets the rounding step of amounts to transfer, in CHF (0.05 = 5 centimes). 0 means no rounding.</summary>
    public decimal RoundingStep { get; set; } = 0.05m;

    /// <summary>Creates a shallow copy of these parameters (all members are value types).</summary>
    /// <returns>A new, independent <see cref="CostParameters"/> instance with the same values.</returns>
    public CostParameters Clone() => (CostParameters)MemberwiseClone();
}
