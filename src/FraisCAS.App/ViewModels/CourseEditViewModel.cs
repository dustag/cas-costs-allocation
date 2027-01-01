using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Core.Sharing;
using FraisCAS.Services;
using FraisCAS.Views;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Course entry: details, people (leaders / cars), cars and other expenses.</summary>
/// <param name="courses">The course store.</param>
/// <param name="sectionStore">The section store, used to list the sections to choose from.</param>
/// <param name="contacts">The service picking people from the address book.</param>
/// <param name="online">The online mode switch, which shows or hides the sharing menus.</param>
/// <param name="sync">The synchronisation of shared courses.</param>
public partial class CourseEditViewModel(CourseStore courses, SectionStore sectionStore, ContactPickerService contacts,
    OnlineService online, SyncService sync)
    : ObservableObject, IQueryAttributable, ISyncHost
{
    /// <summary>The course being edited (model updated live by the bindings).</summary>
    private Course _course = new();

    /// <summary>True while the course is being loaded, to ignore change callbacks triggered by the initial values.</summary>
    private bool _loading;

    /// <summary>Serializes saves so that two writes never race on the same file.</summary>
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    /// <summary>Cancels the pending delayed save when a newer change arrives.</summary>
    private CancellationTokenSource? _pendingSave;

    /// <summary>Delay before an automatic save, so that typing produces one write instead of one per key.</summary>
    private static readonly TimeSpan AutoSaveDelay = TimeSpan.FromMilliseconds(600);

    /// <summary>Gets all people of the course.</summary>
    public ObservableCollection<PersonItemViewModel> People { get; } = [];

    /// <summary>Gets the leaders of the course (subset of <see cref="People"/>), used as payers of leader expenses.</summary>
    public ObservableCollection<PersonItemViewModel> Leaders { get; } = [];

    /// <summary>Gets the car expenses.</summary>
    public ObservableCollection<ExpenseItemViewModel> Cars { get; } = [];

    /// <summary>Gets the expenses other than cars.</summary>
    public ObservableCollection<ExpenseItemViewModel> OtherExpenses { get; } = [];

    /// <summary>Gets the shared expenses (meals, café…), which any member can add.</summary>
    public ObservableCollection<SharedExpenseItem> SharedExpenses { get; } = [];

    /// <summary>Gets the sections the user can choose from.</summary>
    public ObservableCollection<Section> Sections { get; } = [];

    /// <summary>Gets the cost parameters copied into the course.</summary>
    public CostParameters Parameters => _course.Parameters;

    /// <summary>Title of the course.</summary>
    [ObservableProperty] private string title = "";

    /// <summary>Date of the course.</summary>
    [ObservableProperty] private DateTime? date = DateTime.Today; // DatePicker.Date is nullable since .NET 10

    /// <summary>Free-text notes.</summary>
    [ObservableProperty] private string notes = "";

    /// <summary>Section whose parameters apply to the course.</summary>
    [ObservableProperty] private Section? selectedSection;

    /// <summary>Formatted total of all expenses.</summary>
    [ObservableProperty] private string totalText = "";

    /// <summary>Formatted share of one participant (empty when there is no participant).</summary>
    [ObservableProperty] private string perParticipantText = "";

    /// <summary>Summary of the applied parameters (rate per km, overnight cap).</summary>
    [ObservableProperty] private string parametersText = "";

    /// <summary>Whether the course has at least one person.</summary>
    [ObservableProperty] private bool hasPeople;

    /// <summary>Whether the course has at least one car.</summary>
    [ObservableProperty] private bool hasCars;

    /// <summary>Whether the course has at least one expense other than a car.</summary>
    [ObservableProperty] private bool hasOtherExpenses;

    /// <summary>Last day of a course over several days; null for a one-day course.</summary>
    [ObservableProperty] private DateTime? endDate;

    /// <summary>Whether participants owe the contribution per day (technical course, Neuchâtel art. 9).</summary>
    [ObservableProperty] private bool participantContribution = true;

    /// <summary>Whether all payments go through the main leader, who then pays back those who advanced money.</summary>
    [ObservableProperty] private bool paymentsThroughLeader;

    /// <summary>Whether the section reimburses the leaders (shows the days and the contribution).</summary>
    [ObservableProperty] private bool isSectionReimbursing;

    /// <summary>Caption of the contribution checkbox, with the section's amount per day.</summary>
    [ObservableProperty] private string contributionText = "";

    /// <summary>Whether this phone may add shared expenses: always, unless the shared course is a local copy (revoked link).</summary>
    [ObservableProperty] private bool canAddShared = true;

    /// <summary>Whether the course has at least one shared expense.</summary>
    [ObservableProperty] private bool hasSharedExpenses;

    /// <summary>Formatted total of the shared expenses (e.g. "Dépenses partagées : CHF 102.50"); empty without any.</summary>
    [ObservableProperty] private string sharedTotalText = "";

    /// <summary>Whether this phone may change the course (always, unless it is a shared course read with a participant link).</summary>
    [ObservableProperty] private bool canEdit = true;

    /// <summary>Whether the course is shared through the online mode.</summary>
    [ObservableProperty] private bool isShared;

    /// <summary>Whether the people rows show the ⋮ menu (QR codes): online mode on and course editable.</summary>
    [ObservableProperty] private bool showShareMenu;

    /// <summary>Whether the people rows show the ✕ button: course editable without the ⋮ menu, which holds "Delete".</summary>
    [ObservableProperty] private bool showRemoveButtons = true;

    /// <summary>Sharing and synchronisation status of a shared course (e.g. "Course partagée · synchronisée à 14:32").</summary>
    [ObservableProperty] private string syncStatusText = "";

    /// <summary>Whether the pull-to-refresh indicator is shown.</summary>
    [ObservableProperty] private bool isRefreshing;

    /// <summary>Gets the course as currently edited (see <see cref="ISyncHost"/>).</summary>
    public Course Course => _course;

    /// <summary>Receives the Shell navigation parameters and loads the course given by "id".</summary>
    /// <param name="query">The navigation query parameters.</param>
    /// <remarks>async void is required by the <see cref="IQueryAttributable"/> signature.</remarks>
    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("id", out var raw) || !Guid.TryParse(raw?.ToString(), out var id)) return;
        // Shell calls this again with the same query when the page reappears (e.g. after the modal person
        // form is closed). Reloading would rebuild the lists from disk and drop edits made on the old items.
        if (_loadedId == id) return;
        _loadedId = id;
        try
        {
            await LoadAsync(id);
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void: a storage error must not close the app
        }
    }

    /// <summary>Identifier of the course already loaded in this view model, or null before the first load.</summary>
    private Guid? _loadedId;

    /// <summary>Loads a course (or starts a new one with this identifier) and fills the collections.</summary>
    /// <param name="id">The course identifier.</param>
    /// <returns>A task that completes when the course is loaded and the totals are computed.</returns>
    private async Task LoadAsync(Guid id)
    {
        var course = await courses.GetAsync(id) ?? new Course { Id = id };
        Sections.Clear();
        foreach (var s in await sectionStore.GetAllAsync()) Sections.Add(s);
        Fill(course);
    }

    /// <summary>Shows a course: copies its values to the properties and rebuilds the lists.</summary>
    /// <param name="course">The course.</param>
    private void Fill(Course course)
    {
        _loading = true;
        _course = course;
        // Before the items are built: they read the edit right of the course.
        UpdateSharingState();

        Title = _course.Title;
        Date = _course.Date;
        Notes = _course.Notes ?? "";
        EndDate = _course.EndDate;
        ParticipantContribution = _course.ParticipantContribution;
        PaymentsThroughLeader = _course.PaymentsThroughLeader;
        SelectedSection = Sections.FirstOrDefault(s => s.Id == _course.SectionId);

        People.Clear();
        Leaders.Clear();
        foreach (var p in _course.People)
        {
            var vm = new PersonItemViewModel(p, this);
            People.Add(vm);
            if (p.IsLeader) Leaders.Add(vm);
        }

        // People must be loaded first: expense items resolve their payer from People.
        Cars.Clear();
        OtherExpenses.Clear();
        foreach (var e in _course.Expenses)
        {
            var vm = new ExpenseItemViewModel(e, this);
            (e is CarExpense ? Cars : OtherExpenses).Add(vm);
        }
        SyncCarFlags();

        _loading = false;
        Recalculate();
    }

    // ----- Shared expenses -----

    /// <summary>Rebuilds the list of shared expenses from the course and the settlement (names, rights, warnings).</summary>
    /// <param name="settlement">The settlement just computed, which resolves the payer and the people of each expense.</param>
    private void RefreshSharedExpenses(Settlement settlement)
    {
        var lines = settlement.SharedLines.ToDictionary(l => l.Expense.Id);
        SharedExpenses.Clear();
        foreach (var e in _course.SharedExpenses)
        {
            lines.TryGetValue(e.Id, out var line);
            var payer = line?.Payer?.Name ?? T("Shared_NoPayer");
            var members = line?.Members ?? [];
            var forText = members.Count == _course.People.Count && members.Count > 0
                ? null
                : members.Count <= 3 ? string.Join(", ", members.Select(m => m.Name)) : T("Shared_Count", members.Count);
            var detail = forText is null ? T("Shared_DetailEveryone", payer) : T("Shared_Detail", payer, forText);
            // Someone else's expense, on a shared course: say who added it (the one to ask for a change).
            if (_course.Sharing is not null && e.AuthorId is { } author && author != SharedExpenseSync.Me(_course)?.Id
                && _course.People.FirstOrDefault(p => p.Id == author) is { } by)
                detail += " · " + T("Shared_AddedBy", by.Name);
            SharedExpenses.Add(new SharedExpenseItem(e, string.IsNullOrWhiteSpace(e.Label) ? "?" : e.Label,
                Money.Format(e.Amount), detail, SharedExpenseSync.CanChange(_course, e),
                line is null || line.Payer is null || line.Members.Count == 0));
        }
        HasSharedExpenses = SharedExpenses.Count > 0;
        SharedTotalText = HasSharedExpenses ? T("Shared_Total", Money.Format(settlement.SharedTotal)) : "";
    }

    /// <summary>Opens the form for a new shared expense: paid by this phone's person (or the first CdC), for everyone.</summary>
    /// <returns>A task that completes when the form is closed.</returns>
    [RelayCommand]
    private async Task AddSharedExpenseAsync()
    {
        if (!CanAddShared || _course.People.Count == 0) return;
        var me = SharedExpenseSync.Me(_course);
        var expense = new SharedExpense
        {
            PayerId = (me ?? _course.People.FirstOrDefault(p => p.IsLeader) ?? _course.People[0]).Id,
            ForIds = _course.People.Select(p => p.Id).ToList(),
            // The server records the author from the token; set here too so the rights hold before it answers.
            AuthorId = me?.Id,
        };
        var form = await SharedExpensePage.ShowAsync(_course.People, expense, isNew: true);
        if (form is null || form.Delete) return;
        Apply(expense, form);
        _course.SharedExpenses.Add(expense);
        Recalculate();
    }

    /// <summary>Opens the form of a shared expense this phone may change; explains who can change it otherwise.</summary>
    /// <param name="item">The shared expense.</param>
    /// <returns>A task that completes when the form is closed.</returns>
    [RelayCommand]
    private async Task EditSharedExpenseAsync(SharedExpenseItem item)
    {
        if (!item.CanChange)
        {
            await Dialogs.AlertAsync(item.Title, T("Shared_ReadOnly"));
            return;
        }
        var form = await SharedExpensePage.ShowAsync(_course.People, item.Expense, isNew: false);
        if (form is null) return;
        // The course may have been reloaded from the server while the form was open: find the expense again.
        var current = _course.SharedExpenses.FirstOrDefault(e => e.Id == item.Expense.Id);
        if (current is null) return; // deleted by a CdC in the meantime
        if (form.Delete) _course.SharedExpenses.Remove(current);
        else Apply(current, form);
        Recalculate();
    }

    /// <summary>Copies the values of the form to a shared expense.</summary>
    /// <param name="expense">The shared expense.</param>
    /// <param name="form">The values entered.</param>
    private static void Apply(SharedExpense expense, SharedExpenseFormResult form)
    {
        expense.Label = form.Label;
        expense.Amount = form.Amount;
        expense.PayerId = form.PayerId;
        expense.ForIds = form.ForIds;
        expense.Date = form.Date;
    }

    // ----- Shared course -----

    /// <summary>Starts the synchronisation of a shared course while its page is visible.</summary>
    public void OnAppearing()
    {
        online.ModeChanged += OnOnlineModeChanged;
        sync.StateChanged += OnSyncStateChanged;
        UpdateSharingState();
        sync.Attach(this);
    }

    /// <summary>Stops the synchronisation when the page is left.</summary>
    public void OnDisappearing()
    {
        online.ModeChanged -= OnOnlineModeChanged;
        sync.StateChanged -= OnSyncStateChanged;
        sync.Detach(this);
    }

    /// <summary>Shows or hides the sharing menus when the online mode is switched in the settings.</summary>
    /// <param name="sender">The online service.</param>
    /// <param name="e">The event data.</param>
    private void OnOnlineModeChanged(object? sender, EventArgs e) => UpdateSharingState();

    /// <summary>Updates the status line, and the whole page when the edit right changed (role changed on the server).</summary>
    /// <param name="sender">The synchronisation service.</param>
    /// <param name="id">The course whose state changed.</param>
    private void OnSyncStateChanged(object? sender, Guid id)
    {
        if (id != _course.Id) return;
        // The items read the edit right when they are built: rebuild them when it changed.
        if (CanEdit != SyncService.CanEdit(_course)) Fill(_course);
        else UpdateSharingState();
    }

    /// <summary>Computes the edit right, the visibility of the menus and the status line from the sharing state.</summary>
    private void UpdateSharingState()
    {
        CanEdit = SyncService.CanEdit(_course);
        CanAddShared = SharedExpenseSync.CanAdd(_course);
        IsShared = _course.Sharing is not null;
        ShowShareMenu = CanEdit && online.IsEnabled;
        ShowRemoveButtons = CanEdit && !ShowShareMenu;
        SyncStatusText = StatusText();
    }

    /// <summary>Builds the status line of a shared course.</summary>
    /// <returns>The text, or empty for a course of this phone only.</returns>
    private string StatusText()
    {
        if (_course.Sharing is not { } s) return "";
        if (s.Detached) return T("Sync_StatusDetached");
        var role = T(CanEdit ? "Sync_StatusShared" : "Sync_StatusReader");
        var pending = SyncService.HasUnsentChanges(_course) || SyncService.HasUnsentShared(_course);
        var state = !online.IsEnabled ? T("Sync_StatusModeOff")
            : sync.GetState(_course.Id) == SyncState.Offline ? T(pending ? "Sync_StatusPending" : "Sync_StatusOffline")
            : pending ? T("Sync_StatusPending")
            : s.LastSync is { } at ? T("Sync_StatusAt", at.ToString("t", Instance.Culture))
            : "";
        return state.Length == 0 ? role : $"{role} · {state}";
    }

    /// <summary>Writes the pending changes to the course file (see <see cref="ISyncHost"/>).</summary>
    /// <returns>A task that completes when the course is saved.</returns>
    public async Task FlushAsync()
    {
        _pendingSave?.Cancel();
        await SaveAsync();
    }

    /// <summary>Shows the version of the course received from the server (see <see cref="ISyncHost"/>).</summary>
    /// <param name="course">The new version.</param>
    public void Reload(Course course)
    {
        _pendingSave?.Cancel(); // the received version is already saved
        Fill(course);
    }

    /// <summary>Fetches the changes of the other members now (pull-to-refresh).</summary>
    /// <returns>A task that completes when the exchange is over.</returns>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            await sync.RefreshAsync();
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    /// <summary>Shows the actions of a person of an online course: QR code, new QR code, delete.</summary>
    /// <param name="person">The person.</param>
    /// <returns>A task that completes when the chosen action is done.</returns>
    [RelayCommand]
    private async Task PersonMenuAsync(PersonItemViewModel person)
    {
        string qr = T("People_ShowQr"), renew = T("People_NewQr"), delete = T("Common_Delete");
        var hasLink = person.Person.ShareId is { } id && _course.Sharing?.PersonTokens.ContainsKey(id) == true;
        var choice = await Dialogs.ChooseAsync(person.Name, delete, hasLink ? [qr, renew] : [qr]);
        if (choice == qr) await ShowQrAsync(person, renew: false);
        else if (choice == renew) await ShowQrAsync(person, renew: true);
        else if (choice == delete) await RemovePersonAsync(person);
    }

    /// <summary>
    /// Shows the QR code of a person, putting the course online first (after confirmation) when it is not shared yet.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="renew">true to replace the person's link: their previous code stops working.</param>
    /// <returns>A task that completes when the QR page is shown or the user was told why not.</returns>
    private async Task ShowQrAsync(PersonItemViewModel person, bool renew)
    {
        if (_course.Sharing is null &&
            !await Dialogs.ConfirmAsync(T("Sync_ShareTitle"), T("Sync_ShareText"), T("Sync_ShareAccept")))
            return;
        if (renew && !await Dialogs.ConfirmAsync(T("People_NewQr"), T("People_NewQrConfirm", person.Name), T("People_NewQrAccept")))
            return;

        Core.Sharing.ShareLink? link;
        try
        {
            link = renew ? await sync.RenewLinkAsync(_course, person.Person.Id) : await sync.GetLinkAsync(_course, person.Person.Id);
        }
        catch (OnlineException ex)
        {
            if (ex.Failure != OnlineFailure.Revoked) // revoked: the synchronisation already told the user
                await Dialogs.AlertAsync(T("People_ShowQr"), T(ex.Failure == OnlineFailure.Offline ? "Sync_Offline" : "Sync_Failed"));
            return;
        }
        if (link is null) return;
        // The course may have been reloaded (merge): look the person up again for the current CdC flag.
        var current = _course.People.FirstOrDefault(p => p.Id == person.Person.Id) ?? person.Person;
        await ShareQrPage.ShowAsync(current.Name, current.IsLeader, link.ToUri(OnlineApi.BaseUri));
    }

    /// <summary>Offers to call, text or e-mail a person (read-only course: tapping a person does not edit them).</summary>
    /// <param name="person">The person.</param>
    /// <returns>A task that completes when the chosen app is open or the user cancelled.</returns>
    private async Task ContactPersonAsync(PersonItemViewModel person)
    {
        string? phone = person.Person.Phone, email = person.Person.Email;
        string call = T("People_Call"), sms = T("People_Sms"), mail = T("People_Email");
        var options = new List<string>();
        if (!string.IsNullOrWhiteSpace(phone)) { options.Add(call); options.Add(sms); }
        if (!string.IsNullOrWhiteSpace(email)) options.Add(mail);
        if (options.Count == 0) return;

        var choice = await Dialogs.ChooseAsync(person.Name, null, options.ToArray());
        try
        {
            if (choice == call) PhoneDialer.Default.Open(phone!);
            else if (choice == sms) await Sms.Default.ComposeAsync(new SmsMessage("", phone!));
            else if (choice == mail) await Email.Default.ComposeAsync(new EmailMessage { To = [email!] });
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or NotImplementedException or NotSupportedException or ArgumentException)
        {
            // No phone or mail app (tablet, emulator): nothing to open.
            MauiProgram.LogCrash(ex);
            await Dialogs.AlertAsync(person.Name, T("People_ContactUnavailable"));
        }
    }

    // ----- Details -----

    /// <summary>Copies the new title to the model.</summary>
    /// <param name="value">The new title.</param>
    partial void OnTitleChanged(string value) { _course.Title = value; ScheduleSave(); }

    /// <summary>Copies the new date to the model (today if the picker is cleared).</summary>
    /// <param name="value">The new date.</param>
    partial void OnDateChanged(DateTime? value)
    {
        _course.Date = value ?? DateTime.Today;
        // Moving the start onto or past the end date makes it a one-day course again.
        if (EndDate is { } end && end.Date <= _course.Date.Date) EndDate = null;
        Recalculate();
    }

    /// <summary>Copies the new notes to the model.</summary>
    /// <param name="value">The new notes.</param>
    partial void OnNotesChanged(string value) { _course.Notes = value; ScheduleSave(); }

    /// <summary>
    /// Copies the end date to the model. An end date on or before the start date is cleared: the course is then a
    /// one-day course. The number of days changes the participants' contribution (Neuchâtel art. 6.2), so the totals
    /// are recomputed.
    /// </summary>
    /// <param name="value">The chosen end date, or null.</param>
    partial void OnEndDateChanged(DateTime? value)
    {
        if (value is { } end && end.Date <= _course.Date.Date)
        {
            EndDate = null; // re-enters this method with null
            return;
        }
        _course.EndDate = value?.Date;
        Recalculate();
    }

    /// <summary>Removes the end date, making the course a one-day course.</summary>
    [RelayCommand]
    private void ClearEndDate() => EndDate = null;

    /// <summary>Copies the contribution flag to the model and recomputes.</summary>
    /// <param name="value">The new value.</param>
    partial void OnParticipantContributionChanged(bool value) { _course.ParticipantContribution = value; Recalculate(); }

    /// <summary>Toggles the contribution flag (tap on its caption).</summary>
    [RelayCommand]
    private void ToggleParticipantContribution() => ParticipantContribution = !ParticipantContribution;

    /// <summary>Copies the "payments through the main leader" flag to the model and saves.</summary>
    /// <param name="value">The new value.</param>
    partial void OnPaymentsThroughLeaderChanged(bool value) { _course.PaymentsThroughLeader = value; Recalculate(); }

    /// <summary>Toggles the "payments through the main leader" flag (tap on its caption).</summary>
    [RelayCommand]
    private void TogglePaymentsThroughLeader() => PaymentsThroughLeader = !PaymentsThroughLeader;

    /// <summary>
    /// Applies the parameters of a newly chosen section. Selecting the same section again (or the
    /// initial selection while loading) keeps the course's own copy of the parameters.
    /// </summary>
    /// <param name="value">The selected section.</param>
    partial void OnSelectedSectionChanged(Section? value)
    {
        if (!_loading && value is not null && value.Id != _course.SectionId)
            _course.ApplySection(value); // new copy of the section parameters
        Recalculate();
    }

    /// <summary>Reloads the current section parameters (if they changed since the course was created).</summary>
    [RelayCommand]
    private void ReloadSectionParameters()
    {
        if (SelectedSection is null) return;
        _course.ApplySection(SelectedSection);
        Recalculate();
    }

    // ----- People -----

    /// <summary>Opens the person form (name, phone, e-mail) and adds the person entered.</summary>
    /// <returns>A task that completes when the form is closed.</returns>
    [RelayCommand]
    private async Task AddPersonAsync()
    {
        var form = await PersonEditPage.ShowAsync(T("People_Add"));
        if (form is not null) AddPerson(new Person { Name = form.Name, Phone = form.Phone, Email = form.Email });
    }

    /// <summary>Adds a person picked from the address book, unless a person with the same name already exists.</summary>
    /// <returns>A task that completes when the person is added or an alert has been shown.</returns>
    [RelayCommand]
    private async Task AddFromContactsAsync()
    {
        try
        {
            var person = await contacts.PickAsync();
            if (person is null) return;
            var existing = People.FirstOrDefault(p => string.Equals(p.Name, person.Name, StringComparison.CurrentCultureIgnoreCase));
            if (existing is not null)
            {
                // Same name already in the course (typically typed by hand): complete its missing phone/e-mail
                // instead of adding a duplicate. Leader/car flags and existing values are left untouched.
                if (existing.CompleteContact(person.Phone, person.Email))
                {
                    ScheduleSave();
                    await Dialogs.AlertAsync(T("People_Add"), T("People_ContactCompleted", existing.Name));
                }
                else
                {
                    await Dialogs.AlertAsync(T("People_Add"), T("People_AlreadyThere", person.Name));
                }
                return;
            }
            AddPerson(person);
        }
        // The contacts picker is not implemented on every platform/device: report it instead of crashing.
        catch (Exception ex) when (ex is FeatureNotSupportedException or NotImplementedException or NotSupportedException)
        {
            await Dialogs.AlertAsync(T("People_FromContacts"), T("People_ContactsUnavailable"));
        }
        catch (Exception ex)
        {
            // Any other failure of the platform picker must not crash the app (commands rethrow on the UI thread).
            MauiProgram.LogCrash(ex);
            await Dialogs.AlertAsync(T("People_FromContacts"), T("People_ContactsUnavailable"));
        }
    }

    /// <summary>Adds a person to the course and to the lists.</summary>
    /// <param name="person">The person to add.</param>
    private void AddPerson(Person person)
    {
        // The first person entered is usually the tour leader.
        person.IsLeader = People.Count == 0;
        _course.People.Add(person);
        var vm = new PersonItemViewModel(person, this);
        People.Add(vm);
        if (person.IsLeader) Leaders.Add(vm);
        Recalculate();
    }

    /// <summary>Opens the person form to change a person's name, phone and e-mail; on a read-only course, offers to contact them.</summary>
    /// <param name="person">The person to edit.</param>
    /// <returns>A task that completes when the form is closed.</returns>
    [RelayCommand]
    private async Task EditPersonAsync(PersonItemViewModel person)
    {
        if (!CanEdit)
        {
            await ContactPersonAsync(person);
            return;
        }
        var form = await PersonEditPage.ShowAsync(T("People_Rename"), person.Name, person.Person.Phone, person.Person.Email);
        if (form is null) return;
        person.Name = form.Name;
        person.SetContact(form.Phone, form.Email);
        ScheduleSave();
    }

    /// <summary>
    /// Removes a person after confirmation, together with their car; other expenses they paid
    /// are kept but lose their payer.
    /// </summary>
    /// <param name="person">The person to remove.</param>
    /// <returns>A task that completes when the person is removed or the user cancelled.</returns>
    [RelayCommand]
    private async Task RemovePersonAsync(PersonItemViewModel person)
    {
        if (!await Dialogs.ConfirmAsync(T("Common_Delete"), T("People_RemoveConfirm", person.Name), T("Common_Delete")))
            return;

        foreach (var car in Cars.Where(c => c.Expense.PayerId == person.Person.Id).ToList()) RemoveExpense(car);
        foreach (var e in OtherExpenses.Where(e => e.Expense.PayerId == person.Person.Id)) e.Payer = null;

        _course.People.Remove(person.Person);
        People.Remove(person);
        Leaders.Remove(person);
        Recalculate();
    }

    /// <summary>Called when a person's name changes, to refresh the expense titles showing it.</summary>
    internal void OnPeopleChanged()
    {
        foreach (var e in Cars.Concat(OtherExpenses)) e.Refresh();
        if (!_loading) RefreshSharedExpenses(SettlementCalculator.Compute(_course));
    }

    /// <summary>Called when a person's leader flag changes: updates <see cref="Leaders"/> and the totals.</summary>
    /// <param name="person">The person whose flag changed.</param>
    internal void OnLeaderChanged(PersonItemViewModel person)
    {
        if (_loading) return;
        if (person.IsLeader && !Leaders.Contains(person)) Leaders.Add(person);
        if (!person.IsLeader) Leaders.Remove(person);
        Recalculate();
    }

    /// <summary>Ticking "car" adds the person's car; unticking removes it.</summary>
    /// <param name="person">The person whose car flag changed.</param>
    /// <param name="hasCar">The new value of the flag.</param>
    internal void OnHasCarChanged(PersonItemViewModel person, bool hasCar)
    {
        if (_loading) return;
        var existing = Cars.Where(c => c.Expense.PayerId == person.Person.Id).ToList();
        if (hasCar && existing.Count == 0)
        {
            var car = new CarExpense { PayerId = person.Person.Id };
            _course.Expenses.Add(car);
            Cars.Add(new ExpenseItemViewModel(car, this));
        }
        else if (!hasCar)
        {
            foreach (var c in existing) RemoveExpense(c);
        }
        Recalculate();
    }

    /// <summary>Updates every person's "car" checkbox from the car list, without adding or removing cars.</summary>
    private void SyncCarFlags()
    {
        foreach (var p in People)
            p.SetHasCarSilently(Cars.Any(c => c.Expense.PayerId == p.Person.Id));
    }

    // ----- Expenses -----

    /// <summary>Asks for the kind of expense and adds it (cars are added through the people's "car" checkbox).</summary>
    /// <returns>A task that completes when the expense is added or the user cancelled.</returns>
    [RelayCommand]
    private async Task AddExpenseAsync()
    {
        var kinds = new[] { ExpenseKind.LeaderOvernight, ExpenseKind.LeaderPublicTransport, ExpenseKind.LeaderLift, ExpenseKind.Guide, ExpenseKind.Other };
        var choice = await Dialogs.ChooseAsync(T("Expenses_Add"), null, kinds.Select(ExpenseItemViewModel.KindName).ToArray());
        if (choice is null) return;
        // The action sheet returns the button text: map it back to the kind.
        var kind = kinds.First(k => ExpenseItemViewModel.KindName(k) == choice);

        Expense expense = kind switch
        {
            ExpenseKind.LeaderOvernight => new LeaderOvernightExpense { Nights = 1 },
            ExpenseKind.LeaderPublicTransport => new LeaderPublicTransportExpense(),
            ExpenseKind.LeaderLift => new LeaderLiftExpense(),
            ExpenseKind.Guide => new GuideExpense(),
            _ => new OtherExpense(),
        };
        // Default payer: the first leader (they usually advance the costs).
        expense.PayerId = (Leaders.FirstOrDefault() ?? People.FirstOrDefault())?.Person.Id;

        _course.Expenses.Add(expense);
        OtherExpenses.Add(new ExpenseItemViewModel(expense, this));
        Recalculate();
    }

    /// <summary>Removes an expense after confirmation.</summary>
    /// <param name="item">The expense to remove.</param>
    /// <returns>A task that completes when the expense is removed or the user cancelled.</returns>
    [RelayCommand]
    private async Task RemoveExpenseAsync(ExpenseItemViewModel item)
    {
        if (!await Dialogs.ConfirmAsync(T("Common_Delete"), T("Expenses_RemoveConfirm", item.Title), T("Common_Delete")))
            return;
        RemoveExpense(item);
        Recalculate();
    }

    /// <summary>Removes an expense from the course and the lists, and updates the "car" checkboxes.</summary>
    /// <param name="item">The expense to remove.</param>
    private void RemoveExpense(ExpenseItemViewModel item)
    {
        _course.Expenses.Remove(item.Expense);
        Cars.Remove(item);
        OtherExpenses.Remove(item);
        SyncCarFlags();
    }

    // ----- Computation / navigation -----

    /// <summary>Recomputes the totals and summary texts, and refreshes every expense item.</summary>
    public void Recalculate()
    {
        if (_loading) return;

        var settlement = SettlementCalculator.Compute(_course);
        TotalText = Money.Format(settlement.Total);
        PerParticipantText = ParameterTexts.PerParticipant(settlement, Parameters.RoundingStep);

        var p = Parameters;
        ParametersText = ParameterTexts.Summary(p);
        IsSectionReimbursing = p.SectionReimbursesLeaders;
        ContributionText = T("Course_Contribution", Money.Format(p.ContributionPerDay), _course.Days);

        HasPeople = People.Count > 0;
        HasCars = Cars.Count > 0;
        HasOtherExpenses = OtherExpenses.Count > 0;
        foreach (var e in Cars.Concat(OtherExpenses)) e.Refresh();
        RefreshSharedExpenses(settlement);

        // Every change goes through here: persist it, since mobile apps can be killed without
        // ever leaving the page (saving only in OnDisappearing lost data).
        ScheduleSave();
    }

    /// <summary>Saves the course shortly after the last change (debounced), ignoring errors of a cancelled save.</summary>
    private async void ScheduleSave()
    {
        if (_loading) return;
        _pendingSave?.Cancel();
        var cts = _pendingSave = new CancellationTokenSource();
        try
        {
            await Task.Delay(AutoSaveDelay, cts.Token);
            await SaveAsync();
        }
        catch (OperationCanceledException)
        {
            // A newer change rescheduled the save.
        }
        catch (Exception ex)
        {
            // async void: never let a storage error crash the app; it is retried on the next change.
            MauiProgram.LogCrash(ex);
        }
    }

    /// <summary>
    /// Saves the course (ignored while loading and for a local copy of a revoked course) and schedules its sending when
    /// it is shared.
    /// </summary>
    /// <returns>A task that completes when the course is saved.</returns>
    public async Task SaveAsync()
    {
        // A participant can only change shared expenses (the rest of the page is disabled), so saving writes just those;
        // a local copy of a revoked course no longer changes at all.
        if (_loading || !(CanEdit || CanAddShared)) return;
        await _saveLock.WaitAsync();
        try
        {
            // Save order: cars, then other expenses, as on screen.
            _course.Expenses = Cars.Concat(OtherExpenses).Select(e => e.Expense).ToList();
            await courses.SaveAsync(_course);
        }
        finally
        {
            _saveLock.Release();
        }
        // A change to a shared course is sent to the others shortly after (shared expenses by every member).
        sync.SchedulePush(_course);
        SyncStatusText = StatusText();
    }

    /// <summary>Saves the course and navigates to its settlement.</summary>
    /// <returns>A task that completes when the navigation is done.</returns>
    [RelayCommand]
    private async Task ShowSettlementAsync()
    {
        await SaveAsync();
        await Shell.Current.GoToAsync($"settlement?id={_course.Id}");
    }
}
