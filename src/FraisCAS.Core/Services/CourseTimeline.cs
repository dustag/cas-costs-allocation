using System.Globalization;
using FraisCAS.Core.Models;

namespace FraisCAS.Core.Services;

/// <summary>Where a course stands in time (upcoming or archived) and how its dates are written.</summary>
public static class CourseTimeline
{
    /// <summary>Tells whether a course is over: its last day is before today.</summary>
    /// <param name="course">The course.</param>
    /// <param name="today">Today's date (the time of day is ignored).</param>
    /// <returns>true if the course belongs in the archive; false if it is upcoming or in progress.</returns>
    public static bool IsArchived(Course course, DateTime today) => course.LastDay < today.Date;

    /// <summary>
    /// Writes the dates of a course: "19 décembre 2026" for one day, "19–21 décembre 2026" within a month,
    /// "30 décembre – 2 janvier 2027" across months, and both full dates across years.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <param name="culture">The culture of the month names and day numbers.</param>
    /// <param name="oneDayFormat">The format of a one-day course (e.g. "D" to include the day of the week).</param>
    /// <returns>The formatted date or range.</returns>
    public static string FormatDates(Course course, CultureInfo culture, string oneDayFormat = "d MMMM yyyy")
    {
        DateTime start = course.Date.Date, end = course.LastDay;
        if (end == start) return start.ToString(oneDayFormat, culture);

        // German writes the day number with a full stop ("19. Dezember"); French and Italian do not.
        var day = culture.TwoLetterISOLanguageName == "de" ? "d." : "d";
        var startFormat = start.Year != end.Year ? $"{day} MMMM yyyy"
            : start.Month != end.Month ? $"{day} MMMM"
            : day;
        // A lone "d" would be the standard short-date format: "%d" makes it the custom day-number specifier.
        if (startFormat == "d") startFormat = "%d";
        // An en dash without spaces between two day numbers, with spaces between longer dates.
        var separator = start.Year == end.Year && start.Month == end.Month ? "–" : " – ";
        return start.ToString(startFormat, culture) + separator + end.ToString($"{day} MMMM yyyy", culture);
    }
}
