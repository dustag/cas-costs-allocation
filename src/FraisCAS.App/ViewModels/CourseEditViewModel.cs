using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Saisie d'une course : infos, personnes (chefs / voitures), voitures et autres frais.</summary>
public partial class CourseEditViewModel(CourseStore courses, SectionStore sectionStore, ContactPickerService contacts)
    : ObservableObject, IQueryAttributable
{
    private Course _course = new();
    private bool _loading;

    public ObservableCollection<PersonItemViewModel> People { get; } = [];
    public ObservableCollection<PersonItemViewModel> Leaders { get; } = [];
    public ObservableCollection<ExpenseItemViewModel> Cars { get; } = [];
    public ObservableCollection<ExpenseItemViewModel> OtherExpenses { get; } = [];
    public ObservableCollection<Section> Sections { get; } = [];

    public CostParameters Parameters => _course.Parameters;

    [ObservableProperty] private string title = "";
    [ObservableProperty] private DateTime? date = DateTime.Today; // DatePicker.Date est nullable depuis .NET 10
    [ObservableProperty] private string notes = "";
    [ObservableProperty] private Section? selectedSection;
    [ObservableProperty] private string totalText = "";
    [ObservableProperty] private string perParticipantText = "";
    [ObservableProperty] private string parametersText = "";
    [ObservableProperty] private bool hasPeople;
    [ObservableProperty] private bool hasCars;
    [ObservableProperty] private bool hasOtherExpenses;

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("id", out var raw) && Guid.TryParse(raw?.ToString(), out var id))
            await LoadAsync(id);
    }

    private async Task LoadAsync(Guid id)
    {
        _loading = true;
        _course = await courses.GetAsync(id) ?? new Course { Id = id };

        Sections.Clear();
        foreach (var s in await sectionStore.GetAllAsync()) Sections.Add(s);

        Title = _course.Title;
        Date = _course.Date;
        Notes = _course.Notes ?? "";
        SelectedSection = Sections.FirstOrDefault(s => s.Id == _course.SectionId);

        People.Clear();
        Leaders.Clear();
        foreach (var p in _course.People)
        {
            var vm = new PersonItemViewModel(p, this);
            People.Add(vm);
            if (p.IsLeader) Leaders.Add(vm);
        }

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

    // ----- Infos -----

    partial void OnTitleChanged(string value) => _course.Title = value;
    partial void OnDateChanged(DateTime? value) => _course.Date = value ?? DateTime.Today;
    partial void OnNotesChanged(string value) => _course.Notes = value;

    partial void OnSelectedSectionChanged(Section? value)
    {
        if (!_loading && value is not null && value.Id != _course.SectionId)
            _course.ApplySection(value); // nouvelle copie des paramètres de la section
        Recalculate();
    }

    /// <summary>Recharge les paramètres actuels de la section (s'ils ont changé depuis la création de la course).</summary>
    [RelayCommand]
    private void ReloadSectionParameters()
    {
        if (SelectedSection is null) return;
        _course.ApplySection(SelectedSection);
        Recalculate();
    }

    // ----- Personnes -----

    [RelayCommand]
    private async Task AddPersonAsync()
    {
        var name = await Dialogs.PromptAsync(T("People_Add"), T("People_NamePrompt"));
        if (name is not null) AddPerson(new Person { Name = name });
    }

    [RelayCommand]
    private async Task AddFromContactsAsync()
    {
        try
        {
            var person = await contacts.PickAsync();
            if (person is null) return;
            if (People.Any(p => string.Equals(p.Name, person.Name, StringComparison.CurrentCultureIgnoreCase)))
            {
                await Dialogs.AlertAsync(T("People_Add"), T("People_AlreadyThere", person.Name));
                return;
            }
            AddPerson(person);
        }
        catch (PermissionException)
        {
            await Dialogs.AlertAsync(T("People_FromContacts"), T("People_ContactsDenied"));
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or NotImplementedException or NotSupportedException)
        {
            await Dialogs.AlertAsync(T("People_FromContacts"), T("People_ContactsUnavailable"));
        }
    }

    private void AddPerson(Person person)
    {
        // La première personne saisie est en général le chef de course.
        person.IsLeader = People.Count == 0;
        _course.People.Add(person);
        var vm = new PersonItemViewModel(person, this);
        People.Add(vm);
        if (person.IsLeader) Leaders.Add(vm);
        Recalculate();
    }

    [RelayCommand]
    private async Task EditPersonAsync(PersonItemViewModel person)
    {
        var name = await Dialogs.PromptAsync(T("People_Rename"), T("People_NamePrompt"), person.Name);
        if (name is not null) person.Name = name;
    }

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

    internal void OnPeopleChanged()
    {
        foreach (var e in Cars.Concat(OtherExpenses)) e.Refresh();
    }

    internal void OnLeaderChanged(PersonItemViewModel person)
    {
        if (_loading) return;
        if (person.IsLeader && !Leaders.Contains(person)) Leaders.Add(person);
        if (!person.IsLeader) Leaders.Remove(person);
        Recalculate();
    }

    /// <summary>Cocher « voiture » ajoute la voiture de la personne ; décocher la retire.</summary>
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

    private void SyncCarFlags()
    {
        foreach (var p in People)
            p.SetHasCarSilently(Cars.Any(c => c.Expense.PayerId == p.Person.Id));
    }

    // ----- Frais -----

    [RelayCommand]
    private async Task AddExpenseAsync()
    {
        var kinds = new[] { ExpenseKind.LeaderOvernight, ExpenseKind.LeaderPublicTransport, ExpenseKind.Guide, ExpenseKind.Other };
        var choice = await Dialogs.ChooseAsync(T("Expenses_Add"), null, kinds.Select(ExpenseItemViewModel.KindName).ToArray());
        if (choice is null) return;
        var kind = kinds.First(k => ExpenseItemViewModel.KindName(k) == choice);

        Expense expense = kind switch
        {
            ExpenseKind.LeaderOvernight => new LeaderOvernightExpense { Nights = 1 },
            ExpenseKind.LeaderPublicTransport => new LeaderPublicTransportExpense(),
            ExpenseKind.Guide => new GuideExpense(),
            _ => new OtherExpense(),
        };
        // Payeur par défaut : le premier chef de course (c'est souvent lui qui avance les frais).
        expense.PayerId = (Leaders.FirstOrDefault() ?? People.FirstOrDefault())?.Person.Id;

        _course.Expenses.Add(expense);
        OtherExpenses.Add(new ExpenseItemViewModel(expense, this));
        Recalculate();
    }

    [RelayCommand]
    private async Task RemoveExpenseAsync(ExpenseItemViewModel item)
    {
        if (!await Dialogs.ConfirmAsync(T("Common_Delete"), T("Expenses_RemoveConfirm", item.Title), T("Common_Delete")))
            return;
        RemoveExpense(item);
        Recalculate();
    }

    private void RemoveExpense(ExpenseItemViewModel item)
    {
        _course.Expenses.Remove(item.Expense);
        Cars.Remove(item);
        OtherExpenses.Remove(item);
        SyncCarFlags();
    }

    // ----- Calcul / navigation -----

    public void Recalculate()
    {
        if (_loading) return;

        var settlement = SettlementCalculator.Compute(_course);
        TotalText = Money.Format(settlement.Total);
        var participantShare = settlement.Balances.Where(b => !b.Person.IsLeader).Select(b => b.Share).DefaultIfEmpty(0).Max();
        PerParticipantText = settlement.ParticipantCount > 0
            ? T("Course_PerParticipant", Money.Format(Money.Round(participantShare, Parameters.RoundingStep)))
            : "";

        var p = Parameters;
        ParametersText = T("Course_ParametersSummary", Money.FormatNumber(p.RatePerKm),
            p.MaxOvernightPerNight > 0 ? Money.FormatNumber(p.MaxOvernightPerNight) : T("Common_NoLimit"));

        HasPeople = People.Count > 0;
        HasCars = Cars.Count > 0;
        HasOtherExpenses = OtherExpenses.Count > 0;
        foreach (var e in Cars.Concat(OtherExpenses)) e.Refresh();
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        if (_loading) return;
        // Ordre de sauvegarde : voitures puis autres frais, comme à l'écran.
        _course.Expenses = Cars.Concat(OtherExpenses).Select(e => e.Expense).ToList();
        await courses.SaveAsync(_course);
    }

    [RelayCommand]
    private async Task ShowSettlementAsync()
    {
        await SaveAsync();
        await Shell.Current.GoToAsync($"settlement?id={_course.Id}");
    }
}
