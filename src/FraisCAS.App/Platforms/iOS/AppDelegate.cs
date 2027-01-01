using Foundation;

namespace FraisCAS;

/// <summary>
/// iOS application delegate that bootstraps MAUI. The window and the URLs the app is opened with (links, section
/// files) belong to the scene: see <see cref="SceneDelegate"/>.
/// </summary>
[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    /// <summary>Creates the MAUI application.</summary>
    /// <returns>The app built by <see cref="MauiProgram.CreateMauiApp"/>.</returns>
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
