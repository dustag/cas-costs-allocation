using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace FraisCAS.Services;

/// <summary>An installed TWINT app that can be opened.</summary>
/// <param name="Name">The name shown to the user (e.g. "UBS TWINT").</param>
/// <param name="Id">The platform identifier: the Android package name or the iOS URL scheme.</param>
public sealed record TwintApp(string Name, string Id);

/// <summary>
/// TWINT offers no public API for person-to-person (P2P) payments:
/// neither a payment nor a money request can be prefilled. The app therefore copies the amount
/// to the clipboard, then opens the TWINT app; the user chooses
/// "Send" or "Request" and the contact.
/// </summary>
public sealed class TwintService
{
    /// <summary>Finds the TWINT apps installed on the device.</summary>
    /// <remarks>
    /// Besides the generic "TWINT" app, each bank ships its own TWINT app with its own package name
    /// (UBS, PostFinance, Raiffeisen, the cantonal banks…), and a phone may hold several of them.
    /// </remarks>
    /// <returns>The installed TWINT apps, sorted by name; empty if none was found.</returns>
    public IReadOnlyList<TwintApp> FindApps()
    {
#if ANDROID
        return FindAndroidApps();
#elif IOS
        // iOS gives no app names: the first scheme that opens is enough (TWINT apps declare "twint-issuerN",
        // listed in LSApplicationQueriesSchemes).
        for (var i = 1; i <= 20; i++)
        {
            var scheme = $"twint-issuer{i}";
            if (UIKit.UIApplication.SharedApplication.CanOpenUrl(new Foundation.NSUrl($"{scheme}://")))
                return [new TwintApp("TWINT", scheme)];
        }
        return [];
#else
        return []; // no TWINT app on Windows
#endif
    }

    /// <summary>Copies the amount to the clipboard and opens a TWINT app, or the TWINT website when none is given.</summary>
    /// <param name="amount">The amount in CHF, copied with two decimals and "." as separator.</param>
    /// <param name="app">The TWINT app to open, as returned by <see cref="FindApps"/>; null to open the website.</param>
    /// <returns>true if the TWINT app was opened; false if the website was opened instead.</returns>
    public async Task<bool> PrepareAndOpenAsync(decimal amount, TwintApp? app)
    {
        await Clipboard.Default.SetTextAsync(amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        if (app is not null && await TryOpenAsync(app)) return true;

        await Launcher.Default.TryOpenAsync(new Uri("https://www.twint.ch"));
        return false;
    }

    /// <summary>Launches a TWINT app, using the platform-specific mechanism.</summary>
    /// <param name="app">The app to launch.</param>
    /// <returns>true if the app was launched; otherwise false.</returns>
    private static async Task<bool> TryOpenAsync(TwintApp app)
    {
#if ANDROID
        await Task.CompletedTask;
        var context = Platform.CurrentActivity ?? Android.App.Application.Context;
        var intent = context.PackageManager?.GetLaunchIntentForPackage(app.Id);
        if (intent is null) return false;
        // Required when starting from the application context (no current activity).
        intent.AddFlags(Android.Content.ActivityFlags.NewTask);
        context.StartActivity(intent);
        return true;
#elif IOS
        return await Launcher.Default.TryOpenAsync(new Uri($"{app.Id}://"));
#else
        await Task.CompletedTask;
        return false;
#endif
    }

#if ANDROID
    /// <summary>Lists the launchable Android apps whose package name or label contains "TWINT".</summary>
    /// <remarks>
    /// The launcher apps are visible thanks to the MAIN/LAUNCHER entry of &lt;queries&gt; in the manifest
    /// (Android 11+ package visibility); this avoids hard-coding the package name of every bank's TWINT app.
    /// </remarks>
    /// <returns>The TWINT apps found, one per package, sorted by label.</returns>
    private static List<TwintApp> FindAndroidApps()
    {
        var context = Android.App.Application.Context;
        var pm = context.PackageManager;
        if (pm is null) return [];

        var launcher = new Android.Content.Intent(Android.Content.Intent.ActionMain)
            .AddCategory(Android.Content.Intent.CategoryLauncher);
        var activities = OperatingSystem.IsAndroidVersionAtLeast(33)
            ? pm.QueryIntentActivities(launcher, Android.Content.PM.PackageManager.ResolveInfoFlags.Of(0))
            : pm.QueryIntentActivities(launcher, 0);

        return activities
            .Where(r => r.ActivityInfo?.PackageName is { } p && p != context.PackageName)
            .Select(r => new TwintApp(r.LoadLabel(pm) ?? "", r.ActivityInfo!.PackageName!))
            .Where(a => a.Id.Contains("twint", StringComparison.OrdinalIgnoreCase)
                        || a.Name.Contains("twint", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(a => a.Id)
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
#endif
}
