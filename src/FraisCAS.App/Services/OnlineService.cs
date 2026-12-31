using FraisCAS.Core.Models;
using FraisCAS.ViewModels;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Services;

/// <summary>Switches the online mode on (after the user's consent) and off.</summary>
/// <param name="settings">The settings, where the mode and the consent are saved.</param>
/// <param name="courses">The course store, to find the shared courses when the mode is switched off.</param>
/// <param name="api">The server client.</param>
public sealed class OnlineService(SettingsService settings, CourseStore courses, OnlineApi api)
{
    /// <summary>Raised when the online mode is switched on or off, so that pages can show or hide the sharing menus.</summary>
    public event EventHandler? ModeChanged;

    /// <summary>Gets whether the online mode is on.</summary>
    public bool IsEnabled => settings.OnlineMode;

    /// <summary>
    /// Switches the online mode on, after showing what is shared and getting the user's agreement. Does nothing when
    /// the mode is already on.
    /// </summary>
    /// <returns>true if the mode is on; false if the user declined.</returns>
    public async Task<bool> EnableAsync()
    {
        if (settings.OnlineMode) return true;
        if (!await Dialogs.ConfirmAsync(T("Online_ConsentTitle"), T("Online_ConsentText"), T("Online_ConsentAccept")))
            return false;
        settings.OnlineConsentAt = DateTime.UtcNow;
        settings.OnlineMode = true;
        ModeChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Switches the online mode off. Offers to delete from the server the courses this phone put online; otherwise they
    /// stay available to their members until the 6-month clean-up. Shared courses stop synchronising on this phone.
    /// </summary>
    /// <returns>true if the mode is off; false if the user cancelled.</returns>
    public async Task<bool> DisableAsync()
    {
        if (!settings.OnlineMode) return true;
        var owned = (await courses.GetAllAsync())
            .Where(c => c.Sharing is { Role: ShareRole.Owner, Detached: false }).ToList();

        if (owned.Count > 0)
        {
            string delete = T("Online_DisableDelete"), keep = T("Online_DisableKeep");
            var choice = await Dialogs.ChooseAsync(T("Online_DisableTitle", owned.Count), null, delete, keep);
            if (choice is null) return false;
            if (choice == delete && !await DeleteFromServerAsync(owned)) return false;
        }

        settings.OnlineMode = false;
        ModeChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Deletes courses from the server; each deleted course becomes a course of this phone only. Stops at the first
    /// failure (e.g. no network), with a message, so that the user can try again.
    /// </summary>
    /// <param name="owned">The courses this phone put online.</param>
    /// <returns>true if every course was deleted.</returns>
    private async Task<bool> DeleteFromServerAsync(IEnumerable<Course> owned)
    {
        foreach (var course in owned)
        {
            try
            {
                await api.DeleteAsync(course.Sharing!.ServerId, course.Sharing.Token);
            }
            catch (OnlineException ex) when (ex.Failure != OnlineFailure.Revoked)
            {
                // Revoked: already gone from the server (e.g. the 6-month clean-up), nothing left to delete.
                await Dialogs.AlertAsync(T("Online_Title"), T("Online_DeleteFailed"));
                return false;
            }
            course.Sharing = null;
            foreach (var p in course.People) p.ShareId = null;
            foreach (var e in course.Expenses) e.ShareId = null;
            await courses.SaveAsync(course);
        }
        return true;
    }
}
