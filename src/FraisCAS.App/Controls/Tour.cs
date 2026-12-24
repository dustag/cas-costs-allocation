namespace FraisCAS.Controls;

/// <summary>
/// Marks the elements the guided tour can highlight (attached property <c>Tour.Key</c>), and finds them and their
/// position on screen.
/// </summary>
public static class Tour
{
    /// <summary>The key of an element for the guided tour, e.g. <c>controls:Tour.Key="AddSection"</c>.</summary>
    public static readonly BindableProperty KeyProperty =
        BindableProperty.CreateAttached("Key", typeof(string), typeof(Tour), null);

    /// <summary>Gets the tour key of an element.</summary>
    /// <param name="view">The element.</param>
    /// <returns>The key, or null if the element is not a tour target.</returns>
    public static string? GetKey(BindableObject view) => (string?)view.GetValue(KeyProperty);

    /// <summary>Sets the tour key of an element.</summary>
    /// <param name="view">The element.</param>
    /// <param name="value">The key, or null to remove it.</param>
    public static void SetKey(BindableObject view, string? value) => view.SetValue(KeyProperty, value);

    /// <summary>
    /// Finds the elements to highlight. <paramref name="keys"/> lists alternatives separated by "|", tried in order:
    /// "SectionCard*|SectionList" highlights all the section cards on screen ("*": every element with that key), or the
    /// whole list when its items cannot be reached; without "*", only the first element with the key is used.
    /// </summary>
    /// <param name="root">The element to search (usually the page).</param>
    /// <param name="keys">The alternatives, separated by "|".</param>
    /// <returns>The elements found, in tree order (top first for a list); empty when none is shown.</returns>
    public static IReadOnlyList<VisualElement> Find(Element root, string keys)
    {
        foreach (var alternative in keys.Split('|'))
        {
            var all = alternative.EndsWith('*');
            var found = new List<VisualElement>();
            Collect(root, all ? alternative[..^1] : alternative, found, all);
            if (found.Count > 0) return found;
        }
        return [];
    }

    /// <summary>Searches the visual tree, depth first, for the shown elements with the given key.</summary>
    /// <param name="element">The element to search.</param>
    /// <param name="key">The key.</param>
    /// <param name="found">The list receiving the elements, in tree order.</param>
    /// <param name="all">true to collect every element with the key; false to stop at the first one.</param>
    private static void Collect(Element element, string key, List<VisualElement> found, bool all)
    {
        if (element is VisualElement { IsVisible: false }) return; // hidden branch: nothing to highlight in it
        if (element is VisualElement v && GetKey(v) == key && v.Width > 0 && v.Handler is not null)
        {
            found.Add(v);
            return; // a target's children are inside its bounds anyway
        }
        foreach (var child in ((IVisualTreeElement)element).GetVisualChildren())
        {
            if (!all && found.Count > 0) return;
            if (child is Element e) Collect(e, key, found, all);
        }
    }

    /// <summary>Computes the bounds enclosing several elements, relative to another one.</summary>
    /// <param name="targets">The elements to enclose.</param>
    /// <param name="reference">The element whose top-left corner is the origin (the tour overlay).</param>
    /// <returns>The union of the bounds of the elements on screen, or null if none has a native view.</returns>
    public static Rect? GetBounds(IReadOnlyList<VisualElement> targets, VisualElement reference)
    {
        Rect? union = null;
        foreach (var target in targets)
            if (GetBounds(target, reference) is { } r)
                union = union is { } u ? u.Union(r) : r;
        return union;
    }

    /// <summary>Computes the bounds of an element relative to another one (both must be on screen).</summary>
    /// <remarks>
    /// Uses the platform position of both views in the window rather than summing the MAUI X/Y of the parents: this also
    /// covers the items of a CollectionView, which the native list places itself, and any scroll offset.
    /// </remarks>
    /// <param name="target">The element to locate.</param>
    /// <param name="reference">The element whose top-left corner is the origin (the tour overlay).</param>
    /// <returns>The bounds in device-independent units, or null if either element has no native view yet.</returns>
    public static Rect? GetBounds(VisualElement target, VisualElement reference)
    {
        if (target.Handler?.PlatformView is not { } t || reference.Handler?.PlatformView is not { } r) return null;
#if ANDROID
        var tv = (Android.Views.View)t;
        var rv = (Android.Views.View)r;
        int[] tp = new int[2], rp = new int[2];
        tv.GetLocationInWindow(tp);
        rv.GetLocationInWindow(rp);
        // Native positions are in pixels; MAUI layouts use device-independent units.
        var density = tv.Resources?.DisplayMetrics?.Density ?? 1f;
        return new Rect((tp[0] - rp[0]) / density, (tp[1] - rp[1]) / density, tv.Width / density, tv.Height / density);
#elif IOS || MACCATALYST
        var tv = (UIKit.UIView)t;
        var rect = tv.ConvertRectToView(tv.Bounds, (UIKit.UIView)r); // points = device-independent units
        return new Rect(rect.X, rect.Y, rect.Width, rect.Height);
#elif WINDOWS
        var tv = (Microsoft.UI.Xaml.FrameworkElement)t;
        var origin = tv.TransformToVisual((Microsoft.UI.Xaml.UIElement)r).TransformPoint(new Windows.Foundation.Point(0, 0));
        return new Rect(origin.X, origin.Y, tv.ActualWidth, tv.ActualHeight);
#else
        return null;
#endif
    }
}
