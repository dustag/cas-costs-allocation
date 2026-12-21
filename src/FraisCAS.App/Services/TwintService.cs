using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace FraisCAS.Services;

/// <summary>
/// TWINT offers no public API for person-to-person (P2P) payments:
/// neither a payment nor a money request can be prefilled. The app therefore copies the amount
/// to the clipboard, then opens the TWINT app; the user chooses
/// "Send" or "Request" and the contact.
/// </summary>
public sealed class TwintService
{
#if ANDROID
    /// <summary>Android package names of the TWINT apps to try (generic app only; the banks' TWINT apps have other package names).</summary>
    private static readonly string[] AndroidPackages = ["ch.twint.payment"];
#endif

    /// <summary>Copies the amount to the clipboard and opens TWINT (or the TWINT website as a fallback).</summary>
    /// <param name="amount">The amount in CHF, copied with two decimals and "." as separator.</param>
    /// <returns>true if a TWINT app was opened; false if the website was opened instead.</returns>
    public async Task<bool> PrepareAndOpenAsync(decimal amount)
    {
        await Clipboard.Default.SetTextAsync(amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        if (await TryOpenAppAsync()) return true;

        await Launcher.Default.TryOpenAsync(new Uri("https://www.twint.ch"));
        return false;
    }

    /// <summary>Tries to launch an installed TWINT app, using the platform-specific mechanism.</summary>
    /// <returns>true if a TWINT app was launched; otherwise false.</returns>
    private static async Task<bool> TryOpenAppAsync()
    {
#if ANDROID
        var context = Platform.CurrentActivity ?? Android.App.Application.Context;
        foreach (var package in AndroidPackages)
        {
            var intent = context.PackageManager?.GetLaunchIntentForPackage(package);
            if (intent is null) continue;
            // Required when starting from the application context (no current activity).
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            context.StartActivity(intent);
            return true;
        }
        return false;
#elif IOS
        // Schemes declared by the TWINT apps (generic and banks), listed in LSApplicationQueriesSchemes.
        for (var i = 1; i <= 20; i++)
        {
            var uri = new Uri($"twint-issuer{i}://");
            if (await Launcher.Default.CanOpenAsync(uri))
                return await Launcher.Default.TryOpenAsync(uri);
        }
        return false;
#else
        await Task.CompletedTask;
        return false; // no TWINT app on Windows
#endif
    }
}
