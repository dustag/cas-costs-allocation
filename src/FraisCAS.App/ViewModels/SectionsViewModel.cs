using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

public sealed class SectionSummary(Section section, bool isDefault)
{
    public Section Section { get; } = section;
    public string Name => Section.Name;
    public bool IsDefault { get; } = isDefault;
    public string Summary => T("Course_ParametersSummary", Money.FormatNumber(Section.Parameters.RatePerKm),
        Section.Parameters.MaxOvernightPerNight > 0 ? Money.FormatNumber(Section.Parameters.MaxOvernightPerNight) : T("Common_NoLimit"));
}

public partial class SectionsViewModel(SectionStore sections, SettingsService settings) : ObservableObject
{
    public ObservableCollection<SectionSummary> Sections { get; } = [];

    [RelayCommand]
    public async Task LoadAsync()
    {
        Sections.Clear();
        foreach (var s in await sections.GetAllAsync())
            Sections.Add(new SectionSummary(s, s.Id == settings.DefaultSectionId));
    }

    [RelayCommand]
    private Task AddAsync() => Shell.Current.GoToAsync("section");

    [RelayCommand]
    private Task OpenAsync(SectionSummary item) => Shell.Current.GoToAsync($"section?id={item.Section.Id}");
}
