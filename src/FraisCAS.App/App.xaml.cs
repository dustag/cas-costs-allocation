using FraisCAS.Services;

namespace FraisCAS;

/// <summary>The MAUI application: loads the global resources and creates the main window.</summary>
public partial class App : Application
{
    /// <summary>The guided tour, started on the first launch.</summary>
    private readonly TourService _tour;

    /// <summary>Initializes the application and its XAML resources.</summary>
    /// <param name="tour">The guided tour service, provided by dependency injection.</param>
    public App(TourService tour)
    {
        InitializeComponent();
        _tour = tour;
        // Widths of the amount columns of the settlement table, sized for "+1250.00" at the system text size.
        var scale = Controls.FontScale.Factor;
        Resources["AmountColumnWidth"] = new GridLength(Math.Ceiling(62 * scale));
        Resources["NetColumnWidth"] = new GridLength(Math.Ceiling(72 * scale));
    }

    /// <summary>Creates the main window hosting the <see cref="AppShell"/>.</summary>
    /// <param name="activationState">The platform activation state (unused).</param>
    /// <returns>The application window.</returns>
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "Frais CAS" };
#if DEBUG
        // UI self-test, only when the FRAISCAS_SELFTEST environment variable is set; the tour would cover its pages.
        if (SelfTest.StartIfRequested()) return window;
#endif
        // Fire and forget: the tour waits for the first page, then starts if it was never seen.
        window.Dispatcher.Dispatch(async () =>
        {
            try
            {
                await _tour.StartIfFirstRunAsync();
            }
            catch (Exception ex)
            {
                MauiProgram.LogCrash(ex); // must not close the app
            }
        });
        return window;
    }
}
