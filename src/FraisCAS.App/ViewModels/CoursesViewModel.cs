using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

public sealed class CourseSummary(Course course)
{
    public Course Course { get; } = course;
    public string Title => string.IsNullOrWhiteSpace(Course.Title) ? T("Course_Untitled") : Course.Title;
    public string DateText => Course.Date.ToString("d MMMM yyyy", Instance.Culture);
    public string Subtitle => T("Courses_Subtitle", Course.SectionName, Course.People.Count);
    public string TotalText => Money.Format(SettlementCalculator.Compute(Course).Total);
}

public partial class CoursesViewModel(CourseStore courses, SectionStore sections) : ObservableObject
{
    public ObservableCollection<CourseSummary> Courses { get; } = [];

    [ObservableProperty] private bool isEmpty;

    [RelayCommand]
    public async Task LoadAsync()
    {
        var all = await courses.GetAllAsync();
        Courses.Clear();
        foreach (var c in all) Courses.Add(new CourseSummary(c));
        IsEmpty = Courses.Count == 0;
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        var course = new Course { Title = "" };
        if (await sections.GetDefaultAsync() is { } section) course.ApplySection(section);
        await courses.SaveAsync(course);
        await Shell.Current.GoToAsync($"course?id={course.Id}");
    }

    [RelayCommand]
    private Task OpenAsync(CourseSummary item) => Shell.Current.GoToAsync($"course?id={item.Course.Id}");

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
            // Même groupe et mêmes voitures pour une nouvelle sortie ; les montants sont repris et peuvent être modifiés.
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
