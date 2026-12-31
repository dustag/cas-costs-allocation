using Android.App;
using Android.Content;
using FraisCAS.Services;

namespace FraisCAS;

/// <summary>Hands the links to shared courses that open the app (QR code, WhatsApp, server page) to <see cref="ShareLinkHandler"/>.</summary>
internal static class IncomingLink
{
    /// <summary>Handles an intent if it carries a link to a shared course.</summary>
    /// <param name="activity">The main activity.</param>
    /// <param name="intent">The intent the activity was started or resumed with.</param>
    /// <returns>true if the intent was such a link (handled or already handled); false to let other handlers try.</returns>
    public static bool Handle(Activity activity, Intent? intent)
    {
        if (intent?.Action != Intent.ActionView || !ShareLinkHandler.IsShareLink(intent.DataString)) return false;
        // Reopening the app from the recent apps list delivers the original intent again: do not join twice.
        if (intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory)) return true;

        var url = intent.DataString!;
        // Consumed: a later configuration change or OnResume must not see the same link again.
        activity.Intent = new Intent(activity, activity.GetType());
        IPlatformApplication.Current?.Services.GetService<ShareLinkHandler>()?.Receive(url);
        return true;
    }
}
