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
    /// false (default, Yverdon art. 8.3): the leaders' transport share is split among the participants.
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

    /// <summary>
    /// Gets or sets the rounding step of amounts to transfer, in CHF (1 = to the franc, 0.05 = 5 centimes); 0 means no
    /// rounding. Amounts are rounded to the nearest step (half away from zero), never truncated.
    /// </summary>
    public decimal RoundingStep { get; set; } = 1m;

    /// <summary>
    /// Gets or sets whether the section, not the participants, reimburses the leaders' costs (e.g. Neuchâtel,
    /// "Règlement sur le défraiement des CdC" art. 6–9). When true: the leaders' own expenses (public transport, lifts,
    /// overnight stays) are claimed from the section; car costs are split per head among everyone travelling, leaders
    /// included; participants pay <see cref="ContributionPerDay"/> to the main leader, who deducts it (and the
    /// <see cref="CascoPerPerson"/> collected) from the claim.
    /// </summary>
    public bool SectionReimbursesLeaders { get; set; }

    /// <summary>Gets or sets the fixed contribution of each participant per day of a technical course, in CHF (Neuchâtel art. 9: 5).</summary>
    public decimal ContributionPerDay { get; set; } = 5m;

    /// <summary>
    /// Gets or sets the vehicle damage fund ("Casco") paid by every person who rides in the cars, in CHF; 0 means none
    /// (Neuchâtel aide-mémoire § 2.3: 1). Independent of <see cref="SectionReimbursesLeaders"/>.
    /// </summary>
    public decimal CascoPerPerson { get; set; }

    /// <summary>Gets or sets the flat rate reimbursed per leader overnight stay, in CHF (Neuchâtel art. 6.2a: 70).</summary>
    public decimal OvernightFlatRate { get; set; } = 70m;

    /// <summary>Gets or sets the maximum overnight reimbursement per leader and course, in CHF; 0 means no maximum (Neuchâtel art. 6.2c: 350).</summary>
    public decimal MaxOvernightPerPerson { get; set; } = 350m;

    /// <summary>Creates a shallow copy of these parameters (all members are value types).</summary>
    /// <returns>A new, independent <see cref="CostParameters"/> instance with the same values.</returns>
    public CostParameters Clone() => (CostParameters)MemberwiseClone();
}
