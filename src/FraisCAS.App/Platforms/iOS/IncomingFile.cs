using Foundation;
using FraisCAS.Services;

namespace FraisCAS;

/// <summary>
/// Section files opened from another app on iOS ("Open in Frais CAS" from WhatsApp, Mail or Files). The JSON document
/// type is declared in Info.plist (CFBundleDocumentTypes); iOS copies the file into the app's Inbox folder.
/// </summary>
internal static class IncomingFile
{
    /// <summary>Imports the section file behind a URL opened by the app.</summary>
    /// <param name="url">The opened URL.</param>
    /// <returns>true if the URL was a file and was handled; false for other URLs.</returns>
    public static bool Handle(NSUrl url)
    {
        if (!url.IsFileUrl || url.Path is not { } path) return false;

        // Only needed for files opened in place; harmless for the copy in the Inbox folder.
        var scoped = url.StartAccessingSecurityScopedResource();
        string json;
        try
        {
            using var stream = File.OpenRead(path);
            json = SectionImporter.ReadSmallText(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MauiProgram.LogCrash(ex);
            json = ""; // shown as an invalid file
        }
        finally
        {
            if (scoped) url.StopAccessingSecurityScopedResource();
        }

        // The Inbox copy belongs to the app and is no longer needed once read.
        if (path.Contains("/Inbox/", StringComparison.Ordinal))
        {
            try { File.Delete(path); } catch (IOException) { /* left for iOS to clean up */ }
        }

        IPlatformApplication.Current?.Services.GetService<SectionImporter>()?.Receive(json, Path.GetFileName(path));
        return true;
    }
}
