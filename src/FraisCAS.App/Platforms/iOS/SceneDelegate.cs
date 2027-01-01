using Foundation;
using FraisCAS.Services;
using Microsoft.Maui.LifecycleEvents;
using UIKit;

namespace FraisCAS;

/// <summary>
/// Scene delegate of the app's single window. Apps built with the iOS 27 SDK must use the UIKit scene lifecycle
/// (build error MT7199, https://aka.ms/uiscene): Info.plist declares this class in UIApplicationSceneManifest.
/// MAUI's <see cref="MauiUISceneDelegate"/> creates the window; this subclass only gives it the registered name.
/// </summary>
/// <remarks>
/// With scenes, iOS no longer calls <c>UIApplicationDelegate.OpenUrl</c>: links and opened files arrive through the
/// scene, see <see cref="ConfigureLifecycleEvents"/>.
/// </remarks>
[Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
    /// <summary>
    /// Routes the URLs the app is opened with (links to shared courses, section files) to their handlers.
    /// A URL that launches the app arrives when the scene connects; one opened while the app runs arrives
    /// through the scene's open-URL callback. MAUI does not replay the first through the second, hence both.
    /// </summary>
    /// <param name="ios">The iOS lifecycle builder of <see cref="MauiProgram.CreateMauiApp"/>.</param>
    public static void ConfigureLifecycleEvents(IiOSLifecycleBuilder ios)
    {
        ios.SceneWillConnect((_, _, options) => HandleUrlContexts(options.UrlContexts));
        ios.SceneOpenUrl((_, contexts) => HandleUrlContexts(contexts));
    }

    /// <summary>Hands each URL of a delivery to the handler that recognises it.</summary>
    /// <param name="contexts">The URL contexts supplied by UIKit; null or empty when the app is launched normally.</param>
    /// <returns>true if at least one URL was handled.</returns>
    private static bool HandleUrlContexts(IEnumerable<UIOpenUrlContext>? contexts)
    {
        var handled = false;
        foreach (var context in contexts ?? [])
        {
            // Not short-circuited: every URL of the delivery is handled, even after a first success.
            handled |= HandleShareLink(context.Url) || IncomingFile.Handle(context.Url);
        }
        return handled;
    }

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
