using FraisCAS.Core.Sharing;
using FraisCAS.ViewModels;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Services;

/// <summary>
/// Opens the link of a shared course received from the camera, WhatsApp or the server's page: switches the online mode
/// on if needed (with the user's consent), adds the course to this phone and opens it.
/// </summary>
/// <param name="online">The online mode switch.</param>
/// <param name="sync">The synchronisation, which fetches the course.</param>
public sealed class ShareLinkHandler(OnlineService online, SyncService sync)
{
    /// <summary>The link received and not handled yet.</summary>
    private string? _pending;

    /// <summary>True while a link is being handled, so that a second one waits for the dialogs of the first.</summary>
    private bool _processing;

    /// <summary>Gets whether a text is the link of a shared course (and not, e.g., a section file).</summary>
    /// <param name="text">The text or URI.</param>
    /// <returns>true if the text is a complete link.</returns>
    public static bool IsShareLink(string? text) => ShareLink.TryParse(text, out _);

    /// <summary>Receives a link from the platform and handles it on the main thread once the app is ready.</summary>
    /// <param name="url">The link.</param>
    public void Receive(string url)
    {
        _pending = url;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await ProcessPendingAsync();
            }
            catch (Exception ex)
            {
                MauiProgram.LogCrash(ex); // fire-and-forget on the main thread: must not close the app
            }
        });
    }

    /// <summary>Handles the pending links one after the other.</summary>
    /// <returns>A task that completes when no link is left.</returns>
    private async Task ProcessPendingAsync()
    {
        // Cold start: wait (up to 10 s) for the shell and its first page, so that the dialogs have a page to show on.
        for (var i = 0; i < 100 && Shell.Current?.CurrentPage?.Handler is null; i++)
            await Task.Delay(100);
        if (_processing || Shell.Current is null) return;

        _processing = true;
        try
        {
            while (_pending is { } url)
            {
                _pending = null;
                await OpenAsync(url);
            }
        }
        finally
        {
            _processing = false;
        }
    }

    /// <summary>Adds the course of a link to this phone and opens it.</summary>
    /// <param name="url">The link.</param>
    /// <returns>A task that completes when the course is open or the user was told why not.</returns>
    private async Task OpenAsync(string url)
    {
        if (!ShareLink.TryParse(url, out var link))
        {
            await Dialogs.AlertAsync(T("Sync_LinkTitle"), T("Sync_LinkInvalid"));
            return;
        }
        if (!await online.EnableAsync()) return;

        // Leaves an open course first: its page saves on leaving and must not overwrite the course received.
        await Shell.Current.GoToAsync("//courses");
        Guid id;
        try
        {
            id = await sync.JoinAsync(link!);
        }
        catch (OnlineException ex)
        {
            MauiProgram.LogCrash(ex);
            await Dialogs.AlertAsync(T("Sync_LinkTitle"), ex.Failure switch
            {
                OnlineFailure.Offline => T("Sync_Offline"),
                OnlineFailure.Revoked => T("Sync_LinkExpired"),
                _ => T("Sync_LinkInvalid"),
            });
            return;
        }
        await Shell.Current.GoToAsync($"course?id={id}");
    }
}
