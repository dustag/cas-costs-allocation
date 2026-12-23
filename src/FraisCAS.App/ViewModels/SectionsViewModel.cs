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
/// <param name="importer">The service that imports section files.</param>
/// <param name="share">The service used to send an exported section file.</param>
public partial class SectionsViewModel(SectionStore sections, SettingsService settings, SectionImporter importer, ShareService share) : ObservableObject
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
    /// Imports a section exported by another user, picked with the file picker. The list is reloaded by the page,
    /// which listens to <see cref="SectionImporter.Imported"/>.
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

        string json;
        try
        {
            await using var stream = await file.OpenReadAsync();
            json = SectionImporter.ReadSmallText(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.AlertAsync(T("Sections_Import"), T("Sections_ImportInvalid", file.FileName));
            return;
        }
        await importer.ImportAsync(json, file.FileName);
    }

    /// <summary>Opens the edit page of a section.</summary>
    /// <param name="item">The section to open.</param>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private Task OpenAsync(SectionSummary item) => Shell.Current.GoToAsync($"section?id={item.Section.Id}");

    /// <summary>Shows the actions of a section: export, duplicate or delete (same menu as the courses).</summary>
    /// <param name="item">The section concerned.</param>
    /// <returns>A task that completes when the chosen action is done.</returns>
    [RelayCommand]
    private async Task MoreAsync(SectionSummary item)
    {
        string export = T("Section_Export"), duplicate = T("Courses_Duplicate"), delete = T("Common_Delete");
        var choice = await Dialogs.ChooseAsync(item.Name, delete, export, duplicate);

        if (choice == export)
        {
            // Sends the saved section to another user (WhatsApp, e-mail…), who imports it from the section list.
            var path = Path.Combine(FileSystem.CacheDirectory, SectionExchange.FileName(item.Name, T("Section_FilePrefix")));
            await File.WriteAllTextAsync(path, SectionExchange.Serialize(item.Section));
            await share.ShareFileAsync(path, T("Section_ExportTitle", item.Name), "application/json");
        }
        else if (choice == duplicate)
        {
            // A variant of an existing section (e.g. another rate): the file round trip gives a deep copy with a new Id.
            var copy = SectionExchange.Deserialize(SectionExchange.Serialize(item.Section));
            copy.Name = T("Courses_CopyOf", item.Name);
            await sections.SaveAsync(copy);
            await Shell.Current.GoToAsync($"section?id={copy.Id}");
        }
        else if (choice == delete &&
                 await Dialogs.ConfirmAsync(T("Common_Delete"), T("Section_DeleteConfirm", item.Name), T("Common_Delete")))
        {
            // The store makes another section the default one when the default section is deleted.
            await sections.DeleteAsync(item.Section.Id);
            await LoadAsync();
        }
    }
}
