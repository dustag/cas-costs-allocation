using FraisCAS.Controls;
using FraisCAS.ViewModels;
using FraisCAS.Views;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Services;

/// <summary>
/// The guided tour: walks the user through sections, a course and its settlement, highlighting one element at a time
/// on the <see cref="TourOverlay"/> of each page. Some steps wait for the user to act (create a section, a course, add
/// a participant…).
/// </summary>
/// <remarks>
/// A timer follows the current page: the step is shown when its page is on screen, and hidden while the user is on
/// another page (person page, contact picker, another tab); it comes back when the user returns. The same timer tracks
/// the target when the page scrolls or changes, and checks whether the action awaited by the step is done. Polling is
/// used on purpose: it needs no hook in the pages or view models, and catches every way of moving around.
/// </remarks>
/// <param name="settings">The settings, which remember that the tour was seen.</param>
/// <param name="courses">The course store, to offer opening an existing course.</param>
/// <param name="sections">The section store, to name the sections of the list in the tour texts.</param>
/// <param name="importer">The section importer, to avoid covering an import started by opening a shared file.</param>
public sealed class TourService(SettingsService settings, CourseStore courses, SectionStore sections, SectionImporter importer)
{
    /// <summary>Identifier of the pseudo-step that ends the tour.</summary>
    private const string End = "";

    /// <summary>The steps, by identifier.</summary>
    private readonly Dictionary<string, TourStep> _steps = BuildSteps().ToDictionary(s => s.Id);

    /// <summary>The current step, or null when the tour is not running.</summary>
    private TourStep? _current;

    /// <summary>The page on which the current step is shown, or null when it is hidden.</summary>
    private Page? _shownOn;

    /// <summary>The overlay showing the current step.</summary>
    private TourOverlay? _overlay;

    /// <summary>The timer following the pages while the tour runs.</summary>
    private IDispatcherTimer? _timer;

    /// <summary>
    /// Whether the action of the current step was already done when the step started (e.g. the first person added is
    /// made CdC automatically): the step is then shown as an explanation with "Next", rather than skipped unseen.
    /// </summary>
    private bool _alreadyDone;

    /// <summary>Ticks spent on the step's page without finding its target (the page may not be laid out yet).</summary>
    private int _missingTicks;

    /// <summary>Ticks to wait for a missing target before giving up on it (about 1.5 s).</summary>
    private const int MaxMissingTicks = 6;

    /// <summary>The scroll views locked while a step is shown, with the orientation to restore.</summary>
    private readonly List<(ScrollView View, ScrollOrientation Orientation)> _lockedScrolls = [];

    /// <summary>The lists locked while a step is shown.</summary>
    private readonly List<CollectionView> _lockedLists = [];

    /// <summary>Whether a step change or a refresh is in progress (the timer then skips its tick).</summary>
    private bool _busy;

    /// <summary>Gets whether the tour is running.</summary>
    public bool IsRunning => _current is not null;

    /// <summary>
    /// Starts the tour on the first launch (also the first launch after the update that added it), once the first page
    /// is shown; does nothing if it was already seen, or while a shared section file is being imported.
    /// </summary>
    /// <returns>A task that completes when the tour has started or was not needed.</returns>
    public async Task StartIfFirstRunAsync()
    {
        // Cold start: wait (up to 10 s) for the shell and its first page, as SectionImporter does.
        for (var i = 0; i < 100 && Shell.Current?.CurrentPage?.Handler is null; i++)
            await Task.Delay(100);
        await Task.Delay(500); // let a file received at start-up register itself with the importer
        if (settings.TourSeen || IsRunning || importer.IsBusy || Shell.Current is null) return;
        await StartAsync();
    }

    /// <summary>Starts (or restarts) the tour from the welcome step.</summary>
    /// <returns>A task that completes when the welcome step is shown.</returns>
    public async Task StartAsync()
    {
        _timer ??= CreateTimer();
        await RunExclusiveAsync(() => GoToAsync("welcome"));
        _timer.Start();
    }

    /// <summary>Creates the timer that follows the pages (4 ticks per second).</summary>
    /// <returns>The timer, not started.</returns>
    private IDispatcherTimer CreateTimer()
    {
        var timer = Application.Current!.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        timer.Tick += (_, _) => OnTick();
        return timer;
    }

    /// <summary>Follows the current page; runs on each timer tick.</summary>
    /// <remarks>async void: the timer event signature; exceptions are logged so that the tour never closes the app.</remarks>
    private async void OnTick()
    {
        if (_busy || _current is null) return;
        _busy = true;
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Runs an action once no refresh is in progress, so that step changes and ticks never overlap.</summary>
    /// <param name="action">The action.</param>
    /// <returns>A task that completes when the action is done.</returns>
    private async Task RunExclusiveAsync(Func<Task> action)
    {
        while (_busy) await Task.Delay(50);
        _busy = true;
        try
        {
            await action();
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Moves to a step: runs its navigation, follows its redirection, then shows it if its page is on screen.</summary>
    /// <param name="id">The step identifier, or <see cref="End"/> to end the tour.</param>
    /// <returns>A task that completes when the step is shown (or waits for its page).</returns>
    private async Task GoToAsync(string id)
    {
        HideStep();
        if (id == End)
        {
            Finish();
            return;
        }

        var step = _current = _steps[id];
        _missingTicks = 0;
        if (step.Enter is not null) await step.Enter();
        if (step.Redirect is not null)
        {
            await GoToAsync(await step.Redirect(courses));
            return;
        }
        _alreadyDone = Shell.Current?.CurrentPage is { } page && step.Done?.Invoke(page) == true;
        await RefreshAsync();
    }

    /// <summary>
    /// Shows, hides or updates the current step according to the page on screen, and moves on when the action awaited
    /// by the step is done.
    /// </summary>
    /// <returns>A task that completes when the step is up to date.</returns>
    private async Task RefreshAsync()
    {
        if (_current is not { } step || Shell.Current?.CurrentPage is not { } page) return;

        // An awaited action counts wherever the user is (e.g. "Add a section" opens the section page).
        if (!_alreadyDone && step.Done?.Invoke(page) == true)
        {
            await GoToAsync(step.Next ?? End);
            return;
        }

        if (page.GetType() != step.Page)
        {
            HideStep(); // another page: wait for the user to come back
            return;
        }

        var overlay = FindOverlay(page);
        if (overlay is null) return;
        var targets = step.Target is null ? [] : Tour.Find(page, step.Target);

        if (_shownOn == page && _overlay == overlay)
        {
            overlay.UpdateTarget(Tour.GetBounds(targets, overlay));
            return;
        }

        if (step.Target is not null && targets.Count == 0)
        {
            // A page that has just appeared is not laid out yet: give its target a moment to show up.
            if (++_missingTicks < MaxMissingTicks) return;
            if (Kind(step) == TourStepKind.Info)
            {
                // Nothing to show for this explanation (e.g. no transfer, so no TWINT block): skip it.
                await GoToAsync(step.Next ?? End);
                return;
            }
            // An awaited action is still explained, without a hole.
        }

        if (targets.Count > 0 && FindScrollView(targets[0]) is { } scroll)
            await BringIntoViewAsync(scroll, targets[0]);

        // The page must not scroll under the tour: the hole would no longer match the highlighted element.
        LockScrolling(page);
        _shownOn = page;
        _overlay = overlay;
        var text = step.TextArgument is null
            ? T($"Tour_{step.Id}_Text")
            : T($"Tour_{step.Id}_Text", await step.TextArgument(sections));
        overlay.Show(T($"Tour_{step.Id}_Title"), text, Buttons(step),
            Tour.GetBounds(targets, overlay), step.Top);
    }

    /// <summary>Stops the user from scrolling the page (its scroll views and lists) while a step is shown.</summary>
    /// <param name="page">The page showing the step.</param>
    private void LockScrolling(Page page)
    {
        foreach (var element in Descendants(page))
        {
            if (element is ScrollView { Orientation: not ScrollOrientation.Neither } scroll)
            {
                // "Neither" disables scrolling by touch but keeps the current offset.
                _lockedScrolls.Add((scroll, scroll.Orientation));
                scroll.Orientation = ScrollOrientation.Neither;
            }
            else if (element is CollectionView list && !_lockedLists.Contains(list))
            {
                _lockedLists.Add(list);
                SetListScrolling(list, false);
            }
        }
    }

    /// <summary>Gives back the scrolling locked by <see cref="LockScrolling"/>.</summary>
    private void UnlockScrolling()
    {
        foreach (var (scroll, orientation) in _lockedScrolls) scroll.Orientation = orientation;
        foreach (var list in _lockedLists) SetListScrolling(list, true);
        _lockedScrolls.Clear();
        _lockedLists.Clear();
    }

    /// <summary>
    /// Enables or disables scrolling a list by touch (or mouse wheel). MAUI has no such property on CollectionView,
    /// so the native list is used.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="enabled">true to allow scrolling.</param>
    private static void SetListScrolling(CollectionView list, bool enabled)
    {
#if ANDROID
        // Suppressing the layout of the RecyclerView also stops its scrolling; nothing changes in the list meanwhile.
        if (list.Handler?.PlatformView is AndroidX.RecyclerView.Widget.RecyclerView recycler) recycler.SuppressLayout(!enabled);
#elif IOS || MACCATALYST
        if (list.Handler?.PlatformView is UIKit.UIView view)
            foreach (var scroll in NativeScrollViews(view)) scroll.ScrollEnabled = enabled;
#elif WINDOWS
        if (list.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement element)
            Microsoft.UI.Xaml.Controls.ScrollViewer.SetVerticalScrollMode(element,
                enabled ? Microsoft.UI.Xaml.Controls.ScrollMode.Auto : Microsoft.UI.Xaml.Controls.ScrollMode.Disabled);
#endif
    }

#if IOS || MACCATALYST
    /// <summary>Finds the native scroll views of a list (the view itself or its subviews).</summary>
    /// <param name="view">The native view of the list.</param>
    /// <returns>The scroll views found, the view itself first.</returns>
    private static IEnumerable<UIKit.UIScrollView> NativeScrollViews(UIKit.UIView view)
    {
        if (view is UIKit.UIScrollView scroll) yield return scroll;
        foreach (var child in view.Subviews)
            foreach (var found in NativeScrollViews(child))
                yield return found;
    }
#endif

    /// <summary>Lists all the elements of a page, depth first.</summary>
    /// <param name="root">The page or element to walk.</param>
    /// <returns>The descendants of the element.</returns>
    private static IEnumerable<Element> Descendants(Element root)
    {
        foreach (var child in ((IVisualTreeElement)root).GetVisualChildren())
        {
            if (child is not Element element) continue;
            yield return element;
            foreach (var descendant in Descendants(element)) yield return descendant;
        }
    }

    /// <summary>Scrolls a scroll view so that a target is on screen, unless it is already fully visible.</summary>
    /// <param name="scroll">The scroll view containing the target.</param>
    /// <param name="target">The element to show.</param>
    /// <returns>A task that completes when the scroll is done.</returns>
    private static async Task BringIntoViewAsync(ScrollView scroll, VisualElement target)
    {
        if (Tour.GetBounds(target, scroll) is not { } r || r.Top >= 0 && r.Bottom <= scroll.Height) return;
        // Scroll to a computed offset (target centred, or its top at the top when it is taller than the view): scrolling
        // to the element itself did not always move the page on Android.
        var y = scroll.ScrollY + (r.Height > scroll.Height ? r.Top : r.Center.Y - scroll.Height / 2);
        y = Math.Clamp(y, 0, Math.Max(0, scroll.ContentSize.Height - scroll.Height));
        // ScrollToAsync may never complete when the position does not change (seen on Android): do not wait forever.
        await Task.WhenAny(scroll.ScrollToAsync(scroll.ScrollX, y, true), Task.Delay(800));
    }

    /// <summary>Builds the tooltip buttons of a step.</summary>
    /// <param name="step">The step.</param>
    /// <returns>
    /// In display order (right-aligned): "Quit the tour" (except on the welcome step, whose "Not now" does the same,
    /// and on the last step), the other answers, then the main answer or the "Next"/"Finish" button.
    /// </returns>
    private List<TourButton> Buttons(TourStep step)
    {
        var buttons = new List<TourButton>();
        var kind = Kind(step);
        var isLast = kind == TourStepKind.Info && step.Next is null;
        if (step.Id != "welcome" && !isLast)
            buttons.Add(new TourButton(T("Tour_Quit"), Quit, TourButtonStyle.Link));
        if (step.Choices is { } choices)
        {
            foreach (var choice in choices.Skip(1))
                buttons.Add(new TourButton(T(choice.TextKey), () => Go(choice.Next), TourButtonStyle.Secondary));
            buttons.Add(new TourButton(T(choices[0].TextKey), () => Go(choices[0].Next)));
        }
        else if (kind == TourStepKind.Info)
        {
            buttons.Add(new TourButton(T(step.Next is null ? "Tour_Finish" : "Tour_Next"), () => Go(step.Next ?? End)));
        }
        return buttons;
    }

    /// <summary>Gets how the current step moves on: an action already done is shown as an explanation.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The kind of the step, or <see cref="TourStepKind.Info"/> for an action already done.</returns>
    private TourStepKind Kind(TourStep step) => _alreadyDone ? TourStepKind.Info : step.Kind;

    /// <summary>Moves to a step from a tooltip button.</summary>
    /// <param name="id">The step identifier, or <see cref="End"/>.</param>
    /// <remarks>async void: button handler; exceptions are logged so that the tour never closes the app.</remarks>
    private async void Go(string id)
    {
        try
        {
            await RunExclusiveAsync(() => GoToAsync(id));
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex);
            Finish();
        }
    }

    /// <summary>Quits the tour ("Quit the tour" button); it is not offered again on the next launch.</summary>
    private void Quit()
    {
        HideStep();
        Finish();
    }

    /// <summary>Ends the tour and remembers that it was seen.</summary>
    private void Finish()
    {
        HideStep();
        _current = null;
        _timer?.Stop();
        settings.TourSeen = true;
    }

    /// <summary>Hides the current step, if it is shown.</summary>
    private void HideStep()
    {
        UnlockScrolling();
        _overlay?.Hide();
        _overlay = null;
        _shownOn = null;
    }

    /// <summary>Finds the tour overlay of a page: a direct child of the page's root layout.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The overlay, or null if the page has none.</returns>
    private static TourOverlay? FindOverlay(Page page) =>
        (page as ContentPage)?.Content is Layout root ? root.Children.OfType<TourOverlay>().FirstOrDefault() : null;

    /// <summary>Finds the scroll view containing an element, to bring the element on screen before highlighting it.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The nearest enclosing scroll view, or null.</returns>
    private static ScrollView? FindScrollView(Element element)
    {
        for (var e = element.Parent; e is not null; e = e.Parent)
            if (e is ScrollView scroll)
                return scroll;
        return null;
    }

    /// <summary>Joins names as in a sentence: "A", "A et B", "A, B et C" (the word "and" in the current language).</summary>
    /// <param name="names">The names, in display order.</param>
    /// <returns>The names joined.</returns>
    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} {T("Common_And")} {names[^1]}",
    };

    /// <summary>Gets the view model of the course page on screen.</summary>
    /// <param name="page">The current page.</param>
    /// <returns>The view model, or null if the page is not the course page.</returns>
    private static CourseEditViewModel? Course(Page page) => (page as CourseEditPage)?.BindingContext as CourseEditViewModel;

    /// <summary>
    /// Builds the steps of the tour. The texts are the resources <c>Tour_{Id}_Title</c> and <c>Tour_{Id}_Text</c>;
    /// targets are the <c>Tour.Key</c> values set in the pages.
    /// </summary>
    /// <returns>The steps; the tour starts with "welcome".</returns>
    private static IEnumerable<TourStep> BuildSteps()
    {
        yield return new("welcome", typeof(CoursesPage), TourStepKind.Choice)
        {
            Enter = () => Shell.Current.GoToAsync("//courses"),
            Choices = [new("Tour_Start", "sections"), new("Tour_NotNow", End)],
        };

        // ----- Sections: use a ready-made one, or create one's own -----
        // The text names the sections of the list, all of which are highlighted (not only the built-in ones).
        yield return new("sections", typeof(SectionsPage), TourStepKind.Choice, "SectionCard*|SectionList")
        {
            TextArgument = async store => JoinNames((await store.GetAllAsync()).Select(s => s.Name).ToList()),
            Enter = () => Shell.Current.GoToAsync("//sections"),
            Choices = [new("Tour_SectionListed", "sectionsMenu"), new("Tour_SectionCreate", "sectionAdd")],
        };
        yield return new("sectionsMenu", typeof(SectionsPage), TourStepKind.Info, "SectionCard*|SectionList") { Next = "sectionsImport" };
        yield return new("sectionsImport", typeof(SectionsPage), TourStepKind.Info, "ImportSection") { Next = "courses" };
        yield return new("sectionAdd", typeof(SectionsPage), TourStepKind.Action, "AddSection")
        {
            Done = page => page is SectionEditPage,
            Next = "sectionMain",
        };
        yield return new("sectionMain", typeof(SectionEditPage), TourStepKind.Info, "SectionMain") { Next = "sectionReimbursement" };
        yield return new("sectionReimbursement", typeof(SectionEditPage), TourStepKind.Info, "SectionReimbursement") { Next = "sectionSave" };
        // "Save" is in the top bar, outside the page: no hole, the tooltip sits at the top and points to it.
        yield return new("sectionSave", typeof(SectionEditPage), TourStepKind.Action)
        {
            Top = true,
            Done = page => page is SectionsPage,
            Next = "courses",
        };

        // ----- Courses: a new course, or an existing one when the tour is restarted -----
        yield return new("courses", typeof(CoursesPage), TourStepKind.Info)
        {
            Enter = () => Shell.Current.GoToAsync("//courses"),
            Redirect = async store => (await store.GetAllAsync()).Count > 0 ? "coursesChoice" : "courseNew",
        };
        yield return new("coursesChoice", typeof(CoursesPage), TourStepKind.Choice, "CourseCard*|CourseList")
        {
            Choices = [new("Tour_CourseCreate", "courseNew"), new("Tour_CourseOpen", "courseOpen")],
        };
        // All the courses on screen: any of them can be opened, not only the first one.
        yield return new("courseOpen", typeof(CoursesPage), TourStepKind.Action, "CourseCard*|CourseList")
        {
            Done = page => page is CourseEditPage,
            Next = "courseInfo",
        };
        yield return new("courseNew", typeof(CoursesPage), TourStepKind.Action, "AddCourse")
        {
            Done = page => page is CourseEditPage,
            Next = "courseInfo",
        };

        // ----- Course page: the key actions are awaited -----
        yield return new("courseInfo", typeof(CourseEditPage), TourStepKind.Info, "CourseInfo") { Next = "peopleAdd" };
        yield return new("peopleAdd", typeof(CourseEditPage), TourStepKind.Action, "AddPeople")
        {
            Done = page => Course(page)?.People.Count > 0,
            Next = "peopleLeader",
        };
        yield return new("peopleLeader", typeof(CourseEditPage), TourStepKind.Action, "PeopleList")
        {
            Done = page => Course(page)?.Leaders.Count > 0,
            Next = "peopleCar",
        };
        yield return new("peopleCar", typeof(CourseEditPage), TourStepKind.Action, "PeopleList")
        {
            Done = page => Course(page)?.Cars.Count > 0,
            Next = "cars",
        };
        yield return new("cars", typeof(CourseEditPage), TourStepKind.Info, "CarsCard") { Next = "expenses" };
        yield return new("expenses", typeof(CourseEditPage), TourStepKind.Info, "ExpensesCard") { Next = "settlementOpen" };
        yield return new("settlementOpen", typeof(CourseEditPage), TourStepKind.Action, "Footer")
        {
            Done = page => page is SettlementPage,
            Next = "settlementSend",
        };

        // ----- Settlement -----
        yield return new("settlementSend", typeof(SettlementPage), TourStepKind.Info, "SendCard") { Next = "settlementTwint" };
        yield return new("settlementTwint", typeof(SettlementPage), TourStepKind.Info, "TwintCard") { Next = "end" };
        yield return new("end", typeof(SettlementPage), TourStepKind.Info);
    }
}

/// <summary>How a tour step moves on.</summary>
internal enum TourStepKind
{
    /// <summary>An explanation, with a "Next" button.</summary>
    Info,

    /// <summary>A question, with one button per answer.</summary>
    Choice,

    /// <summary>An action the user must do; the step moves on when <see cref="TourStep.Done"/> becomes true.</summary>
    Action,
}

/// <summary>An answer of a <see cref="TourStepKind.Choice"/> step.</summary>
/// <param name="TextKey">The resource key of the button text.</param>
/// <param name="Next">The step it leads to.</param>
internal sealed record TourChoice(string TextKey, string Next);

/// <summary>A step of the guided tour.</summary>
/// <param name="Id">The identifier, also used in the resource keys of its texts.</param>
/// <param name="Page">The type of the page the step is shown on.</param>
/// <param name="Kind">How the step moves on.</param>
/// <param name="Target">
/// The <c>Tour.Key</c> of the element to highlight ("A|B": A, or B if A is not shown; "A*": all the elements with key A);
/// null for none.
/// </param>
internal sealed record TourStep(string Id, Type Page, TourStepKind Kind, string? Target = null)
{
    /// <summary>Gets the next step (null: the tour ends after this step).</summary>
    public string? Next { get; init; }

    /// <summary>Gets the answers of a choice step, the first one being the main answer.</summary>
    public TourChoice[]? Choices { get; init; }

    /// <summary>Gets the condition that completes an action step, checked on the page on screen.</summary>
    public Func<Page, bool>? Done { get; init; }

    /// <summary>Gets the navigation done when the step starts (e.g. switching tab).</summary>
    public Func<Task>? Enter { get; init; }

    /// <summary>Gets the choice of the real next step, for a step that only redirects.</summary>
    public Func<CourseStore, Task<string>>? Redirect { get; init; }

    /// <summary>Gets the value inserted in the text (as "{0}"), computed when the step is shown; null for a fixed text.</summary>
    public Func<SectionStore, Task<string>>? TextArgument { get; init; }

    /// <summary>Gets whether the tooltip goes to the top of the page (the step refers to the top bar).</summary>
    public bool Top { get; init; }
}
