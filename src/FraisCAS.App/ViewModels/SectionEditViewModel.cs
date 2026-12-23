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
/// <param name="share">The service used to send the exported section file.</param>
public partial class SectionEditViewModel(SectionStore sections, SettingsService settings, ShareService share) : ObservableObject, IQueryAttributable
{
    /// <summary>Rounding steps in CHF, in the same order as <see cref="RoundingOptions"/> (0 = no rounding).</summary>
    private static readonly decimal[] RoundingSteps = [0.05m, 0.10m, 0.50m, 1m, 0m];

    /// <summary>The section being edited.</summary>
    private Section _section = new();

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

    /// <summary>Whether the section already exists (enables deletion).</summary>
    [ObservableProperty] private bool isExisting;

    /// <summary>
    /// Receives the Shell navigation parameters: loads the section given by "id", or prepares a new
    /// section (default if it is the first one).
    /// </summary>
    /// <param name="query">The navigation query parameters.</param>
    /// <remarks>async void is required by the <see cref="IQueryAttributable"/> signature.</remarks>
    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("id", out var raw) && Guid.TryParse(raw?.ToString(), out var id)
            && await sections.GetAsync(id) is { } existing)
        {
            _section = existing;
            IsExisting = true;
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
        // Unknown step (e.g. edited by hand): fall back to the first option.
        RoundingIndex = Math.Max(0, Array.IndexOf(RoundingSteps, p.RoundingStep));
        if (IsExisting) IsDefault = settings.DefaultSectionId == _section.Id;
    }

    /// <summary>Validates the input, saves the section and goes back.</summary>
    /// <returns>A task that completes when the section is saved or an alert has been shown.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (await ReadFormAsync() is not { } parameters) return;

        _section.Name = Name.Trim();
        // A new parameters object: courses keep their own copy, so existing settlements are unaffected.
        _section.Parameters = parameters;
        await sections.SaveAsync(_section);
        if (IsDefault) settings.DefaultSectionId = _section.Id;

        await Shell.Current.GoToAsync("..");
    }

    /// <summary>
    /// Exports the section as shown on screen (saved or not) to a file, and opens the share sheet so that it can be
    /// sent to another user (WhatsApp, e-mail…), who imports it from the section list.
    /// </summary>
    /// <returns>A task that completes when the share sheet is closed or an alert has been shown.</returns>
    [RelayCommand]
    private async Task ExportAsync()
    {
        if (await ReadFormAsync() is not { } parameters) return;
        var exported = new Section { Name = Name.Trim(), Parameters = parameters };
        var path = Path.Combine(FileSystem.CacheDirectory, SectionExchange.FileName(exported.Name, T("Section_FilePrefix")));
        await File.WriteAllTextAsync(path, SectionExchange.Serialize(exported));
        await share.ShareFileAsync(path, T("Section_ExportTitle", exported.Name), "application/json");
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

    /// <summary>Deletes the section after confirmation and goes back.</summary>
    /// <returns>A task that completes when the section is deleted or the user cancelled.</returns>
    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (!await Dialogs.ConfirmAsync(T("Common_Delete"), T("Section_DeleteConfirm", _section.Name), T("Common_Delete")))
            return;
        await sections.DeleteAsync(_section.Id);
        await Shell.Current.GoToAsync("..");
    }
}
