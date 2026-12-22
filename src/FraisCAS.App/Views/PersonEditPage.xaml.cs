using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Modal form to add or edit a person of a course.</summary>
public partial class PersonEditPage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly PersonEditViewModel _vm;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The form view model.</param>
    public PersonEditPage(PersonEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    /// <summary>Shows the form modally and waits until it is saved or cancelled, then closes it.</summary>
    /// <param name="title">The form title.</param>
    /// <param name="name">The initial name, or null for an empty form.</param>
    /// <param name="phone">The initial phone number, or null.</param>
    /// <param name="email">The initial e-mail address, or null.</param>
    /// <returns>The entered values, or null if the user cancelled.</returns>
    public static async Task<PersonFormResult?> ShowAsync(string title, string? name = null, string? phone = null, string? email = null)
    {
        var vm = new PersonEditViewModel(title, name, phone, email);
        var page = new PersonEditPage(vm);
        var navigation = Shell.Current.Navigation;
        await navigation.PushModalAsync(page);
        var result = await vm.Result;
        // Closed by the back button: the page is already gone from the modal stack.
        if (navigation.ModalStack.Contains(page)) await navigation.PopModalAsync();
        return result;
    }

    /// <summary>Focuses the name field when the form opens, so that the keyboard is shown at once.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Deferred: focusing during the modal push animation is ignored on Android.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), () => NameEntry.Focus());
    }

    /// <summary>Treats a form closed by the system (back button, swipe) as cancelled.</summary>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.OnClosed();
    }
}
