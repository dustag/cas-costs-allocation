using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Localized descriptions of the cost parameters of a section or course.</summary>
internal static class ParameterTexts
{
    /// <summary>Builds a one-line summary such as "0.50 CHF/km · leader overnight: max. 40.00 CHF/night".</summary>
    /// <param name="p">The cost parameters to describe.</param>
    /// <returns>
    /// The localized summary; the overnight part says "no cap" when no maximum is set. When the section reimburses the
    /// leaders, the flat overnight rate and the contribution per day are given instead. The Casco is added when set.
    /// </returns>
    public static string Summary(CostParameters p)
    {
        var text = p.SectionReimbursesLeaders
            ? T("Course_ParametersSummarySection", Money.FormatNumber(p.RatePerKm), Money.FormatNumber(p.OvernightFlatRate),
                Money.FormatNumber(p.ContributionPerDay))
            : p.MaxOvernightPerNight > 0
            ? T("Course_ParametersSummary", Money.FormatNumber(p.RatePerKm), Money.FormatNumber(p.MaxOvernightPerNight))
            // A dedicated sentence avoids "no cap CHF/night max." when the cap is 0.
            : T("Course_ParametersSummaryNoCap", Money.FormatNumber(p.RatePerKm));
        return p.CascoPerPerson > 0 ? $"{text} · {T("Course_ParametersCasco", Money.FormatNumber(p.CascoPerPerson))}" : text;
    }

    /// <summary>
    /// Builds the "i.e. CHF x per participant" line. Participants coming by their own means owe a different
    /// (smaller) share, given separately.
    /// </summary>
    /// <param name="s">The computed settlement.</param>
    /// <param name="roundingStep">The section's rounding step, in CHF.</param>
    /// <returns>The localized text, or an empty string when there are no participants.</returns>
    public static string PerParticipant(Settlement s, decimal roundingStep)
    {
        if (s.ParticipantCount == 0) return "";
        // Participants of the same kind owe the same share; Max() just picks it (0 if there is none).
        decimal ShareOf(bool independent) => s.Balances
            .Where(b => !b.Person.IsLeader && b.Person.TravelsIndependently == independent)
            .Select(b => b.Share).DefaultIfEmpty(0).Max();
        string Format(decimal value) => Money.Format(Money.Round(value, roundingStep));

        if (s.IndependentCount == 0) return T("Course_PerParticipant", Format(ShareOf(false)));
        if (s.IndependentCount == s.ParticipantCount) return T("Course_PerOwnMeans", Format(ShareOf(true)));
        return T("Course_PerParticipantAndOwnMeans", Format(ShareOf(false)), Format(ShareOf(true)));
    }
}
