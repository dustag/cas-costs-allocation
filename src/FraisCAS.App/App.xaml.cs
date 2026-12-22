namespace FraisCAS;

/// <summary>The MAUI application: loads the global resources and creates the main window.</summary>
public partial class App : Application
{
    /// <summary>Initializes the application and its XAML resources.</summary>
    public App()
    {
        InitializeComponent();
    }

    /// <summary>Creates the main window hosting the <see cref="AppShell"/>.</summary>
    /// <param name="activationState">The platform activation state (unused).</param>
    /// <returns>The application window.</returns>
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "Frais CAS" };
#if DEBUG
        // UI self-test, only when the FRAISCAS_SELFTEST environment variable is set.
        SelfTest.StartIfRequested();
#endif
        return window;
    }
}
