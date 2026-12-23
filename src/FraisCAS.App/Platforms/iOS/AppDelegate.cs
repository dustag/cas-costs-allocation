using Foundation;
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
        IncomingFile.Handle(url) || base.OpenUrl(application, url, options);
}
