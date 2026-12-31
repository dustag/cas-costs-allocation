using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using FraisCAS.Core.Sharing;
using FraisCAS.Services;

namespace FraisCAS;

/// <summary>
/// Android main activity hosting the MAUI app. Configuration changes are handled by MAUI instead of recreating the
/// activity. It also opens section files from other apps (<see cref="IncomingFile"/>) and links to shared courses
/// (<see cref="IncomingLink"/>).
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
// Links to shared courses: the https link of the QR codes (App Links, verified through the server's assetlinks.json),
// and the custom scheme the server's page falls back to while the link is not verified.
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], AutoVerify = true,
    DataScheme = "https", DataHost = OnlineApi.Host, DataPathPrefix = "/j/")]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataScheme = ShareLink.AppScheme, DataHost = "j")]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "application/json")]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Starts the app and handles the section file or shared-course link it was opened with, if any.</summary>
    /// <param name="savedInstanceState">The saved state; when not null the activity is recreated and the file was already handled.</param>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null) HandleIntent(Intent);
    }

    /// <summary>Imports a section file or opens a shared-course link received while the app is already running.</summary>
    /// <param name="intent">The new intent.</param>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        HandleIntent(intent);
    }

    /// <summary>Passes the result of the contact picker to <see cref="ContactPicker"/>, and any other result to MAUI.</summary>
    /// <param name="requestCode">The request code the activity was started with.</param>
    /// <param name="resultCode">The result code it returned.</param>
    /// <param name="data">The data it returned.</param>
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        ContactPicker.OnActivityResult(this, requestCode, resultCode, data);
    }

    /// <summary>Hands an intent to the link handler, or else to the file import.</summary>
    /// <param name="intent">The intent the activity was started or resumed with.</param>
    private void HandleIntent(Intent? intent)
    {
        if (!IncomingLink.Handle(this, intent)) IncomingFile.Handle(this, intent);
    }
}
