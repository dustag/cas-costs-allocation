using FraisCAS.ViewModels;

namespace FraisCAS.Controls;

/// <summary>Chooses the header of a group of the course list: a title for the archive, nothing for upcoming courses.</summary>
/// <remarks>
/// A single header template hidden with IsVisible still left an empty band above the first course on Android: the
/// list keeps room for the header cell. An empty zero-height template takes no room.
/// </remarks>
public sealed class CourseGroupHeaderSelector : DataTemplateSelector
{
    /// <summary>Gets or sets the header of a group that has a title (the archive).</summary>
    public DataTemplate? Titled { get; set; }

    /// <summary>Gets or sets the header of a group without a title (the upcoming courses).</summary>
    public DataTemplate? Untitled { get; set; }

    /// <summary>Returns the template matching the group.</summary>
    /// <param name="item">The group (<see cref="CourseGroup"/>).</param>
    /// <param name="container">The list (unused).</param>
    /// <returns>The titled template for a group with a title, otherwise the untitled one.</returns>
    /// <exception cref="InvalidOperationException">A template was not set in XAML.</exception>
    protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
        (item is CourseGroup { HasTitle: true } ? Titled : Untitled)
        ?? throw new InvalidOperationException("Both header templates must be set.");
}
