using FraisCAS.Core.Models;

namespace FraisCAS.Services;

/// <summary>Un fichier JSON par course dans le dossier de l'application.</summary>
public sealed class CourseStore
{
    private readonly string _dir = Path.Combine(FileSystem.AppDataDirectory, "courses");

    private string PathOf(Guid id) => Path.Combine(_dir, id.ToString("N") + ".json");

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

    public Task<Course?> GetAsync(Guid id) => JsonStorage.ReadAsync<Course>(PathOf(id));

    public Task SaveAsync(Course course)
    {
        course.UpdatedAt = DateTime.Now;
        return JsonStorage.WriteAsync(PathOf(course.Id), course);
    }

    public Task DeleteAsync(Guid id)
    {
        var path = PathOf(id);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}
