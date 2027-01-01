using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Core.Sharing;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>A course as shown in the course list.</summary>
/// <param name="course">The course to summarise.</param>
public sealed class CourseSummary(Course course)
{
    /// <summary>Gets the summarised course.</summary>
    public Course Course { get; } = course;

    /// <summary>Gets the course title, or a placeholder if it has none.</summary>
    public string Title => string.IsNullOrWhiteSpace(Course.Title) ? T("Course_Untitled") : Course.Title;

    /// <summary>Gets the date or range of days in the current language (e.g. "19–21 décembre 2026").</summary>
    public string DateText => CourseTimeline.FormatDates(Course, Instance.Culture);

    /// <summary>Gets the section name and the number of people.</summary>
    public string Subtitle => T("Courses_Subtitle", Course.SectionName, Course.People.Count);

    /// <summary>Gets the sharing chip of a shared course ("Partagée", "Lecture seule"), or empty.</summary>
    public string SharedText => Course.Sharing switch
    {
        null => "",
        { Detached: true } => T("Courses_DetachedChip"),
        _ when !SyncService.CanEdit(Course) => T("Courses_ReaderChip"),
        _ => T("Courses_SharedChip"),
    };

    /// <summary>Gets whether the course is shared (shows <see cref="SharedText"/>).</summary>
    public bool IsShared => Course.Sharing is not null;

    /// <summary>Gets the formatted total of the expenses.</summary>
    public string TotalText => Money.Format(SettlementCalculator.Compute(Course).Total);
}

/// <summary>A group of the course list: the upcoming courses, or the archive.</summary>
/// <param name="title">The group header; empty for the upcoming courses, which have no header.</param>
/// <param name="items">The courses of the group, in display order.</param>
public sealed class CourseGroup(string title, IEnumerable<CourseSummary> items) : ObservableCollection<CourseSummary>(items)
{
    /// <summary>Gets the group header ("Archives"), empty for the upcoming courses.</summary>
    public string Title { get; } = title;

    /// <summary>Gets whether the group shows a header.</summary>
    public bool HasTitle => Title.Length > 0;
}

/// <summary>List of saved courses, with creation, duplication and deletion.</summary>
/// <param name="courses">The course store.</param>
/// <param name="sections">The section store, used to apply the default section to new courses.</param>
/// <param name="sync">The synchronisation of shared courses.</param>
public partial class CoursesViewModel(CourseStore courses, SectionStore sections, SyncService sync) : ObservableObject
{
    /// <summary>
    /// Gets the courses in two groups: the upcoming and current ones, the next first, then the archive (courses whose
    /// last day is past), the most recent first. Empty groups are left out.
    /// </summary>
    public ObservableCollection<CourseGroup> Courses { get; } = [];

    /// <summary>Whether there is no saved course (shows the empty state).</summary>
    [ObservableProperty] private bool isEmpty;

    /// <summary>Reloads the course list from storage.</summary>
    /// <returns>A task that completes when the list is loaded.</returns>
    [RelayCommand]
    public async Task LoadAsync()
    {
        var all = await courses.GetAllAsync();
        var today = DateTime.Today;
        // Upcoming: the closest date first. Archive: the most recent first, so in both groups the course nearest to
        // today comes first. Same-day courses keep the most recently changed first.
        var upcoming = all.Where(c => !CourseTimeline.IsArchived(c, today))
            .OrderBy(c => c.Date).ThenByDescending(c => c.UpdatedAt);
        var archive = all.Where(c => CourseTimeline.IsArchived(c, today))
            .OrderByDescending(c => c.Date).ThenByDescending(c => c.UpdatedAt);

        Courses.Clear();
        foreach (var group in new[] { new CourseGroup("", upcoming.Select(c => new CourseSummary(c))),
                     new CourseGroup(T("Courses_Archive"), archive.Select(c => new CourseSummary(c))) })
        {
            if (group.Count > 0) Courses.Add(group);
        }
        IsEmpty = Courses.Count == 0;

        // Changes made while offline are sent once the list shows again (back from a course, app reopened).
        _ = SendPendingAsync();
    }

    /// <summary>Sends the pending changes of shared courses in the background.</summary>
    /// <returns>A task that completes when every course was tried; errors are logged, never thrown.</returns>
    private async Task SendPendingAsync()
    {
        try
        {
            await sync.PushPendingAsync();
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // fire-and-forget: must not close the app
        }
    }

    /// <summary>Creates a course with the default section and opens it.</summary>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private async Task AddAsync()
    {
        var course = new Course { Title = "" };
        if (await sections.GetDefaultAsync() is { } section) course.ApplySection(section);
        await courses.SaveAsync(course);
        await Shell.Current.GoToAsync($"course?id={course.Id}");
    }

    /// <summary>Opens a course for editing.</summary>
    /// <param name="item">The course to open.</param>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private Task OpenAsync(CourseSummary item) => Shell.Current.GoToAsync($"course?id={item.Course.Id}");

    /// <summary>Shows the actions of a course: show settlement, duplicate or delete.</summary>
    /// <param name="item">The course concerned.</param>
    /// <returns>A task that completes when the chosen action is done.</returns>
    [RelayCommand]
    private async Task MoreAsync(CourseSummary item)
    {
        string settlement = T("Courses_ShowSettlement"), duplicate = T("Courses_Duplicate"), delete = T("Common_Delete");
        var choice = await Dialogs.ChooseAsync(item.Title, delete, settlement, duplicate);

        if (choice == settlement)
        {
            await Shell.Current.GoToAsync($"settlement?id={item.Course.Id}");
        }
        else if (choice == duplicate)
        {
            // Same group and same cars for a new outing; amounts are copied and can be edited.
            // A JSON round trip gives a deep copy (people and expenses included).
            var json = System.Text.Json.JsonSerializer.Serialize(item.Course);
            var copy = System.Text.Json.JsonSerializer.Deserialize<Course>(json)!;
            copy.Id = Guid.NewGuid();
            copy.Title = T("Courses_CopyOf", item.Title);
            // Same duration, starting today.
            copy.EndDate = copy.EndDate is null ? null : DateTime.Today.AddDays(item.Course.Days - 1);
            copy.Date = DateTime.Today;
            copy.CreatedAt = DateTime.Now;
            // The copy is a new course of this phone: it is shared again, with new codes, only if asked.
            SharedCourseMapper.Unshare(copy);
            // The meals and cafés of the previous outing do not belong to the new one.
            copy.SharedExpenses.Clear();
            await courses.SaveAsync(copy);
            await Shell.Current.GoToAsync($"course?id={copy.Id}");
        }
        else if (choice == delete &&
                 await Dialogs.ConfirmAsync(T("Common_Delete"), T("Courses_DeleteConfirm", item.Title), T("Common_Delete")))
        {
            await courses.DeleteAsync(item.Course.Id);
            // A course this phone put online also leaves the server (best effort, see SyncService.ForgetAsync).
            await sync.ForgetAsync(item.Course);
            if (Courses.FirstOrDefault(g => g.Contains(item)) is { } group)
            {
                group.Remove(item);
                if (group.Count == 0) Courses.Remove(group);
            }
            IsEmpty = Courses.Count == 0;
        }
    }
}
