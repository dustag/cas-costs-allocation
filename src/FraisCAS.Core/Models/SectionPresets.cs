namespace FraisCAS.Core.Models;

/// <summary>
/// Sections built into the app, with the settings of their rules. They are added to the user's sections on first use
/// (and once on update), then the user can edit or delete them like any other section.
/// </summary>
public static class SectionPresets
{
    /// <summary>Version of the preset list; increase it when a preset is added so that existing installs get it.</summary>
    public const int Version = 2;

    /// <summary>Name of the Yverdon section, also used as the default section of a new install.</summary>
    public const string YverdonName = "Yverdon";

    /// <summary>Name of the Neuchâtel section.</summary>
    public const string NeuchatelName = "Neuchâtel";

    /// <summary>Name of the Diablerets-Morges section.</summary>
    public const string MorgesName = "Morges";

    /// <summary>
    /// Creates the built-in sections, each with a new identifier:
    /// <list type="bullet">
    /// <item>Yverdon (tour rules art. 8): the participants share the leaders' travel costs (8.3, car or half-fare
    /// public transport) and overnight stays (8.4, capped at the amount of the annual programme, not known here:
    /// no cap until the user sets it).</item>
    /// <item>Neuchâtel ("Règlement sur le défraiement des CdC" v1.2 and aide-mémoire): the section reimburses the
    /// leaders; CHF 0.50/km, contribution of CHF 5 per participant and day, Casco of CHF 1, overnight flat rate of
    /// CHF 70, at most CHF 350 per person and course.</item>
    /// <item>Morges (Diablerets-Morges participants' rules of 13.12.2023, art. 1.1.2): the participants share the
    /// leaders' travel costs equally, public or private transport, lifts, taxis, tolls and tunnels included, and
    /// participants coming by their own means still pay their part; CHF 0.70/km as set by the assembly. As decided
    /// by the section, leaders pay their own overnight stays (so none is entered as a leader expense) and pay their
    /// share of the guide.</item>
    /// </list>
    /// </summary>
    /// <returns>The built-in sections, Yverdon first.</returns>
    public static IReadOnlyList<Section> Create() =>
    [
        new Section
        {
            Name = YverdonName,
            Parameters = new CostParameters { RatePerKm = 0.50m, RoundingStep = 1m },
        },
        new Section
        {
            Name = NeuchatelName,
            Parameters = new CostParameters
            {
                RatePerKm = 0.50m,
                RoundingStep = 1m,
                SectionReimbursesLeaders = true,
                ContributionPerDay = 5m,
                CascoPerPerson = 1m,
                OvernightFlatRate = 70m,
                MaxOvernightPerPerson = 350m,
            },
        },
        new Section
        {
            Name = MorgesName,
            Parameters = new CostParameters
            {
                RatePerKm = 0.70m,
                RoundingStep = 1m,
                // Morges art. 1.1.2: the leaders' travel costs are borne by the participants in equal parts...
                LeadersShareCarCosts = false,
                // ...including those who travel by their own means.
                AutonomousShareLeadersCarCosts = true,
                // Section decision: leaders pay their share of the guide like everyone else.
                LeadersShareGuideCosts = true,
            },
        },
    ];
}
