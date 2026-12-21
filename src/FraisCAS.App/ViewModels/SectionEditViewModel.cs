using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Paramètres de défraiement d'une section (selon son programme annuel).</summary>
public partial class SectionEditViewModel(SectionStore sections, SettingsService settings) : ObservableObject, IQueryAttributable
{
    private static readonly decimal[] RoundingSteps = [0.05m, 0.10m, 0.50m, 1m, 0m];

    private Section _section = new();

    public string[] RoundingOptions { get; } =
        [T("Rounding_005"), T("Rounding_010"), T("Rounding_050"), T("Rounding_1"), T("Rounding_None")];

    [ObservableProperty] private string name = "";
    [ObservableProperty] private string ratePerKm = "0.50";
    [ObservableProperty] private string maxOvernight = "";
    [ObservableProperty] private bool leadersShareCarCosts;
    [ObservableProperty] private bool leadersShareGuideCosts;
    [ObservableProperty] private int roundingIndex;
    [ObservableProperty] private bool isDefault;
    [ObservableProperty] private bool isExisting;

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
        RoundingIndex = Math.Max(0, Array.IndexOf(RoundingSteps, p.RoundingStep));
        if (IsExisting) IsDefault = settings.DefaultSectionId == _section.Id;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            await Dialogs.AlertAsync(T("Section_Title"), T("Section_NameRequired"));
            return;
        }
        if (!Money.TryParse(RatePerKm, out var rate) || rate < 0 || !Money.TryParse(MaxOvernight, out var max) || max < 0)
        {
            await Dialogs.AlertAsync(T("Section_Title"), T("Section_InvalidNumber"));
            return;
        }

        _section.Name = Name.Trim();
        _section.Parameters = new CostParameters
        {
            RatePerKm = rate,
            MaxOvernightPerNight = max,
            LeadersShareCarCosts = LeadersShareCarCosts,
            LeadersShareGuideCosts = LeadersShareGuideCosts,
            RoundingStep = RoundingSteps[Math.Clamp(RoundingIndex, 0, RoundingSteps.Length - 1)],
        };
        await sections.SaveAsync(_section);
        if (IsDefault) settings.DefaultSectionId = _section.Id;

        await Shell.Current.GoToAsync("..");
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (!await Dialogs.ConfirmAsync(T("Common_Delete"), T("Section_DeleteConfirm", _section.Name), T("Common_Delete")))
            return;
        await sections.DeleteAsync(_section.Id);
        await Shell.Current.GoToAsync("..");
    }
}
