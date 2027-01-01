using System.Text.Json.Serialization;

namespace FraisCAS.Core.Models;

/// <summary>A tour or course, with its people and its expenses. Persisted as is.</summary>
public sealed class Course : IJsonOnDeserialized
{
    /// <summary>Gets or sets the unique identifier of the course.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the title of the course.</summary>
    public string Title { get; set; } = "";

    /// <summary>Gets or sets the date of the course (its first day).</summary>
    public DateTime Date { get; set; } = DateTime.Today;

    /// <summary>Gets or sets the last day of a course over several days; null for a one-day course.</summary>
    public DateTime? EndDate { get; set; }

    /// <summary>Gets or sets optional free-text notes.</summary>
    public string? Notes { get; set; }

    /// <summary>Gets or sets the identifier of the section the parameters were taken from, if any.</summary>
    public Guid? SectionId { get; set; }

    /// <summary>Gets or sets the name of the section, kept for display even if the section is deleted.</summary>
    public string SectionName { get; set; } = "";

    /// <summary>Gets or sets a copy of the section parameters taken when the section was chosen.</summary>
    public CostParameters Parameters { get; set; } = new();

    /// <summary>
    /// Gets the number of days of the course, from <see cref="Date"/> to <see cref="EndDate"/> included (1 without an
    /// end date, or with an end date that is not after the start). Used for the participants' contribution per day.
    /// </summary>
    [JsonIgnore]
    public int Days => (LastDay - Date.Date).Days + 1;

    /// <summary>Gets the last day of the course: the end date, or the start date for a one-day course.</summary>
    /// <remarks>An end date before the start date (edited by hand) counts as a one-day course.</remarks>
    [JsonIgnore]
    public DateTime LastDay => EndDate is { } end && end.Date > Date.Date ? end.Date : Date.Date;

    /// <summary>
    /// Number of days stored by versions up to 0.4.1, which had a number of days instead of an end date. Only read:
    /// <see cref="OnDeserialized"/> turns it into <see cref="EndDate"/>, and it is never written back.
    /// </summary>
    [JsonInclude, JsonPropertyName("Days"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private int? LegacyDays { get; set; }

    /// <summary>
    /// Gets or sets whether participants owe the contribution per day, when the section reimburses the leaders.
    /// Neuchâtel art. 9 only levies it on technical courses (mountaineering, ski touring, climbing, ice, T5–T6 hiking).
    /// </summary>
    public bool ParticipantContribution { get; set; } = true;

    /// <summary>
    /// Gets or sets whether all payments go through the main leader (first leader of the course): everyone who owes
    /// money pays the main leader, who then pays back everyone who advanced money. Simpler to follow than direct
    /// transfers between participants, at the cost of more transfers. Ignored when the course has no leader.
    /// </summary>
    public bool PaymentsThroughLeader { get; set; }

    /// <summary>Gets or sets the participants and leaders of the course.</summary>
    public List<Person> People { get; set; } = [];

    /// <summary>Gets or sets the expenses of the course.</summary>
    public List<Expense> Expenses { get; set; } = [];

    /// <summary>
    /// Gets or sets the expenses shared among members outside the tour rules (meals, café…), which any member can add.
    /// </summary>
    public List<SharedExpense> SharedExpenses { get; set; } = [];

    /// <summary>Gets or sets the online sharing state of the course, or null for a course kept on this phone only.</summary>
    public CourseSharing? Sharing { get; set; }

    /// <summary>Gets or sets the creation timestamp (local time).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>Gets or sets the last modification timestamp (local time).</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    /// <summary>Converts the number of days of an old file into an end date, after the file has been read.</summary>
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (LegacyDays > 1 && EndDate is null) EndDate = Date.Date.AddDays(LegacyDays.Value - 1);
        LegacyDays = null;
    }

    /// <summary>
    /// Links the course to a section and copies its parameters, so that later changes
    /// to the section do not affect this course.
    /// </summary>
    /// <param name="section">The section whose parameters apply to the course.</param>
    public void ApplySection(Section section)
    {
        SectionId = section.Id;
        SectionName = section.Name;
        Parameters = section.Parameters.Clone();
    }
}
