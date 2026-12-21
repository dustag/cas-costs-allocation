using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Media;

namespace FraisCAS.Services;

/// <summary>Envoi du décompte : image (WhatsApp, Messages, e-mail… via la feuille de partage) ou texte.</summary>
public sealed class ShareService
{
    /// <summary>Rend la vue en PNG dans le cache et renvoie le chemin.</summary>
    public async Task<string> CaptureAsync(VisualElement view, string fileName)
    {
        var shot = await view.CaptureAsync() ?? throw new InvalidOperationException("Capture impossible");
        var safe = string.Concat(fileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var path = Path.Combine(FileSystem.CacheDirectory, $"{safe}.png");
        await using var file = File.Create(path);
        await shot.CopyToAsync(file, ScreenshotFormat.Png, 100);
        return path;
    }

    public Task ShareFileAsync(string path, string title) =>
        Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = title,
            File = new ShareFile(path, "image/png"),
        });

    public Task ShareTextAsync(string text, string title) =>
        Share.Default.RequestAsync(new ShareTextRequest { Text = text, Title = title });

    public async Task<bool> EmailAsync(string subject, string body, IEnumerable<string> to, string? attachmentPath)
    {
        if (!Email.Default.IsComposeSupported) return false;
        var message = new EmailMessage
        {
            Subject = subject,
            Body = body,
            BodyFormat = EmailBodyFormat.PlainText,
            To = to.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList(),
        };
        if (attachmentPath is not null) message.Attachments = [new EmailAttachment(attachmentPath)];
        await Email.Default.ComposeAsync(message);
        return true;
    }

    public async Task<bool> WhatsAppTextAsync(string text) =>
        await Launcher.Default.TryOpenAsync(new Uri("https://wa.me/?text=" + Uri.EscapeDataString(text)));

    public async Task<bool> SmsAsync(string text, IEnumerable<string> phones)
    {
        if (!Sms.Default.IsComposeSupported) return false;
        await Sms.Default.ComposeAsync(new SmsMessage(text, phones.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct()));
        return true;
    }
}
