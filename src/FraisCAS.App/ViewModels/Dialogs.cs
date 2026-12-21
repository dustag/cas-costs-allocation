using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Translated dialog boxes, shown on the current Shell page.</summary>
internal static class Dialogs
{
    /// <summary>Gets the page used to display dialogs.</summary>
    private static Page Page => Shell.Current;

    /// <summary>Shows a message with an OK button.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The message.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    public static Task AlertAsync(string title, string message) =>
        Page.DisplayAlertAsync(title, message, T("Common_Ok"));

    /// <summary>Asks for confirmation.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The question.</param>
    /// <param name="accept">The text of the accept button (e.g. "Delete").</param>
    /// <returns>true if the user accepted; false if they cancelled.</returns>
    public static Task<bool> ConfirmAsync(string title, string message, string accept) =>
        Page.DisplayAlertAsync(title, message, accept, T("Common_Cancel"));

    /// <summary>Shows an action sheet.</summary>
    /// <param name="title">The sheet title.</param>
    /// <param name="destruction">The text of the destructive button, or null for none.</param>
    /// <param name="buttons">The texts of the other buttons.</param>
    /// <returns>The text of the chosen button, or null if the user cancelled.</returns>
    public static async Task<string?> ChooseAsync(string title, string? destruction, params string[] buttons)
    {
        var choice = await Page.DisplayActionSheetAsync(title, T("Common_Cancel"), destruction, buttons);
        // The sheet returns the cancel text (or null when dismissed): both mean "no choice".
        return choice == T("Common_Cancel") ? null : choice;
    }

    /// <summary>Asks the user to enter a text.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The prompt message.</param>
    /// <param name="initial">The initial text.</param>
    /// <param name="keyboard">The keyboard to use; the text keyboard by default.</param>
    /// <returns>The trimmed text, or null if the user cancelled or entered only blanks.</returns>
    public static async Task<string?> PromptAsync(string title, string message, string initial = "", Keyboard? keyboard = null)
    {
        var text = await Page.DisplayPromptAsync(title, message, T("Common_Ok"), T("Common_Cancel"),
            keyboard: keyboard ?? Keyboard.Text, initialValue: initial);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
