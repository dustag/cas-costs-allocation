using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>A section as shown in the section list.</summary>
/// <param name="section">The section to summarise.</param>
/// <param name="isDefault">Whether it is the default section.</param>
public sealed class SectionSummary(Section section, bool isDefault)
{
    /// <summary>Gets the summarised section.</summary>
    public Section Section { get; } = section;

    /// <summary>Gets the section name.</summary>
    public string Name => Section.Name;

    /// <summary>Gets whether it is the default section.</summary>
    public bool IsDefault { get; } = isDefault;

    /// <summary>Gets the summary of the parameters (rate per km, overnight cap).</summary>
    public string Summary => T("Course_ParametersSummary", Money.FormatNumber(Section.Parameters.RatePerKm),
        Section.Parameters.MaxOvernightPerNight > 0 ? Money.FormatNumber(Section.Parameters.MaxOvernightPerNight) : T("Common_NoLimit"));
}

/// <summary>List of the user's sections.</summary>
/// <param name="sections">The section store.</param>
/// <param name="settings">The settings service, used to flag the default section.</param>
public partial class SectionsViewModel(SectionStore sections, SettingsService settings) : ObservableObject
{
    /// <summary>Gets the sections, sorted by name.</summary>
    public ObservableCollection<SectionSummary> Sections { get; } = [];

    /// <summary>Reloads the section list.</summary>
    /// <returns>A task that completes when the list is loaded.</returns>
    [RelayCommand]
    public async Task LoadAsync()
    {
        Sections.Clear();
        foreach (var s in await sections.GetAllAsync())
            Sections.Add(new SectionSummary(s, s.Id == settings.DefaultSectionId));
    }

    /// <summary>Opens the edit page for a new section.</summary>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private Task AddAsync() => Shell.Current.GoToAsync("section");

    /// <summary>Opens the edit page of a section.</summary>
    /// <param name="item">The section to open.</param>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private Task OpenAsync(SectionSummary item) => Shell.Current.GoToAsync($"section?id={item.Section.Id}");
}
