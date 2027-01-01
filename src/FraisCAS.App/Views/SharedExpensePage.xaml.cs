using FraisCAS.Core.Models;
using FraisCAS.ViewModels;

namespace FraisCAS.Views;

/// <summary>Modal form to add or edit a shared expense.</summary>
public partial class SharedExpensePage : ContentPage
{
    /// <summary>The page view model.</summary>
    private readonly SharedExpenseEditViewModel _vm;

    /// <summary>Whether the form is for a new expense, whose label field gets the focus.</summary>
    private readonly bool _isNew;

    /// <summary>Creates the page and binds it to its view model.</summary>
    /// <param name="vm">The form view model.</param>
    /// <param name="isNew">Whether the form is for a new expense.</param>
    public SharedExpensePage(SharedExpenseEditViewModel vm, bool isNew)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
        _isNew = isNew;
    }

    /// <summary>Shows the form modally and waits until it is saved, deleted or cancelled, then closes it.</summary>
    /// <param name="people">The people of the course.</param>
    /// <param name="expense">The shared expense to edit, or a new one with its defaults.</param>
    /// <param name="isNew">Whether the expense is new (no delete button, focus on the label).</param>
    /// <returns>The entered values, or null if the user cancelled.</returns>
    public static async Task<SharedExpenseFormResult?> ShowAsync(IReadOnlyList<Person> people, SharedExpense expense, bool isNew)
    {
        var vm = new SharedExpenseEditViewModel(people, expense, canDelete: !isNew);
        var page = new SharedExpensePage(vm, isNew);
        var navigation = Shell.Current.Navigation;
        await navigation.PushModalAsync(page);
        var result = await vm.Result;
        // Closed by the back button: the page is already gone from the modal stack.
        if (navigation.ModalStack.Contains(page)) await navigation.PopModalAsync();
        return result;
    }

    /// <summary>Focuses the label field when a new expense is entered, so that the keyboard is shown at once.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Deferred: focusing during the modal push animation is ignored on Android.
        if (_isNew) Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), () => LabelEntry.Focus());
    }

    /// <summary>Treats a form closed by the system (back button, swipe) as cancelled.</summary>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.OnClosed();
    }
}
