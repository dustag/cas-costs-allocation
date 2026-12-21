using FraisCAS.Localization;
using FraisCAS.Services;
using FraisCAS.ViewModels;
using FraisCAS.Views;

namespace FraisCAS;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // Journal des plantages : <AppData>/crash.log (aide au diagnostic sur les appareils).
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => LogCrash(e.Exception);

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                // Hind : police du site sac-cas.ch (SIL Open Font License)
                fonts.AddFont("Hind-Regular.ttf", "HindRegular");
                fonts.AddFont("Hind-Medium.ttf", "HindMedium");
                fonts.AddFont("Hind-SemiBold.ttf", "HindSemiBold");
                fonts.AddFont("Hind-Bold.ttf", "HindBold");
            });

        builder.Services.AddSingleton(Preferences.Default);
        builder.Services.AddSingleton<SettingsService>();
        builder.Services.AddSingleton<SectionStore>();
        builder.Services.AddSingleton<CourseStore>();
        builder.Services.AddSingleton<ShareService>();
        builder.Services.AddSingleton<TwintService>();
        builder.Services.AddSingleton<ContactPickerService>();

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

        LocalizationManager.Instance.SetLanguage(app.Services.GetRequiredService<SettingsService>().Language);
        return app;
    }

    public static void LogCrash(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            File.AppendAllText(Path.Combine(FileSystem.AppDataDirectory, "crash.log"), $"[{DateTime.Now:O}] {ex}\n\n");
        }
        catch
        {
            // ne jamais planter en journalisant un plantage
        }
    }
}
