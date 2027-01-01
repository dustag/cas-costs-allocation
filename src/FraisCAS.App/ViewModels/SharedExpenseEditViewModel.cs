using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Values entered in the shared expense form.</summary>
/// <param name="Label">Trimmed label, never empty.</param>
/// <param name="Amount">The amount in CHF, positive.</param>
/// <param name="PayerId">The person who paid.</param>
/// <param name="ForIds">The people the expense was for, at least one, in the order of the course.</param>
/// <param name="Date">The day of the expense, or null.</param>
/// <param name="Delete">true when the user chose to delete the expense; the other values are then the initial ones.</param>
public sealed record SharedExpenseFormResult(string Label, decimal Amount, Guid PayerId, List<Guid> ForIds, DateTime? Date, bool Delete = false);

/// <summary>A person of the course in the "for" list of the form, with its check box.</summary>
/// <param name="person">The person.</param>
/// <param name="isChecked">Whether the expense is for this person.</param>
/// <param name="changed">Called when the check box changes, to update the part per person.</param>
public partial class SharedMemberOption(Person person, bool isChecked, Action changed) : ObservableObject
{
    /// <summary>Gets the person.</summary>
    public Person Person { get; } = person;

    /// <summary>Gets the person's name.</summary>
    public string Name => Person.Name;

    /// <summary>Whether the expense is for this person.</summary>
    [ObservableProperty] private bool isChecked = isChecked;

    /// <summary>Updates the part per person when the box is ticked or unticked.</summary>
    /// <param name="value">The new value.</param>
    partial void OnIsCheckedChanged(bool value) => changed();

    /// <summary>Ticks or unticks the box (tap on the name).</summary>
    [RelayCommand]
    private void Toggle() => IsChecked = !IsChecked;
}

/// <summary>
/// View model of the shared expense form: what, how much, who paid, for whom (equal parts), and an optional date.
/// </summary>
public partial class SharedExpenseEditViewModel : ObservableObject
{
    /// <summary>Completed with the entered values on save or delete, or with null on cancel.</summary>
    private readonly TaskCompletionSource<SharedExpenseFormResult?> _result = new();

    /// <summary>Creates the form with the values of a shared expense.</summary>
    /// <param name="people">The people of the course, in their order.</param>
    /// <param name="expense">The shared expense to edit, or a new one with its default payer and people.</param>
    /// <param name="canDelete">Whether the form offers to delete the expense (an existing one).</param>
    public SharedExpenseEditViewModel(IReadOnlyList<Person> people, SharedExpense expense, bool canDelete)
    {
        CanDelete = canDelete;
        People = people.ToList();
        // Backing fields are set directly so that no change callback runs during construction.
        label = expense.Label;
        amountText = expense.Amount > 0 ? Money.FormatNumber(expense.Amount).Replace("’", "") : "";
        payer = People.FirstOrDefault(p => p.Id == expense.PayerId);
        date = expense.Date;
        foreach (var p in People)
            Members.Add(new SharedMemberOption(p, expense.ForIds.Contains(p.Id), OnMembersChanged));
        UpdatePerPerson();
    }

    /// <summary>Gets the people who can have paid.</summary>
    public List<Person> People { get; }

    /// <summary>Gets the people the expense can be for, with their check box.</summary>
    public ObservableCollection<SharedMemberOption> Members { get; } = [];

    /// <summary>Gets whether the form offers to delete the expense.</summary>
    public bool CanDelete { get; }

    /// <summary>Gets a task completed with the entered values, or with null when the form is cancelled or closed.</summary>
    public Task<SharedExpenseFormResult?> Result => _result.Task;

    /// <summary>What the expense was for (required).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string label;

    /// <summary>The amount as typed (required, positive).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string amountText;

    /// <summary>The person who paid (required).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private Person? payer;

    /// <summary>The day of the expense, or null.</summary>
    [ObservableProperty] private DateTime? date;

    /// <summary>The part of each person, e.g. "CHF 28.00 par personne"; empty while it cannot be computed.</summary>
    [ObservableProperty] private string perPersonText = "";

    /// <summary>Updates the part per person when the amount changes.</summary>
    /// <param name="value">The new amount text.</param>
    partial void OnAmountTextChanged(string value) => UpdatePerPerson();

    /// <summary>Called when a person is ticked or unticked.</summary>
    private void OnMembersChanged()
    {
        UpdatePerPerson();
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Computes the part of each person, unrounded like the settlement, shown to the centime.</summary>
    private void UpdatePerPerson()
    {
        var count = Members.Count(m => m.IsChecked);
        PerPersonText = Money.TryParse(AmountText, out var amount) && amount > 0 && count > 0
            ? T("Shared_PerPerson", Money.Format(Math.Round(amount / count, 2, MidpointRounding.AwayFromZero)))
            : "";
    }

    /// <summary>Ticks every person.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        foreach (var m in Members) m.IsChecked = true;
    }

    /// <summary>Unticks every person.</summary>
    [RelayCommand]
    private void SelectNone()
    {
        foreach (var m in Members) m.IsChecked = false;
    }

    /// <summary>Removes the date.</summary>
    [RelayCommand]
    private void ClearDate() => Date = null;

    /// <summary>Completes the form with the entered values.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        Money.TryParse(AmountText, out var amount);
        _result.TrySetResult(new SharedExpenseFormResult(Label.Trim(), amount, Payer!.Id,
            Members.Where(m => m.IsChecked).Select(m => m.Person.Id).ToList(), Date?.Date));
    }

    /// <summary>Tells whether the form can be saved: a label, a positive amount, a payer and at least one person.</summary>
    /// <returns>true if every required value is given.</returns>
    private bool CanSave() =>
        !string.IsNullOrWhiteSpace(Label) && Money.TryParse(AmountText, out var amount) && amount > 0
        && Payer is not null && Members.Any(m => m.IsChecked);

    /// <summary>Asks for confirmation, then completes the form with a deletion.</summary>
    /// <returns>A task that completes when the user answered.</returns>
    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (!await Dialogs.ConfirmAsync(T("Common_Delete"), T("Shared_RemoveConfirm", Label), T("Common_Delete"))) return;
        _result.TrySetResult(new SharedExpenseFormResult(Label, 0m, Guid.Empty, [], null, Delete: true));
    }

    /// <summary>Cancels the form.</summary>
    [RelayCommand]
    private void Cancel() => _result.TrySetResult(null);

    /// <summary>
    /// Cancels the form if it is closed without Save or Cancel (Android back button, iOS swipe): has no effect once a
    /// result is set.
    /// </summary>
    internal void OnClosed() => _result.TrySetResult(null);
}
