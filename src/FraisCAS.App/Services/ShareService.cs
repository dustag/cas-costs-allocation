using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Media;

namespace FraisCAS.Services;

/// <summary>Sends the settlement: image (WhatsApp, Messages, e-mail… through the share sheet) or text.</summary>
public sealed class ShareService
{
    /// <summary>Renders the view as a PNG in the cache folder.</summary>
    /// <param name="view">The view to capture.</param>
    /// <param name="fileName">The file name without extension; invalid characters are replaced by '_'.</param>
    /// <returns>The full path of the PNG file.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the platform cannot capture the view.</exception>
    public async Task<string> CaptureAsync(VisualElement view, string fileName)
    {
        var safe = string.Concat(fileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var path = Path.Combine(FileSystem.CacheDirectory, $"{safe}.png");
        await using var file = File.Create(path);
#if ANDROID
        // MAUI's CaptureAsync uses PixelCopy on Android, which copies the visible screen area:
        // the parts of a long receipt below the fold are lost and the tab bar is drawn over it.
        // Drawing the native view into a bitmap renders its whole laid-out height instead.
        if (view.Handler?.PlatformView is Android.Views.View native && native.Width > 0 && native.Height > 0)
        {
            await RenderAndroidViewAsync(native, file);
            return path;
        }
#endif
        var shot = await view.CaptureAsync() ?? throw new InvalidOperationException("Capture impossible");
        await shot.CopyToAsync(file, ScreenshotFormat.Png, 100);
        return path;
    }

#if ANDROID
    /// <summary>Draws a native Android view, including its off-screen part, into a PNG stream.</summary>
    /// <param name="native">The laid-out native view to render.</param>
    /// <param name="output">The stream receiving the PNG data.</param>
    /// <returns>A task that completes when the PNG has been written.</returns>
    private static async Task RenderAndroidViewAsync(Android.Views.View native, Stream output)
    {
        using var bitmap = Android.Graphics.Bitmap.CreateBitmap(native.Width, native.Height, Android.Graphics.Bitmap.Config.Argb8888!)!;
        using (var canvas = new Android.Graphics.Canvas(bitmap))
        {
            canvas.DrawColor(Android.Graphics.Color.White); // the receipt is meant to be read on a white background
            native.Draw(canvas);
        }
        await bitmap.CompressAsync(Android.Graphics.Bitmap.CompressFormat.Png!, 100, output);
    }
#endif

    /// <summary>Opens the system share sheet with a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="title">The title of the share sheet.</param>
    /// <param name="contentType">The MIME type of the file; a PNG image by default.</param>
    /// <returns>A task that completes when the share sheet is closed.</returns>
    public Task ShareFileAsync(string path, string title, string contentType = "image/png") =>
        Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = title,
            File = new ShareFile(path, contentType),
        });

    /// <summary>Opens the system share sheet with plain text.</summary>
    /// <param name="text">The text to share.</param>
    /// <param name="title">The title of the share sheet.</param>
    /// <returns>A task that completes when the share sheet is closed.</returns>
    public Task ShareTextAsync(string text, string title) =>
        Share.Default.RequestAsync(new ShareTextRequest { Text = text, Title = title });

    /// <summary>Opens the e-mail composer with the settlement.</summary>
    /// <param name="subject">The e-mail subject.</param>
    /// <param name="body">The plain-text body.</param>
    /// <param name="to">The recipient addresses; blank and duplicate addresses are removed.</param>
    /// <param name="attachmentPath">Optional path of a file to attach.</param>
    /// <returns>true if the composer was opened; false if e-mail is not supported on the device.</returns>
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

    /// <summary>
    /// Opens WhatsApp with a prefilled text through the wa.me link (the user then picks the chat).
    /// Images cannot be passed this way; they go through the share sheet.
    /// </summary>
    /// <param name="text">The message text.</param>
    /// <returns>true if the link could be opened; otherwise false.</returns>
    public async Task<bool> WhatsAppTextAsync(string text) =>
        await Launcher.Default.TryOpenAsync(new Uri("https://wa.me/?text=" + Uri.EscapeDataString(text)));

    /// <summary>Opens the SMS composer with the settlement text.</summary>
    /// <param name="text">The message text.</param>
    /// <param name="phones">The recipient phone numbers; blank and duplicate numbers are removed.</param>
    /// <returns>true if the composer was opened; false if SMS is not supported on the device.</returns>
    public async Task<bool> SmsAsync(string text, IEnumerable<string> phones)
    {
        if (!Sms.Default.IsComposeSupported) return false;
        await Sms.Default.ComposeAsync(new SmsMessage(text, phones.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct()));
        return true;
    }
}
