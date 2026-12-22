namespace FraisCAS.Core.Models;

/// <summary>
/// Sections built into the app, with the settings of their rules. They are added to the user's sections on first use
/// (and once on update), then the user can edit or delete them like any other section.
/// </summary>
public static class SectionPresets
{
    /// <summary>Version of the preset list; increase it when a preset is added so that existing installs get it.</summary>
    public const int Version = 1;

    /// <summary>Name of the Yverdon section, also used as the default section of a new install.</summary>
    public const string YverdonName = "Yverdon";

    /// <summary>Name of the Neuchâtel section.</summary>
    public const string NeuchatelName = "Neuchâtel";

    /// <summary>
    /// Creates the built-in sections, each with a new identifier:
    /// <list type="bullet">
    /// <item>Yverdon (tour rules art. 8): the participants share the leaders' travel costs (8.3, car or half-fare
    /// public transport) and overnight stays (8.4, capped at the amount of the annual programme, not known here:
    /// no cap until the user sets it).</item>
    /// <item>Neuchâtel ("Règlement sur le défraiement des CdC" v1.2 and aide-mémoire): the section reimburses the
    /// leaders; CHF 0.50/km, contribution of CHF 5 per participant and day, Casco of CHF 1, overnight flat rate of
    /// CHF 70, at most CHF 350 per person and course.</item>
    /// </list>
    /// </summary>
    /// <returns>The built-in sections, Yverdon first.</returns>
    public static IReadOnlyList<Section> Create() =>
    [
        new Section
        {
            Name = YverdonName,
            Parameters = new CostParameters { RatePerKm = 0.50m, RoundingStep = 0.05m },
        },
        new Section
        {
            Name = NeuchatelName,
            Parameters = new CostParameters
            {
                RatePerKm = 0.50m,
                RoundingStep = 0.05m,
                SectionReimbursesLeaders = true,
                ContributionPerDay = 5m,
                CascoPerPerson = 1m,
                OvernightFlatRate = 70m,
                MaxOvernightPerPerson = 350m,
            },
        },
    ];
}
