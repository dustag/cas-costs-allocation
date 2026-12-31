using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FraisCAS.Core.Models;

namespace FraisCAS.ViewModels;

/// <summary>A person in the course edit page, with their leader and car checkboxes.</summary>
public partial class PersonItemViewModel : ObservableObject
{
    /// <summary>The course view model to notify of changes.</summary>
    private readonly CourseEditViewModel _owner;

    /// <summary>Creates the item for a person.</summary>
    /// <param name="person">The person model.</param>
    /// <param name="owner">The course view model to notify of changes.</param>
    public PersonItemViewModel(Person person, CourseEditViewModel owner)
    {
        Person = person;
        _owner = owner;
        CanEdit = owner.CanEdit;
        // Backing fields are set directly so that no change callback runs during construction.
        name = person.Name;
        isLeader = person.IsLeader;
        travelsIndependently = person.IsIndependentParticipant;
    }

    /// <summary>Gets the person model.</summary>
    public Person Person { get; }

    /// <summary>
    /// Gets whether the course can be changed on this phone. Read when the item is built: the page rebuilds its items
    /// when the edit right changes.
    /// </summary>
    public bool CanEdit { get; }

    /// <summary>Display name of the person.</summary>
    [ObservableProperty] private string name;

    /// <summary>Whether the person is a leader.</summary>
    [ObservableProperty] private bool isLeader;

    /// <summary>Whether the person's car is used for the course.</summary>
    [ObservableProperty] private bool hasCar;

    /// <summary>Whether the participant goes to the start by their own means (only pays part of the leaders' car share).</summary>
    [ObservableProperty] private bool travelsIndependently;

    /// <summary>Gets the phone number and e-mail, separated by " · " (empty if none).</summary>
    public string? Contact => string.Join(" · ", new[] { Person.Phone, Person.Email }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Copies the new name to the model and refreshes the texts that show it.</summary>
    /// <param name="value">The new name.</param>
    partial void OnNameChanged(string value)
    {
        Person.Name = value;
        _owner.OnPeopleChanged();
    }

    /// <summary>Copies the leader flag to the model and updates the leader list and totals.</summary>
    /// <param name="value">The new value of the flag.</param>
    partial void OnIsLeaderChanged(bool value)
    {
        Person.IsLeader = value;
        // "Own means" only applies to participants: a leader always counts as travelling with the group.
        if (value) TravelsIndependently = false;
        _owner.OnLeaderChanged(this);
    }

    /// <summary>
    /// Copies the "own means" flag to the model and updates the totals. A person coming by their own means
    /// does not drive the group, so their car (if any) is removed.
    /// </summary>
    /// <param name="value">The new value of the flag.</param>
    partial void OnTravelsIndependentlyChanged(bool value)
    {
        Person.TravelsIndependently = value;
        if (value && HasCar) HasCar = false; // removes the car and recalculates
        else _owner.Recalculate();
    }

    /// <summary>True while <see cref="SetHasCarSilently"/> updates the checkbox, to avoid adding or removing a car.</summary>
    private bool _silent;

    /// <summary>Adds or removes the person's car when the checkbox is toggled by the user.</summary>
    /// <param name="value">The new value of the checkbox.</param>
    partial void OnHasCarChanged(bool value)
    {
        if (_silent) return;
        // A person whose car is used travels with the group.
        if (value) TravelsIndependently = false;
        _owner.OnHasCarChanged(this, value);
    }

    /// <summary>Toggles the leader flag; bound to the "Leader" label so that it is tappable like the checkbox.</summary>
    [RelayCommand]
    private void ToggleLeader() => IsLeader = !IsLeader;

    /// <summary>Toggles the car flag; bound to the "Car" label so that it is tappable like the checkbox.</summary>
    [RelayCommand]
    private void ToggleCar() => HasCar = !HasCar;

    /// <summary>Toggles the "own means" flag; bound to its label so that it is tappable like the checkbox.</summary>
    [RelayCommand]
    private void ToggleTravelsIndependently() => TravelsIndependently = !TravelsIndependently;

    /// <summary>Updates the "car" checkbox without triggering the addition/removal of a car.</summary>
    /// <param name="value">The new value of the checkbox.</param>
    internal void SetHasCarSilently(bool value)
    {
        _silent = true;
        HasCar = value;
        _silent = false;
    }

    /// <summary>Replaces the phone number and e-mail, as entered in the person form.</summary>
    /// <param name="phone">The new phone number, or null for none.</param>
    /// <param name="email">The new e-mail address, or null for none.</param>
    internal void SetContact(string? phone, string? email)
    {
        Person.Phone = phone;
        Person.Email = email;
        OnPropertyChanged(nameof(Contact));
    }

    /// <summary>
    /// Fills in the phone number and e-mail that are still empty, e.g. for a person typed by hand
    /// and later picked from the address book. Values already entered are never overwritten.
    /// </summary>
    /// <param name="phone">Phone number from the contact, or null.</param>
    /// <param name="email">E-mail address from the contact, or null.</param>
    /// <returns><c>true</c> if at least one field was filled in.</returns>
    internal bool CompleteContact(string? phone, string? email)
    {
        var changed = false;
        if (string.IsNullOrWhiteSpace(Person.Phone) && !string.IsNullOrWhiteSpace(phone))
        {
            Person.Phone = phone;
            changed = true;
        }
        if (string.IsNullOrWhiteSpace(Person.Email) && !string.IsNullOrWhiteSpace(email))
        {
            Person.Email = email;
            changed = true;
        }
        if (changed) OnPropertyChanged(nameof(Contact));
        return changed;
    }

    /// <summary>Returns the text shown in pickers.</summary>
    /// <returns>The person's name.</returns>
    public override string ToString() => Name;
}
