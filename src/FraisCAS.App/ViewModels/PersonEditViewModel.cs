using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FraisCAS.ViewModels;

/// <summary>Values entered in the person form.</summary>
/// <param name="Name">Trimmed name, never empty.</param>
/// <param name="Phone">Trimmed phone number, or null if left empty.</param>
/// <param name="Email">Trimmed e-mail address, or null if left empty.</param>
public sealed record PersonFormResult(string Name, string? Phone, string? Email);

/// <summary>View model of the person form (name, phone, e-mail), used to add or edit a person of a course.</summary>
public partial class PersonEditViewModel : ObservableObject
{
    /// <summary>Completed with the entered values on save, or with null on cancel.</summary>
    private readonly TaskCompletionSource<PersonFormResult?> _result = new();

    /// <summary>Creates the form with its initial values.</summary>
    /// <param name="title">The page title (e.g. "Add a person").</param>
    /// <param name="name">The initial name.</param>
    /// <param name="phone">The initial phone number, or null.</param>
    /// <param name="email">The initial e-mail address, or null.</param>
    public PersonEditViewModel(string title, string? name, string? phone, string? email)
    {
        Title = title;
        // Backing fields are set directly so that no change callback runs during construction.
        this.name = name ?? "";
        this.phone = phone ?? "";
        this.email = email ?? "";
    }

    /// <summary>Gets the page title.</summary>
    public string Title { get; }

    /// <summary>Gets a task completed with the entered values on save, or with null when the form is cancelled or closed.</summary>
    public Task<PersonFormResult?> Result => _result.Task;

    /// <summary>Name of the person (required).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string name;

    /// <summary>Phone number (optional).</summary>
    [ObservableProperty] private string phone;

    /// <summary>E-mail address (optional).</summary>
    [ObservableProperty] private string email;

    /// <summary>Completes the form with the entered values.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() =>
        _result.TrySetResult(new PersonFormResult(Name.Trim(), Clean(Phone), Clean(Email)));

    /// <summary>Tells whether the form can be saved: a name is required.</summary>
    /// <returns>true if the name is not blank.</returns>
    private bool CanSave() => !string.IsNullOrWhiteSpace(Name);

    /// <summary>Cancels the form.</summary>
    [RelayCommand]
    private void Cancel() => _result.TrySetResult(null);

    /// <summary>
    /// Cancels the form if it is closed without Save or Cancel (Android back button, iOS swipe):
    /// has no effect once a result is set.
    /// </summary>
    internal void OnClosed() => _result.TrySetResult(null);

    /// <summary>Trims an optional field.</summary>
    /// <param name="value">The entered text.</param>
    /// <returns>The trimmed text, or null if it is blank.</returns>
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
