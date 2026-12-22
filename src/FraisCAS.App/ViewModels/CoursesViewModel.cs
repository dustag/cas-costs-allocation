using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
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

    /// <summary>Gets the date in long form in the current language (e.g. "21 décembre 2026").</summary>
    public string DateText => Course.Date.ToString("d MMMM yyyy", Instance.Culture);

    /// <summary>Gets the section name and the number of people.</summary>
    public string Subtitle => T("Courses_Subtitle", Course.SectionName, Course.People.Count);

    /// <summary>Gets the formatted total of the expenses.</summary>
    public string TotalText => Money.Format(SettlementCalculator.Compute(Course).Total);
}

/// <summary>List of saved courses, with creation, duplication and deletion.</summary>
/// <param name="courses">The course store.</param>
/// <param name="sections">The section store, used to apply the default section to new courses.</param>
public partial class CoursesViewModel(CourseStore courses, SectionStore sections) : ObservableObject
{
    /// <summary>Gets the courses, most recent first.</summary>
    public ObservableCollection<CourseSummary> Courses { get; } = [];

    /// <summary>Whether there is no saved course (shows the empty state).</summary>
    [ObservableProperty] private bool isEmpty;

    /// <summary>Reloads the course list from storage.</summary>
    /// <returns>A task that completes when the list is loaded.</returns>
    [RelayCommand]
    public async Task LoadAsync()
    {
        var all = await courses.GetAllAsync();
        Courses.Clear();
        foreach (var c in all) Courses.Add(new CourseSummary(c));
        IsEmpty = Courses.Count == 0;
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
            copy.Date = DateTime.Today;
            copy.CreatedAt = DateTime.Now;
            await courses.SaveAsync(copy);
            await Shell.Current.GoToAsync($"course?id={copy.Id}");
        }
        else if (choice == delete &&
                 await Dialogs.ConfirmAsync(T("Common_Delete"), T("Courses_DeleteConfirm", item.Title), T("Common_Delete")))
        {
            await courses.DeleteAsync(item.Course.Id);
            Courses.Remove(item);
            IsEmpty = Courses.Count == 0;
        }
    }
}
