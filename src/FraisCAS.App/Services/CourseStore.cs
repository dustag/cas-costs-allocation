using FraisCAS.Core.Models;

namespace FraisCAS.Services;

/// <summary>Stores one JSON file per course in the application data folder.</summary>
public sealed class CourseStore
{
    /// <summary>Folder containing the course files.</summary>
    private readonly string _dir = Path.Combine(FileSystem.AppDataDirectory, "courses");

    /// <summary>Gets the file path of a course.</summary>
    /// <param name="id">The course identifier.</param>
    /// <returns>The full path of the course JSON file.</returns>
    private string PathOf(Guid id) => Path.Combine(_dir, id.ToString("N") + ".json");

    /// <summary>Loads all saved courses; unreadable files are skipped.</summary>
    /// <returns>The courses, most recent date first, then most recently updated first.</returns>
    public async Task<IReadOnlyList<Course>> GetAllAsync()
    {
        if (!Directory.Exists(_dir)) return [];
        var list = new List<Course>();
        foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
        {
            var course = await JsonStorage.ReadAsync<Course>(file);
            if (course is not null) list.Add(course);
        }
        return list.OrderByDescending(c => c.Date).ThenByDescending(c => c.UpdatedAt).ToList();
    }

    /// <summary>Loads one course.</summary>
    /// <param name="id">The course identifier.</param>
    /// <returns>The course, or null if it does not exist or cannot be read.</returns>
    public Task<Course?> GetAsync(Guid id) => JsonStorage.ReadAsync<Course>(PathOf(id));

    /// <summary>Saves a course and updates its <see cref="Course.UpdatedAt"/> timestamp.</summary>
    /// <param name="course">The course to save.</param>
    /// <returns>A task that completes when the file has been written.</returns>
    public Task SaveAsync(Course course)
    {
        course.UpdatedAt = DateTime.Now;
        return JsonStorage.WriteAsync(PathOf(course.Id), course);
    }

    /// <summary>Deletes a course file if it exists.</summary>
    /// <param name="id">The course identifier.</param>
    /// <returns>A completed task.</returns>
    public Task DeleteAsync(Guid id)
    {
        var path = PathOf(id);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}
