using Foundation;

namespace FraisCAS;

/// <summary>iOS application delegate that bootstraps MAUI.</summary>
[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    /// <summary>Creates the MAUI application.</summary>
    /// <returns>The app built by <see cref="MauiProgram.CreateMauiApp"/>.</returns>
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
