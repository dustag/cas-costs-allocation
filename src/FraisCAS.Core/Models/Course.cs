namespace FraisCAS.Core.Models;

/// <summary>Une course / un cours, avec ses personnes et ses frais. Sauvegardé tel quel.</summary>
public sealed class Course
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public string? Notes { get; set; }

    public Guid? SectionId { get; set; }
    public string SectionName { get; set; } = "";

    /// <summary>Copie des paramètres de la section au moment du choix.</summary>
    public CostParameters Parameters { get; set; } = new();

    public List<Person> People { get; set; } = [];
    public List<Expense> Expenses { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public void ApplySection(Section section)
    {
        SectionId = section.Id;
        SectionName = section.Name;
        Parameters = section.Parameters.Clone();
    }
}
