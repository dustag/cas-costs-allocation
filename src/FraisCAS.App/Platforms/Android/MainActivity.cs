using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace FraisCAS;

/// <summary>
/// Android main activity hosting the MAUI app. Configuration changes are handled by MAUI instead of recreating the
/// activity. It also opens section files from other apps (<see cref="IncomingFile"/>).
/// </summary>
/// <remarks>
/// SingleTask: a file opened from WhatsApp or a file manager is delivered to the running app (OnNewIntent) instead of
/// starting a second copy of it inside the other app's task. The filters only match "application/json", the type
/// Frais CAS gives to exported sections, so that the app is not offered for every file.
/// </remarks>
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataMimeType = "application/json")]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "application/json")]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Starts the app and imports the section file it was opened with, if any.</summary>
    /// <param name="savedInstanceState">The saved state; when not null the activity is recreated and the file was already handled.</param>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null) IncomingFile.Handle(this, Intent);
    }

    /// <summary>Imports a section file opened while the app is already running.</summary>
    /// <param name="intent">The new intent.</param>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        IncomingFile.Handle(this, intent);
    }
}
