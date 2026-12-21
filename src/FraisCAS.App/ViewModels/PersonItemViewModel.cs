using CommunityToolkit.Mvvm.ComponentModel;
using FraisCAS.Core.Models;

namespace FraisCAS.ViewModels;

public partial class PersonItemViewModel : ObservableObject
{
    private readonly CourseEditViewModel _owner;

    public PersonItemViewModel(Person person, CourseEditViewModel owner)
    {
        Person = person;
        _owner = owner;
        name = person.Name;
        isLeader = person.IsLeader;
    }

    public Person Person { get; }

    [ObservableProperty] private string name;
    [ObservableProperty] private bool isLeader;
    [ObservableProperty] private bool hasCar;

    public string? Contact => string.Join(" · ", new[] { Person.Phone, Person.Email }.Where(s => !string.IsNullOrWhiteSpace(s)));

    partial void OnNameChanged(string value)
    {
        Person.Name = value;
        _owner.OnPeopleChanged();
    }

    partial void OnIsLeaderChanged(bool value)
    {
        Person.IsLeader = value;
        _owner.OnLeaderChanged(this);
    }

    private bool _silent;

    partial void OnHasCarChanged(bool value)
    {
        if (!_silent) _owner.OnHasCarChanged(this, value);
    }

    /// <summary>Met à jour la case « voiture » sans déclencher l'ajout/suppression de voiture.</summary>
    internal void SetHasCarSilently(bool value)
    {
        _silent = true;
        HasCar = value;
        _silent = false;
    }

    public override string ToString() => Name;
}
