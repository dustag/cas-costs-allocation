#if DEBUG
using FraisCAS.Core.Models;
using FraisCAS.Services;
using FraisCAS.Localization;

namespace FraisCAS;

/// <summary>
/// Auto-test de l'interface (Debug uniquement) : lancé si la variable d'environnement FRAISCAS_SELFTEST
/// contient un dossier de sortie. Parcourt les pages avec une course d'exemple, enregistre une image de
/// chaque page et un journal, puis ferme l'app.
/// </summary>
internal static class SelfTest
{
    public static void StartIfRequested()
    {
        var outDir = Environment.GetEnvironmentVariable("FRAISCAS_SELFTEST");
        if (string.IsNullOrEmpty(outDir)) return;
        Directory.CreateDirectory(outDir);
        _ = Task.Run(async () =>
        {
            var log = Path.Combine(outDir, "selftest.log");
            void Log(string m) => File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss}] {m}\n");
            try
            {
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
                MainThread.BeginInvokeOnMainThread(() => Application.Current?.Quit());
            }
        });
    }

    private static async Task RunAsync(string outDir, Action<string> log)
    {
        var services = IPlatformApplication.Current!.Services;
        var share = services.GetRequiredService<ShareService>();
        var store = services.GetRequiredService<CourseStore>();
        var sections = services.GetRequiredService<SectionStore>();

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

        async Task Go(string route)
        {
            log("-> " + route);
            await Shell.Current.GoToAsync(route);
        }

        var section = (await sections.GetDefaultAsync())!;
        log($"Section par défaut : {section.Name}");

        var leader = new Person { Name = "Anne Chef", IsLeader = true, Phone = "079 000 00 00" };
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
