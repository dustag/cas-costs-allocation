using Android.App;
using Android.Content;
using Android.Provider;
using FraisCAS.Services;

namespace FraisCAS;

/// <summary>
/// Section files opened from another app on Android: "Open with Frais CAS" (ACTION_VIEW, e.g. tapping the file in
/// WhatsApp or a file manager) or "Share to Frais CAS" (ACTION_SEND). The intent filters are on <see cref="MainActivity"/>.
/// </summary>
internal static class IncomingFile
{
    /// <summary>Imports the section file carried by an intent, if any.</summary>
    /// <param name="activity">The activity that received the intent.</param>
    /// <param name="intent">The intent; ignored unless it opens or shares a file.</param>
    public static void Handle(Activity activity, Intent? intent)
    {
        if (intent is null) return;
        // Reopening the app from the recent apps list delivers the original intent again: do not import twice.
        if (intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory)) return;

        var uri = intent.Action switch
        {
            Intent.ActionView => intent.Data,
#pragma warning disable CA1422 // the typed overload only exists from API 33; the app supports older versions
            Intent.ActionSend => intent.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri,
#pragma warning restore CA1422
            _ => null,
        };
        if (uri is null) return;
        // Consumed: a later configuration change or OnResume must not see the same file again.
        activity.Intent = new Intent(activity, activity.GetType());

        var name = DisplayName(activity, uri) ?? uri.LastPathSegment ?? "?";
        string json;
        try
        {
            // Read now: the permission granted by the sending app only lasts while this activity handles the intent.
            using var stream = activity.ContentResolver?.OpenInputStream(uri) ?? throw new IOException("No content");
            json = SectionImporter.ReadSmallText(stream);
        }
        catch (Exception ex) when (ex is IOException or Java.Lang.Exception or UnauthorizedAccessException)
        {
            MauiProgram.LogCrash(ex);
            json = ""; // shown as an invalid file
        }

        IPlatformApplication.Current?.Services.GetService<SectionImporter>()?.Receive(json, name);
    }

    /// <summary>Gets the name of the file behind a content URI, as shown by the sending app.</summary>
    /// <param name="context">The context used to query the content provider.</param>
    /// <param name="uri">The content URI.</param>
    /// <returns>The display name, or null when the provider does not give one.</returns>
    private static string? DisplayName(Context context, Android.Net.Uri uri)
    {
        try
        {
            using var cursor = context.ContentResolver?.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            return cursor is not null && cursor.MoveToFirst() ? cursor.GetString(0) : null;
        }
        catch (Java.Lang.Exception)
        {
            return null; // some providers refuse queries: the URI's last segment is used instead
        }
    }
}
