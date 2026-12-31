using Android.App;
using Android.Runtime;

namespace FraisCAS;

/// <summary>Android application class that bootstraps MAUI.</summary>
#if DEBUG
// Debug builds may talk to a local server over plain http (see OnlineApi.DebugServer); release builds only use https.
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication : MauiApplication
{
    /// <summary>Constructor required by the Android runtime to wrap the native application object.</summary>
    /// <param name="handle">The JNI handle of the native object.</param>
    /// <param name="ownership">How the JNI handle is owned.</param>
    public MainApplication(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership)
    {
    }

    /// <summary>Creates the MAUI application.</summary>
    /// <returns>The app built by <see cref="MauiProgram.CreateMauiApp"/>.</returns>
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
