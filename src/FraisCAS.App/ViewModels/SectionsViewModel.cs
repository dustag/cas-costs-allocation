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
    public string Summary => ParameterTexts.Summary(Section.Parameters);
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

    /// <summary>
    /// File types offered by the file picker. A file received through WhatsApp or e-mail is not always typed as JSON
    /// (often "application/octet-stream" on Android), so generic types are accepted too; the content is checked anyway.
    /// </summary>
    private static readonly FilePickerFileType SectionFileTypes = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = (string[])["application/json", "application/octet-stream", "text/plain"],
        [DevicePlatform.iOS] = (string[])["public.json", "public.data", "public.plain-text"],
        [DevicePlatform.MacCatalyst] = (string[])["public.json", "public.data", "public.plain-text"],
        [DevicePlatform.WinUI] = (string[])[SectionExchange.FileExtension],
    });

    /// <summary>
    /// Imports a section exported by another user. When a section with the same name exists, its parameters are
    /// replaced only after confirmation; it keeps its identifier, so courses linked to it and the default choice stay.
    /// </summary>
    /// <returns>A task that completes when the section is imported or the user cancelled.</returns>
    [RelayCommand]
    private async Task ImportAsync()
    {
        var file = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = T("Sections_Import"),
            FileTypes = SectionFileTypes,
        });
        if (file is null) return; // picker cancelled

        Section imported;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            imported = SectionExchange.Deserialize(await reader.ReadToEndAsync());
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            await Dialogs.AlertAsync(T("Sections_Import"), T("Sections_ImportInvalid", file.FileName));
            return;
        }

        if (await sections.FindByNameAsync(imported.Name) is { } existing)
        {
            if (!await Dialogs.ConfirmAsync(T("Sections_Import"), T("Sections_ImportReplace", existing.Name), T("Sections_ImportReplaceAccept")))
                return;
            // Courses keep their own copy of the parameters: replacing those of the section does not change them.
            existing.Parameters = imported.Parameters;
            await sections.SaveAsync(existing);
        }
        else
        {
            await sections.SaveAsync(imported);
        }

        await LoadAsync();
        await Dialogs.AlertAsync(T("Sections_Import"), T("Sections_Imported", imported.Name));
    }

    /// <summary>Opens the edit page of a section.</summary>
    /// <param name="item">The section to open.</param>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private Task OpenAsync(SectionSummary item) => Shell.Current.GoToAsync($"section?id={item.Section.Id}");
}
