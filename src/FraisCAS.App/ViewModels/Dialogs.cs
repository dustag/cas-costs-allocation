using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.ViewModels;

/// <summary>Boîtes de dialogue traduites, affichées sur la page courante du Shell.</summary>
internal static class Dialogs
{
    private static Page Page => Shell.Current;

    public static Task AlertAsync(string title, string message) =>
        Page.DisplayAlertAsync(title, message, T("Common_Ok"));

    public static Task<bool> ConfirmAsync(string title, string message, string accept) =>
        Page.DisplayAlertAsync(title, message, accept, T("Common_Cancel"));

    public static async Task<string?> ChooseAsync(string title, string? destruction, params string[] buttons)
    {
        var choice = await Page.DisplayActionSheetAsync(title, T("Common_Cancel"), destruction, buttons);
        return choice == T("Common_Cancel") ? null : choice;
    }

    public static async Task<string?> PromptAsync(string title, string message, string initial = "", Keyboard? keyboard = null)
    {
        var text = await Page.DisplayPromptAsync(title, message, T("Common_Ok"), T("Common_Cancel"),
            keyboard: keyboard ?? Keyboard.Text, initialValue: initial);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
