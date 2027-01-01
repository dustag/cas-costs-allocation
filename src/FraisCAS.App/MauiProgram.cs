using FraisCAS.Localization;
using FraisCAS.Services;
using FraisCAS.ViewModels;
using FraisCAS.Views;
#if IOS
using Microsoft.Maui.LifecycleEvents;
#endif

namespace FraisCAS;

/// <summary>Entry point shared by all platforms: configures the MAUI app and its services.</summary>
public static class MauiProgram
{
    /// <summary>Builds the MAUI application: fonts, dependency injection and initial language.</summary>
    /// <returns>The configured <see cref="MauiApp"/>.</returns>
    public static MauiApp CreateMauiApp()
    {
        // Crash log: <AppData>/crash.log (helps diagnosing issues on devices).
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => LogCrash(e.Exception);

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                // Hind: font of the sac-cas.ch website (SIL Open Font License)
                fonts.AddFont("Hind-Regular.ttf", "HindRegular");
                fonts.AddFont("Hind-Medium.ttf", "HindMedium");
                fonts.AddFont("Hind-SemiBold.ttf", "HindSemiBold");
                fonts.AddFont("Hind-Bold.ttf", "HindBold");
            });
#if IOS
        // Links and section files opened with the app arrive through the scene on iOS (see SceneDelegate).
        builder.ConfigureLifecycleEvents(events => events.AddiOS(SceneDelegate.ConfigureLifecycleEvents));
#endif

        builder.Services.AddSingleton(Preferences.Default);
        builder.Services.AddSingleton<SettingsService>();
        builder.Services.AddSingleton<SectionStore>();
        builder.Services.AddSingleton<CourseStore>();
        builder.Services.AddSingleton<ShareService>();
        builder.Services.AddSingleton<TwintService>();
        builder.Services.AddSingleton<ContactPickerService>();
        builder.Services.AddSingleton<TipService>();
        builder.Services.AddSingleton<SectionImporter>();
        builder.Services.AddSingleton<TourService>();
        builder.Services.AddSingleton<OnlineApi>();
        builder.Services.AddSingleton<OnlineService>();
        builder.Services.AddSingleton<SyncService>();
        builder.Services.AddSingleton<ShareLinkHandler>();

        builder.Services.AddTransient<CoursesViewModel>();
        builder.Services.AddTransient<CourseEditViewModel>();
        builder.Services.AddTransient<SettlementViewModel>();
        builder.Services.AddTransient<SectionsViewModel>();
        builder.Services.AddTransient<SectionEditViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();

        builder.Services.AddTransient<CoursesPage>();
        builder.Services.AddTransient<CourseEditPage>();
        builder.Services.AddTransient<SettlementPage>();
        builder.Services.AddTransient<SectionsPage>();
        builder.Services.AddTransient<SectionEditPage>();
        builder.Services.AddTransient<SettingsPage>();

        var app = builder.Build();

        // Apply the saved language before the first page is created.
        LocalizationManager.Instance.SetLanguage(app.Services.GetRequiredService<SettingsService>().Language);
        return app;
    }

    /// <summary>Appends an exception to the crash log in the app data directory.</summary>
    /// <param name="ex">The exception to log; ignored if null.</param>
    public static void LogCrash(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            File.AppendAllText(Path.Combine(FileSystem.AppDataDirectory, "crash.log"), $"[{DateTime.Now:O}] {ex}\n\n");
        }
        catch
        {
            // never crash while logging a crash
        }
    }
}
