using Foundation;
using FraisCAS.Services;
using UIKit;

namespace FraisCAS;

/// <summary>iOS application delegate that bootstraps MAUI and receives the section files opened with the app.</summary>
[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    /// <summary>Creates the MAUI application.</summary>
    /// <returns>The app built by <see cref="MauiProgram.CreateMauiApp"/>.</returns>
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    /// <summary>Imports a section file opened with the app; other URLs go to MAUI.</summary>
    /// <param name="application">The application.</param>
    /// <param name="url">The opened URL.</param>
    /// <param name="options">The options of the request.</param>
    /// <returns>true if the URL was handled.</returns>
    public override bool OpenUrl(UIApplication application, NSUrl url, NSDictionary options) =>
        HandleShareLink(url) || IncomingFile.Handle(url) || base.OpenUrl(application, url, options);

    /// <summary>Hands a link to a shared course (fraiscas://j/…) to <see cref="ShareLinkHandler"/>.</summary>
    /// <param name="url">The URL the app was opened with.</param>
    /// <returns>true if the URL was a link to a shared course.</returns>
    private static bool HandleShareLink(NSUrl url)
    {
        if (url.AbsoluteString is not { } text || !ShareLinkHandler.IsShareLink(text)) return false;
        IPlatformApplication.Current?.Services.GetService<ShareLinkHandler>()?.Receive(text);
        return true;
    }
}
