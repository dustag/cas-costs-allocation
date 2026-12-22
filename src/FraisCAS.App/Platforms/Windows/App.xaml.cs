namespace FraisCAS.WinUI;

/// <summary>WinUI application class that bootstraps MAUI on Windows.</summary>
public partial class App : MauiWinUIApplication
{
    /// <summary>Initializes the WinUI application and logs unhandled UI exceptions to the crash log.</summary>
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => MauiProgram.LogCrash(e.Exception);
    }

    /// <summary>Creates the MAUI application.</summary>
    /// <returns>The app built by <see cref="MauiProgram.CreateMauiApp"/>.</returns>
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
