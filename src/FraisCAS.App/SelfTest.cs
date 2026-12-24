#if DEBUG
using FraisCAS.Core.Models;
using FraisCAS.Services;
using FraisCAS.Localization;

namespace FraisCAS;

/// <summary>
/// UI self-test (Debug only): started when the FRAISCAS_SELFTEST environment variable
/// contains an output folder, or when a file named <c>selftest.request</c> exists in the app data
/// folder (needed on Android, where environment variables cannot be passed to the app). Walks through the pages with a sample course, saves a screenshot of
/// each page and a log, then closes the app.
/// </summary>
internal static class SelfTest
{
    /// <summary>Starts the self-test in the background if it was requested; otherwise does nothing.</summary>
    /// <returns>true if the self-test was started (the guided tour must then stay closed).</returns>
    public static bool StartIfRequested()
    {
        var outDir = GetRequestedOutputFolder();
        if (outDir is null) return false;
        Directory.CreateDirectory(outDir);
        _ = Task.Run(async () =>
        {
            var log = Path.Combine(outDir, "selftest.log");
            void Log(string m) => File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss}] {m}\n");
            try
            {
                // Give the shell time to load its first page before navigating.
                await Task.Delay(3000);
                await MainThread.InvokeOnMainThreadAsync(() => RunAsync(outDir, Log));
                Log("SELFTEST OK");
            }
            catch (Exception ex)
            {
                Log("SELFTEST FAILED: " + ex);
            }
            finally
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    // Quitting is not supported on every platform; the test result is already logged.
                    try { Application.Current?.Quit(); } catch (Exception) { }
                });
            }
        });
        return true;
    }

    /// <summary>Determines whether a self-test was requested and where its output goes.</summary>
    /// <returns>
    /// The output folder from FRAISCAS_SELFTEST; otherwise <c>&lt;AppData&gt;/selftest</c> if the
    /// one-shot <c>selftest.request</c> file exists (it is deleted); otherwise null.
    /// </returns>
    private static string? GetRequestedOutputFolder()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("FRAISCAS_SELFTEST");
        if (!string.IsNullOrEmpty(fromEnvironment)) return fromEnvironment;

        var request = Path.Combine(FileSystem.AppDataDirectory, "selftest.request");
        if (!File.Exists(request)) return null;
        File.Delete(request); // one-shot: the next normal launch must not rerun the test
        return Path.Combine(FileSystem.AppDataDirectory, "selftest");
    }

    /// <summary>
    /// Saves a sample course, then for each language (fr, de, it) navigates through every page and
    /// captures it. Restores the user's language and deletes the sample course at the end.
    /// Must run on the main thread.
    /// </summary>
    /// <param name="outDir">The folder where screenshots are written.</param>
    /// <param name="log">The callback that appends a line to the self-test log.</param>
    /// <returns>A task that completes when all pages have been visited.</returns>
    private static async Task RunAsync(string outDir, Action<string> log)
    {
        var services = IPlatformApplication.Current!.Services;
        var share = services.GetRequiredService<ShareService>();
        var store = services.GetRequiredService<CourseStore>();
        var sections = services.GetRequiredService<SectionStore>();

        // Captures the current page after letting it render; failures are logged, not thrown.
        async Task Shot(string name)
        {
            await Task.Delay(1500);
            var page = Shell.Current.CurrentPage;
            try
            {
                var path = await share.CaptureAsync(page, name);
                File.Copy(path, Path.Combine(outDir, name + ".png"), true);
                log($"{name}: page {page.GetType().Name} capturée");
            }
            catch (Exception ex)
            {
                log($"{name}: capture impossible ({ex.GetType().Name}: {ex.Message})");
            }
        }

        // Navigates to a Shell route and logs it.
        async Task Go(string route)
        {
            log("-> " + route);
            await Shell.Current.GoToAsync(route);
        }

        var section = (await sections.GetDefaultAsync())!;
        log($"Section par défaut : {section.Name}");

        var leader = new Person { Name = "Anne CdC", IsLeader = true, Phone = "079 000 00 00" };
        var a = new Person { Name = "Bruno" };
        var b = new Person { Name = "Carla", Email = "carla@example.com" };
        var c = new Person { Name = "Dario" };
        var course = new Course { Title = "Dent de Vaulion (auto-test)", People = [leader, a, b, c] };
        course.ApplySection(section);
        course.Parameters.MaxOvernightPerNight = 40;
        course.Expenses.Add(new CarExpense { PayerId = leader.Id, Kilometers = 120, Extras = 8 });
        course.Expenses.Add(new CarExpense { PayerId = a.Id, Kilometers = 118 });
        course.Expenses.Add(new LeaderOvernightExpense { PayerId = leader.Id, Nights = 1, PricePerNight = 62, Place = "Cabane du Mont d'Or" });
        course.Expenses.Add(new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 23.40m, Route = "Yverdon – Vallorbe" });
        course.Expenses.Add(new GuideExpense { PayerId = b.Id, Amount = 450, GuideName = "Guide X" });
        course.Expenses.Add(new OtherExpense { PayerId = c.Id, Amount = 30, Label = "Location corde", Split = SplitGroup.Everyone });
        await store.SaveAsync(course);

        foreach (var lang in new[] { "fr", "de", "it" })
        {
            LocalizationManager.Instance.SetLanguage(lang);
            await Go("//courses");
            await Shot($"{lang}-1-courses");
            await Go($"course?id={course.Id}");
            await Shot($"{lang}-2-course");
            // Also capture the whole scrollable content of the course page, not only the visible part.
            if (Shell.Current.CurrentPage is ContentPage { Content: Grid grid } && grid.Children.OfType<ScrollView>().FirstOrDefault()?.Content is VisualElement full)
            {
                var path = await share.CaptureAsync(full, "course-full");
                File.Copy(path, Path.Combine(outDir, $"{lang}-2b-course-full.png"), true);
                log($"{lang}: page de saisie complète capturée");
            }
            await Go($"settlement?id={course.Id}");
            await Shot($"{lang}-3-settlement");
            if (Shell.Current.CurrentPage.BindingContext is ViewModels.SettlementViewModel vm)
            {
                log($"{lang} texte du décompte :\n{vm.BuildText()}");
                if (vm.ReceiptView is not null)
                {
                    var receipt = await share.CaptureAsync(vm.ReceiptView, "receipt");
                    File.Copy(receipt, Path.Combine(outDir, $"{lang}-4-receipt.png"), true);
                    log($"{lang}: image du décompte {new FileInfo(receipt).Length} octets");
                }
            }
            await Go("//sections");
            await Shot($"{lang}-5-sections");
            await Go($"section?id={section.Id}");
            await Shot($"{lang}-6-section");
            await Go("//settings");
            await Shot($"{lang}-7-settings");
        }

        LocalizationManager.Instance.SetLanguage(services.GetRequiredService<SettingsService>().Language);
        await store.DeleteAsync(course.Id);
    }
}
#endif
