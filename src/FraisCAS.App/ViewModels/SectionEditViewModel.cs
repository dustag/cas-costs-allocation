using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Expense parameters of a section (according to its annual programme).</summary>
/// <param name="sections">The section store.</param>
/// <param name="settings">The settings service, used for the default section.</param>
public partial class SectionEditViewModel(SectionStore sections, SettingsService settings) : ObservableObject, IQueryAttributable
{
    /// <summary>Rounding steps in CHF, in the same order as <see cref="RoundingOptions"/> (0 = no rounding).</summary>
    private static readonly decimal[] RoundingSteps = [0.05m, 0.10m, 0.50m, 1m, 0m];

    /// <summary>The section being edited.</summary>
    private Section _section = new();

    /// <summary>The form as it was loaded or last saved (see <see cref="Snapshot"/>), to detect unsaved changes.</summary>
    private string _savedForm = "";

    /// <summary>Gets the translated rounding choices, matching <see cref="RoundingSteps"/>.</summary>
    public string[] RoundingOptions { get; } =
        [T("Rounding_005"), T("Rounding_010"), T("Rounding_050"), T("Rounding_1"), T("Rounding_None")];

    /// <summary>Section name.</summary>
    [ObservableProperty] private string name = "";

    /// <summary>Mileage allowance in CHF/km, as entered.</summary>
    [ObservableProperty] private string ratePerKm = "0.50";

    /// <summary>Overnight cap in CHF per night, as entered (empty = no cap).</summary>
    [ObservableProperty] private string maxOvernight = "";

    /// <summary>Whether leaders pay their share of car costs.</summary>
    [ObservableProperty] private bool leadersShareCarCosts;

    /// <summary>Whether leaders pay their share of guide costs.</summary>
    [ObservableProperty] private bool leadersShareGuideCosts;

    /// <summary>Whether autonomous participants pay their part of the leaders' share of car costs.</summary>
    [ObservableProperty] private bool autonomousShareLeadersCarCosts;

    /// <summary>Whether the section reimburses the leaders' costs (e.g. Neuchâtel).</summary>
    [ObservableProperty] private bool sectionReimbursesLeaders;

    /// <summary>Participants' contribution per day of a technical course, in CHF, as entered.</summary>
    [ObservableProperty] private string contributionPerDay = "";

    /// <summary>Casco per person riding in the cars, in CHF, as entered.</summary>
    [ObservableProperty] private string cascoPerPerson = "";

    /// <summary>Flat rate per leader overnight stay, in CHF, as entered.</summary>
    [ObservableProperty] private string overnightFlatRate = "";

    /// <summary>Maximum overnight reimbursement per leader and course, in CHF, as entered (empty = no maximum).</summary>
    [ObservableProperty] private string maxOvernightPerPerson = "";

    /// <summary>Index of the selected rounding step in <see cref="RoundingSteps"/>.</summary>
    [ObservableProperty] private int roundingIndex;

    /// <summary>Whether this section is the default one for new courses.</summary>
    [ObservableProperty] private bool isDefault;

    /// <summary>
    /// Receives the Shell navigation parameters: loads the section given by "id", or prepares a new
    /// section (default if it is the first one).
    /// </summary>
    /// <param name="query">The navigation query parameters.</param>
    /// <remarks>async void is required by the <see cref="IQueryAttributable"/> signature.</remarks>
    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var isExisting = false;
        if (query.TryGetValue("id", out var raw) && Guid.TryParse(raw?.ToString(), out var id)
            && await sections.GetAsync(id) is { } existing)
        {
            _section = existing;
            isExisting = true;
        }
        else
        {
            _section = new Section();
            IsDefault = (await sections.GetAllAsync()).Count == 0;
        }

        var p = _section.Parameters;
        Name = _section.Name;
        RatePerKm = p.RatePerKm.ToString("0.00", CultureInfo.InvariantCulture);
        MaxOvernight = p.MaxOvernightPerNight > 0 ? p.MaxOvernightPerNight.ToString("0.##", CultureInfo.InvariantCulture) : "";
        LeadersShareCarCosts = p.LeadersShareCarCosts;
        LeadersShareGuideCosts = p.LeadersShareGuideCosts;
        AutonomousShareLeadersCarCosts = p.AutonomousShareLeadersCarCosts;
        SectionReimbursesLeaders = p.SectionReimbursesLeaders;
        ContributionPerDay = Amount(p.ContributionPerDay);
        CascoPerPerson = p.CascoPerPerson > 0 ? Amount(p.CascoPerPerson) : "";
        OvernightFlatRate = Amount(p.OvernightFlatRate);
        MaxOvernightPerPerson = p.MaxOvernightPerPerson > 0 ? Amount(p.MaxOvernightPerPerson) : "";
        // Unknown step (e.g. edited by hand): fall back to the default step, to the franc.
        var index = Array.IndexOf(RoundingSteps, p.RoundingStep);
        RoundingIndex = index >= 0 ? index : Array.IndexOf(RoundingSteps, new CostParameters().RoundingStep);
        if (isExisting) IsDefault = settings.DefaultSectionId == _section.Id;
        _savedForm = Snapshot();
    }

    /// <summary>Gets whether the form differs from the section as loaded or last saved.</summary>
    public bool HasChanges => Snapshot() != _savedForm;

    /// <summary>Captures every field of the form in one string, to compare the form with its saved state.</summary>
    /// <returns>The values of all the fields, separated by a control character that cannot be typed.</returns>
    private string Snapshot() => string.Join('\u001f', Name, RatePerKm, MaxOvernight, LeadersShareCarCosts, LeadersShareGuideCosts,
        AutonomousShareLeadersCarCosts, SectionReimbursesLeaders, ContributionPerDay, CascoPerPerson, OvernightFlatRate,
        MaxOvernightPerPerson, RoundingIndex, IsDefault);

    /// <summary>Validates the input, saves the section and goes back.</summary>
    /// <returns>A task that completes when the section is saved or an alert has been shown.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (await SaveChangesAsync())
            await Shell.Current.GoToAsync("..");
    }

    /// <summary>Validates the input and saves the section, without leaving the page.</summary>
    /// <returns>true if the section was saved; false if the input is invalid (an alert has been shown).</returns>
    public async Task<bool> SaveChangesAsync()
    {
        if (await ReadFormAsync() is not { } parameters) return false;

        _section.Name = Name.Trim();
        // A new parameters object: courses keep their own copy, so existing settlements are unaffected.
        _section.Parameters = parameters;
        await sections.SaveAsync(_section);
        if (IsDefault) settings.DefaultSectionId = _section.Id;
        _savedForm = Snapshot();
        return true;
    }

    /// <summary>Validates the form and builds the parameters it describes; shows an alert when the input is invalid.</summary>
    /// <returns>The parameters, or null when the name is missing or a number is invalid.</returns>
    private async Task<CostParameters?> ReadFormAsync()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            await Dialogs.AlertAsync(T("Section_Title"), T("Section_NameRequired"));
            return null;
        }
        if (!Money.TryParse(RatePerKm, out var rate) || rate < 0 || !Money.TryParse(MaxOvernight, out var max) || max < 0
            || !Money.TryParse(ContributionPerDay, out var contribution) || contribution < 0
            || !Money.TryParse(CascoPerPerson, out var casco) || casco < 0
            || !Money.TryParse(OvernightFlatRate, out var flatRate) || flatRate < 0
            || !Money.TryParse(MaxOvernightPerPerson, out var maxPerPerson) || maxPerPerson < 0)
        {
            await Dialogs.AlertAsync(T("Section_Title"), T("Section_InvalidNumber"));
            return null;
        }

        return new CostParameters
        {
            RatePerKm = rate,
            MaxOvernightPerNight = max,
            LeadersShareCarCosts = LeadersShareCarCosts,
            LeadersShareGuideCosts = LeadersShareGuideCosts,
            AutonomousShareLeadersCarCosts = AutonomousShareLeadersCarCosts,
            RoundingStep = RoundingSteps[Math.Clamp(RoundingIndex, 0, RoundingSteps.Length - 1)],
            SectionReimbursesLeaders = SectionReimbursesLeaders,
            ContributionPerDay = contribution,
            CascoPerPerson = casco,
            OvernightFlatRate = flatRate,
            MaxOvernightPerPerson = maxPerPerson,
        };
    }

    /// <summary>Formats an amount for an entry field ("5", "0.5", "70").</summary>
    /// <param name="value">The amount in CHF.</param>
    /// <returns>The amount with up to two decimals, invariant culture.</returns>
    private static string Amount(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
