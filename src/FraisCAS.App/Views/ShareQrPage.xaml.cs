using FraisCAS.Services;
using QRCoder;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Views;

/// <summary>Modal page showing the personal QR code of a member of a shared course.</summary>
public partial class ShareQrPage : ContentPage
{
    /// <summary>The person's link, encoded in the QR code.</summary>
    private readonly string _link;

    /// <summary>Creates the page.</summary>
    /// <param name="name">The person's name.</param>
    /// <param name="isLeader">Whether the person is a CdC (can edit the course).</param>
    /// <param name="link">The person's link.</param>
    private ShareQrPage(string name, bool isLeader, string link)
    {
        _link = link;
        Heading = T("Qr_Title", name);
        RoleText = T(isLeader ? "Qr_Editor" : "Qr_Reader");
        InitializeComponent();
        QrImage.Source = ImageSource.FromStream(() => new MemoryStream(Render(link)));
    }

    /// <summary>Gets the page title, with the person's name.</summary>
    public string Heading { get; }

    /// <summary>Gets what the person can do with the course.</summary>
    public string RoleText { get; }

    /// <summary>Shows the QR code of a person until the page is closed.</summary>
    /// <param name="name">The person's name.</param>
    /// <param name="isLeader">Whether the person is a CdC.</param>
    /// <param name="link">The person's link.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    public static Task ShowAsync(string name, bool isLeader, string link) =>
        Shell.Current.Navigation.PushModalAsync(new ShareQrPage(name, isLeader, link));

    /// <summary>Draws the QR code of a link.</summary>
    /// <param name="link">The link.</param>
    /// <returns>A PNG image.</returns>
    /// <remarks>
    /// Error correction level M (15 %): enough for a screen photographed at an angle, while keeping the modules large
    /// for a link of about 150 characters.
    /// </remarks>
    private static byte[] Render(string link)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(link, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(12);
    }

    /// <summary>Sends the link through the share sheet (WhatsApp, Messages…), for a member who is not nearby.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private async void OnShareClicked(object? sender, EventArgs e)
    {
        try
        {
            var share = IPlatformApplication.Current?.Services.GetService<ShareService>();
            if (share is not null) await share.ShareTextAsync(_link, Heading);
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void event handler: must not close the app
        }
    }

    /// <summary>Closes the page.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The event data.</param>
    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        try
        {
            await Navigation.PopModalAsync();
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void event handler: must not close the app
        }
    }
}
