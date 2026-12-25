using Microsoft.Maui.Layouts;

namespace FraisCAS.Controls;

/// <summary>A button of the tour tooltip.</summary>
/// <param name="Text">The button text.</param>
/// <param name="Clicked">The action run when the button is pressed.</param>
/// <param name="Style">The kind of button: the main action, a secondary choice or a discreet link.</param>
public sealed record TourButton(string Text, Action Clicked, TourButtonStyle Style = TourButtonStyle.Primary);

/// <summary>Appearance of a tour tooltip button.</summary>
public enum TourButtonStyle
{
    /// <summary>Main action (red button).</summary>
    Primary,

    /// <summary>Other choice (outlined button).</summary>
    Secondary,

    /// <summary>Discreet action, quitting the tour: shown as a close button (✕) next to the title.</summary>
    Link,
}

/// <summary>
/// The guided tour layer of a page ("coach mark"): dims the page except a hole around the highlighted element, and shows
/// a tooltip next to it. It must be the last child of the page's root grid, spanning all its rows and columns.
/// </summary>
/// <remarks>
/// Only the hole lets touches through, so the user can use the highlighted element (e.g. press "Add") but nothing
/// else: four transparent views around the hole swallow the other touches. The Shell tab bar and top bar are native
/// views outside the page, so they are neither dimmed nor blocked.
/// </remarks>
public sealed class TourOverlay : ContentView
{
    /// <summary>Margin between the highlighted element and the edge of the hole, in device-independent units.</summary>
    private const double HolePadding = 6;

    /// <summary>Largest target (width and height) drawn with a circle; larger ones get a rounded rectangle.</summary>
    private const double MaxCircleTarget = 140;

    /// <summary>Gap between the hole and the tooltip, and between the tooltip and the edges of the page.</summary>
    private const double Gap = 8;

    /// <summary>Width of the tooltip on wide screens (tablets, Windows).</summary>
    private const double MaxTooltipWidth = 440;

    /// <summary>The layer that positions the views below.</summary>
    private readonly AbsoluteLayout _layer = [];

    /// <summary>Draws the dim layer and the hole.</summary>
    private readonly HoleDrawable _drawable = new();

    /// <summary>The view showing <see cref="_drawable"/>; it lets touches through.</summary>
    private readonly GraphicsView _dim;

    /// <summary>Transparent views above, below, left and right of the hole that swallow touches.</summary>
    private readonly ContentView[] _blockers = new ContentView[4];

    /// <summary>The tooltip card.</summary>
    private readonly Border _tooltip;

    /// <summary>The tooltip title.</summary>
    private readonly Label _title;

    /// <summary>The tooltip text.</summary>
    private readonly Label _text;

    /// <summary>The close button (✕) next to the title, running the <see cref="TourButtonStyle.Link"/> button.</summary>
    private readonly Button _close;

    /// <summary>The tooltip action buttons, one equal column each.</summary>
    private readonly Grid _buttons;

    /// <summary>The action of the close button, or null when the step has none.</summary>
    private Action? _closeAction;

    /// <summary>The current hole (target bounds plus padding, clamped to the page), or null for a full dim layer.</summary>
    private Rect? _hole;

    /// <summary>Whether the tooltip goes to the top of the page (hint about the top bar, outside the page).</summary>
    private bool _top;

    /// <summary>Builds the overlay, hidden until <see cref="Show"/> is called.</summary>
    public TourOverlay()
    {
        IsVisible = false;
        _dim = new GraphicsView { Drawable = _drawable, InputTransparent = true };
        _layer.Add(_dim);
        AbsoluteLayout.SetLayoutBounds(_dim, new Rect(0, 0, 1, 1));
        AbsoluteLayout.SetLayoutFlags(_dim, AbsoluteLayoutFlags.All);

        for (var i = 0; i < _blockers.Length; i++)
        {
            // A transparent (not null) background is needed for the view to receive touches on every platform; the
            // empty tap handler consumes them, so the page below does not react.
            var blocker = new ContentView { BackgroundColor = Colors.Transparent };
            blocker.GestureRecognizers.Add(new TapGestureRecognizer());
            _blockers[i] = blocker;
            _layer.Add(blocker);
        }

        _title = new Label { FontFamily = "HindBold", FontSize = 18, VerticalOptions = LayoutOptions.Center };
        _text = new Label { FontSize = 15 };
        _close = new Button { Text = "✕", VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, -8, -8, 0) };
        if (Application.Current?.Resources.TryGetValue("IconButton", out var icon) == true && icon is Style iconStyle)
            _close.Style = iconStyle;
        _close.Clicked += (_, _) => _closeAction?.Invoke();
        // Quitting is a close button beside the title rather than a third button: the tooltip stays one button row
        // high, which matters on small screens where it has to share the page with the highlighted element.
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        header.Add(_title);
        header.Add(_close, 1);
        _buttons = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        _tooltip = new Border
        {
            Content = new VerticalStackLayout { Spacing = 6, Children = { header, _text, _buttons } },
        };
        if (Application.Current?.Resources.TryGetValue("Card", out var card) == true && card is Style style)
            _tooltip.Style = style;
        // A little tighter than a page card: on a small screen every unit of height counts to keep the tooltip off
        // the highlighted element.
        _tooltip.Padding = new Thickness(14, 12);
        _tooltip.SizeChanged += (_, _) => Relayout();
        _layer.Add(_tooltip);

        Content = _layer;
        SizeChanged += (_, _) => Relayout();
    }

    /// <summary>Shows a tour step: dims the page, opens a hole around the target and shows the tooltip.</summary>
    /// <param name="title">The tooltip title.</param>
    /// <param name="text">The tooltip text.</param>
    /// <param name="buttons">The tooltip buttons, in display order.</param>
    /// <param name="target">The bounds of the element to highlight, relative to the overlay; null for no hole.</param>
    /// <param name="top">true to put the tooltip at the top of the page (when it refers to the top bar).</param>
    public void Show(string title, string text, IReadOnlyList<TourButton> buttons, Rect? target, bool top)
    {
        _title.Text = title;
        _text.Text = text;
        _top = top;
        SetButtons(buttons);

        var wasVisible = IsVisible && Opacity > 0;
        var from = _drawable.Hole;
        SetHole(target);
        IsVisible = true;
        Relayout();

        if (!wasVisible)
        {
            // First step on this page: fade in.
            _drawable.Hole = ToF(_hole);
            Opacity = 0;
            this.FadeToAsync(1, 200);
        }
        else if (from is { } start && ToF(_hole) is { } end)
        {
            // Next step on the same page: slide the hole to its new target.
            this.AbortAnimation("hole");
            new Animation(t =>
            {
                _drawable.Hole = new RectF(Lerp(start.X, end.X, t), Lerp(start.Y, end.Y, t),
                    Lerp(start.Width, end.Width, t), Lerp(start.Height, end.Height, t));
                _dim.Invalidate();
            }).Commit(this, "hole", length: 250, easing: Easing.CubicOut);
            return;
        }
        else
        {
            _drawable.Hole = ToF(_hole);
        }
        _dim.Invalidate();
    }

    /// <summary>Moves the hole to the new position of the target (after a scroll, a rotation, a change of layout).</summary>
    /// <param name="target">The new bounds of the target, relative to the overlay; null for no hole.</param>
    public void UpdateTarget(Rect? target)
    {
        if (!IsVisible || this.AnimationIsRunning("hole")) return;
        var before = _hole;
        SetHole(target);
        if (Same(before, _hole)) return;
        _drawable.Hole = ToF(_hole);
        Relayout();
        _dim.Invalidate();
    }

    /// <summary>Hides the overlay, so the page can be used normally.</summary>
    public void Hide()
    {
        this.AbortAnimation("hole");
        IsVisible = false;
        _drawable.Hole = null;
        _hole = null;
    }

    /// <summary>Computes the hole around a target: a circle for small targets, a rounded rectangle otherwise.</summary>
    /// <param name="target">The bounds of the target, relative to the overlay; null for no hole.</param>
    private void SetHole(Rect? target)
    {
        if (target is not { } r || Width <= 0 || Height <= 0)
        {
            _hole = null;
            return;
        }

        _drawable.Circle = r.Width <= MaxCircleTarget && r.Height <= MaxCircleTarget;
        Rect hole;
        if (_drawable.Circle)
        {
            // The circle surrounds the corners of the target: radius = half its diagonal.
            var radius = Math.Sqrt(r.Width * r.Width + r.Height * r.Height) / 2 + HolePadding;
            hole = new Rect(r.Center.X - radius, r.Center.Y - radius, 2 * radius, 2 * radius);
        }
        else
        {
            hole = r.Inflate(HolePadding, HolePadding);
        }
        // A target partly scrolled out of the page keeps a hole limited to the page.
        _hole = hole.Intersect(new Rect(0, 0, Width, Height));
        if (_hole.Value.Width <= 0 || _hole.Value.Height <= 0) _hole = null;
    }

    /// <summary>Places the touch blockers around the hole and the tooltip next to it.</summary>
    private void Relayout()
    {
        if (Width <= 0 || Height <= 0) return;
        double w = Width, h = Height;

        // Blockers: above, below, left and right of the hole (or one blocker over everything without a hole).
        var hole = _hole ?? new Rect(0, h, 0, 0);
        Place(_blockers[0], new Rect(0, 0, w, hole.Top));
        Place(_blockers[1], new Rect(0, hole.Bottom, w, Math.Max(0, h - hole.Bottom)));
        Place(_blockers[2], new Rect(0, hole.Top, hole.Left, hole.Height));
        Place(_blockers[3], new Rect(hole.Right, hole.Top, Math.Max(0, w - hole.Right), hole.Height));

        // Tooltip: below the hole if it fits, otherwise above, otherwise where there is the most room.
        var width = Math.Min(w - 2 * Gap, MaxTooltipWidth);
        var height = _tooltip.Height > 0 ? _tooltip.Height : _tooltip.Measure(width, double.PositiveInfinity).Height;
        double y;
        if (_hole is not { } r)
            y = _top ? Gap : (h - height) / 2;
        else if (h - r.Bottom >= height + 2 * Gap)
            y = r.Bottom + Gap;
        else if (r.Top >= height + 2 * Gap)
            y = r.Top - Gap - height;
        else
        {
            // No room on either side: put it where it hides the least of the hole.
            var hiddenIfTop = Math.Max(0, Gap + height - r.Top);
            var hiddenIfBottom = Math.Max(0, r.Bottom - (h - height - Gap));
            y = hiddenIfTop <= hiddenIfBottom ? Gap : h - height - Gap;
        }
        y = Math.Clamp(y, Gap, Math.Max(Gap, h - height - Gap));
        AbsoluteLayout.SetLayoutBounds(_tooltip, new Rect((w - width) / 2, y, width, AbsoluteLayout.AutoSize));
    }

    /// <summary>Sets the absolute bounds of a view of the layer.</summary>
    /// <param name="view">The view.</param>
    /// <param name="bounds">Its bounds; negative sizes are clamped to zero.</param>
    private static void Place(View view, Rect bounds) =>
        AbsoluteLayout.SetLayoutBounds(view, new Rect(bounds.X, bounds.Y, Math.Max(0, bounds.Width), Math.Max(0, bounds.Height)));

    /// <summary>Fills the close button and the action row from the buttons of a step.</summary>
    /// <param name="buttons">The buttons, in display order.</param>
    /// <remarks>
    /// The actions share the row in equal columns (a lone "Next" keeps its natural width, at the right), so their
    /// width never depends on how a wrapping layout measures text: with a large system font or a long German label,
    /// the label wraps inside its button instead of pushing the button out of the tooltip.
    /// </remarks>
    private void SetButtons(IReadOnlyList<TourButton> buttons)
    {
        var link = buttons.FirstOrDefault(b => b.Style == TourButtonStyle.Link);
        _closeAction = link?.Clicked;
        _close.IsVisible = link is not null;
        SemanticProperties.SetDescription(_close, link?.Text ?? "");
        ToolTipProperties.SetText(_close, link?.Text ?? "");

        _buttons.Children.Clear();
        _buttons.ColumnDefinitions.Clear();
        var actions = buttons.Where(b => b.Style != TourButtonStyle.Link).ToList();
        for (var i = 0; i < actions.Count; i++)
        {
            var button = CreateButton(actions[i]);
            if (actions.Count == 1) button.HorizontalOptions = LayoutOptions.End;
            _buttons.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _buttons.Add(button, i);
        }
    }

    /// <summary>Creates a tooltip action button with the app style matching its kind.</summary>
    /// <param name="b">The button description.</param>
    /// <returns>The button.</returns>
    private static Button CreateButton(TourButton b)
    {
        var button = new Button { Text = b.Text, Padding = new Thickness(12, 8), MinimumHeightRequest = 40 };
        if (b.Style == TourButtonStyle.Secondary
            && Application.Current?.Resources.TryGetValue("SecondaryButton", out var s) == true && s is Style style)
            button.Style = style;
        button.Clicked += (_, _) => b.Clicked();
        return button;
    }

    /// <summary>Converts an optional rectangle to the float rectangle used for drawing.</summary>
    /// <param name="r">The rectangle, or null.</param>
    /// <returns>The same rectangle in floats, or null.</returns>
    private static RectF? ToF(Rect? r) => r is { } v ? new RectF((float)v.X, (float)v.Y, (float)v.Width, (float)v.Height) : null;

    /// <summary>Tells whether two optional rectangles are the same, within half a unit (avoids redrawing for rounding noise).</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <returns>true if both are null or nearly equal.</returns>
    private static bool Same(Rect? a, Rect? b) =>
        a is null ? b is null
        : b is not null && Math.Abs(a.Value.X - b.Value.X) < 0.5 && Math.Abs(a.Value.Y - b.Value.Y) < 0.5
          && Math.Abs(a.Value.Width - b.Value.Width) < 0.5 && Math.Abs(a.Value.Height - b.Value.Height) < 0.5;

    /// <summary>Linear interpolation used by the hole animation.</summary>
    /// <param name="a">The start value.</param>
    /// <param name="b">The end value.</param>
    /// <param name="t">The progress, from 0 to 1.</param>
    /// <returns>The interpolated value.</returns>
    private static float Lerp(float a, float b, double t) => (float)(a + (b - a) * t);

    /// <summary>Draws the dim layer with a hole and a white outline around it.</summary>
    private sealed class HoleDrawable : IDrawable
    {
        /// <summary>Gets or sets the hole, or null for a full dim layer.</summary>
        public RectF? Hole { get; set; }

        /// <summary>Gets or sets whether the hole is a circle (otherwise a rounded rectangle).</summary>
        public bool Circle { get; set; }

        /// <summary>Paints the dim layer, leaving the hole clear (even-odd filling of the page and the hole).</summary>
        /// <param name="canvas">The canvas.</param>
        /// <param name="dirtyRect">The area to paint: the whole view.</param>
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var path = new PathF();
            path.AppendRectangle(dirtyRect);
            if (Hole is { } hole)
            {
                if (Circle) path.AppendEllipse(hole);
                else path.AppendRoundedRectangle(hole, 12);
            }
            canvas.FillColor = Color.FromRgba(0, 0, 0, 0.62);
            canvas.FillPath(path, WindingMode.EvenOdd);

            if (Hole is not { } outline) return;
            canvas.StrokeColor = Colors.White;
            canvas.StrokeSize = 2;
            if (Circle) canvas.DrawEllipse(outline);
            else canvas.DrawRoundedRectangle(outline, 12);
        }
    }
}
