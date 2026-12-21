using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace FraisCAS.Services;

/// <summary>
/// TWINT ne propose pas d'API publique pour les paiements entre particuliers (P2P) :
/// on ne peut ni pré-remplir un envoi ni une demande d'argent. L'app copie donc le montant
/// dans le presse-papiers puis ouvre l'application TWINT ; l'utilisateur choisit
/// « Envoyer » ou « Demander » et le contact.
/// </summary>
public sealed class TwintService
{
#if ANDROID
    // Application TWINT générique ; les apps TWINT des banques ont d'autres identifiants.
    private static readonly string[] AndroidPackages = ["ch.twint.payment"];
#endif

    public async Task<bool> PrepareAndOpenAsync(decimal amount)
    {
        await Clipboard.Default.SetTextAsync(amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        if (await TryOpenAppAsync()) return true;

        await Launcher.Default.TryOpenAsync(new Uri("https://www.twint.ch"));
        return false;
    }

    private static async Task<bool> TryOpenAppAsync()
    {
#if ANDROID
        var context = Platform.CurrentActivity ?? Android.App.Application.Context;
        foreach (var package in AndroidPackages)
        {
            var intent = context.PackageManager?.GetLaunchIntentForPackage(package);
            if (intent is null) continue;
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            context.StartActivity(intent);
            return true;
        }
        return false;
#elif IOS
        // Schémas déclarés par les apps TWINT (générique et banques) dans LSApplicationQueriesSchemes.
        for (var i = 1; i <= 20; i++)
        {
            var uri = new Uri($"twint-issuer{i}://");
            if (await Launcher.Default.CanOpenAsync(uri))
                return await Launcher.Default.TryOpenAsync(uri);
        }
        return false;
#else
        await Task.CompletedTask;
        return false; // pas d'app TWINT sur Windows
#endif
    }
}
