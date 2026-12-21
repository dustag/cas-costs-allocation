using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Localized descriptions of the cost parameters of a section or course.</summary>
internal static class ParameterTexts
{
    /// <summary>Builds a one-line summary such as "0.50 CHF/km · leader overnight: max. 40.00 CHF/night".</summary>
    /// <param name="p">The cost parameters to describe.</param>
    /// <returns>The localized summary; the overnight part says "no cap" when no maximum is set.</returns>
    public static string Summary(CostParameters p) => p.MaxOvernightPerNight > 0
        ? T("Course_ParametersSummary", Money.FormatNumber(p.RatePerKm), Money.FormatNumber(p.MaxOvernightPerNight))
        // A dedicated sentence avoids "no cap CHF/night max." when the cap is 0.
        : T("Course_ParametersSummaryNoCap", Money.FormatNumber(p.RatePerKm));
}
