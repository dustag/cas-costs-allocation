using System.Globalization;
using System.Text.Json;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;

namespace FraisCAS.Core.Tests;

/// <summary>Unit tests for the course end date, <see cref="Course.Days"/> and <see cref="CourseTimeline"/>.</summary>
public class CourseTimelineTests
{
    /// <summary>A fixed "today" for the archive tests.</summary>
    private static readonly DateTime Today = new(2026, 12, 31);

    /// <summary>Builds a course over a range of days relative to <see cref="Today"/>.</summary>
    /// <param name="startOffset">First day, in days from today (negative: in the past).</param>
    /// <param name="endOffset">Last day, in days from today; null for a one-day course.</param>
    /// <returns>The course.</returns>
    private static Course CourseAt(int startOffset, int? endOffset = null) => new()
    {
        Date = Today.AddDays(startOffset),
        EndDate = endOffset is { } e ? Today.AddDays(e) : null,
    };

    /// <summary>The number of days counts both ends of the range; no end date means one day.</summary>
    /// <param name="endOffset">The end date, in days after the start; null for none.</param>
    /// <param name="expected">The expected number of days.</param>
    [Theory]
    [InlineData(null, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public void Days_count_the_range_inclusively(int? endOffset, int expected) =>
        Assert.Equal(expected, CourseAt(0, endOffset).Days);

    /// <summary>An end date before the start date counts as a one-day course.</summary>
    [Fact]
    public void End_date_before_the_start_counts_as_one_day()
    {
        var course = CourseAt(0, -3);
        Assert.Equal(1, course.Days);
        Assert.Equal(course.Date, course.LastDay);
    }

    /// <summary>A course file of version 0.4.1 or earlier keeps its duration: its number of days becomes an end date.</summary>
    [Fact]
    public void Legacy_number_of_days_becomes_an_end_date()
    {
        const string json = """{"Title":"Weissmies","Date":"2026-07-04T00:00:00","Days":3}""";

        var course = JsonSerializer.Deserialize<Course>(json)!;

        Assert.Equal(new DateTime(2026, 7, 6), course.EndDate);
        Assert.Equal(3, course.Days);
        // The old property is not written back.
        Assert.DoesNotContain("\"Days\"", JsonSerializer.Serialize(course));
    }

    /// <summary>A legacy one-day course gets no end date.</summary>
    [Fact]
    public void Legacy_single_day_keeps_no_end_date()
    {
        var course = JsonSerializer.Deserialize<Course>("""{"Date":"2026-07-04T00:00:00","Days":1}""")!;
        Assert.Null(course.EndDate);
    }

    /// <summary>A course is archived once its last day is before today; a course in progress stays active.</summary>
    /// <param name="startOffset">First day, in days from today.</param>
    /// <param name="endOffset">Last day, in days from today; null for a one-day course.</param>
    /// <param name="archived">Whether the course is expected in the archive.</param>
    [Theory]
    [InlineData(0, null, false)]
    [InlineData(-1, null, true)]
    [InlineData(-2, 0, false)]
    [InlineData(-3, -1, true)]
    [InlineData(-2, 1, false)]
    [InlineData(7, null, false)]
    public void Course_is_archived_after_its_last_day(int startOffset, int? endOffset, bool archived) =>
        Assert.Equal(archived, CourseTimeline.IsArchived(CourseAt(startOffset, endOffset), Today));

    /// <summary>Dates are written as one date, a range within a month, across months or across years.</summary>
    /// <param name="culture">The culture name.</param>
    /// <param name="start">The first day (yyyy-MM-dd).</param>
    /// <param name="end">The last day (yyyy-MM-dd), or null.</param>
    /// <param name="expected">The expected text.</param>
    [Theory]
    [InlineData("fr-CH", "2026-12-19", null, "19 décembre 2026")]
    [InlineData("fr-CH", "2026-12-19", "2026-12-21", "19–21 décembre 2026")]
    [InlineData("de-CH", "2026-12-19", "2026-12-21", "19.–21. Dezember 2026")]
    [InlineData("it-CH", "2026-11-30", "2026-12-02", "30 novembre – 2 dicembre 2026")]
    [InlineData("fr-CH", "2026-12-30", "2027-01-02", "30 décembre 2026 – 2 janvier 2027")]
    public void Dates_are_written_as_a_range(string culture, string start, string? end, string expected)
    {
        var course = new Course { Date = DateTime.Parse(start, CultureInfo.InvariantCulture) };
        if (end is not null) course.EndDate = DateTime.Parse(end, CultureInfo.InvariantCulture);

        Assert.Equal(expected, CourseTimeline.FormatDates(course, CultureInfo.GetCultureInfo(culture)));
    }
}
