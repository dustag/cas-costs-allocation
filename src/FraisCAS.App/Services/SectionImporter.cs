using FraisCAS.Core.Models;
using FraisCAS.Core.Services;
using FraisCAS.ViewModels;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Services;

/// <summary>
/// Imports a section file exported by another user, whether picked with the "Import" button or opened from another
/// app (a file received through WhatsApp or e-mail and opened with Frais CAS).
/// </summary>
/// <param name="sections">The section store.</param>
public sealed class SectionImporter(SectionStore sections)
{
    /// <summary>
    /// Largest file accepted, in bytes. A section file is well under 1 KiB: anything much larger is not one, and is
    /// refused before it is read into memory.
    /// </summary>
    public const int MaxFileSize = 64 * 1024;

    /// <summary>
    /// Reads a text file of at most <see cref="MaxFileSize"/> bytes. Synchronous on purpose: it is called from Android
    /// activity callbacks, where waiting on an asynchronous read would block the main thread its continuation needs.
    /// </summary>
    /// <param name="stream">The file content.</param>
    /// <returns>The text; an empty string when the file is too large (it is then refused as invalid).</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    public static string ReadSmallText(Stream stream)
    {
        // The length is not always known (content streams): read one byte more than allowed to detect a larger file.
        var buffer = new byte[MaxFileSize + 1];
        int read = 0, n;
        while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0) read += n;
        return read > MaxFileSize ? "" : System.Text.Encoding.UTF8.GetString(buffer, 0, read);
    }

    /// <summary>File received from another app and not imported yet, or null.</summary>
    private (string Json, string FileName)? _pending;

    /// <summary>Whether a received file is being imported (its dialogs are open).</summary>
    private bool _processing;

    /// <summary>Raised on the main thread after a section has been added or replaced.</summary>
    public event EventHandler? Imported;

    /// <summary>
    /// Imports a section file. When a section with the same name exists, its parameters are replaced only after
    /// confirmation; it keeps its identifier, so courses linked to it and the default choice stay.
    /// </summary>
    /// <param name="json">The content of the file.</param>
    /// <param name="fileName">The name of the file, shown when it is not a section file.</param>
    /// <returns>true if a section was added or replaced; false if the file is invalid or the user cancelled.</returns>
    public async Task<bool> ImportAsync(string json, string fileName)
    {
        Section imported;
        try
        {
            imported = SectionExchange.Deserialize(json);
        }
        catch (FormatException)
        {
            await Dialogs.AlertAsync(T("Sections_Import"), T("Sections_ImportInvalid", fileName));
            return false;
        }

        if (await sections.FindByNameAsync(imported.Name) is { } existing)
        {
            if (!await Dialogs.ConfirmAsync(T("Sections_Import"), T("Sections_ImportReplace", existing.Name), T("Sections_ImportReplaceAccept")))
                return false;
            // Courses keep their own copy of the parameters: replacing those of the section does not change them.
            existing.Parameters = imported.Parameters;
            await sections.SaveAsync(existing);
        }
        else
        {
            await sections.SaveAsync(imported);
        }

        Imported?.Invoke(this, EventArgs.Empty);
        await Dialogs.AlertAsync(T("Sections_Import"), T("Sections_Imported", imported.Name));
        return true;
    }

    /// <summary>
    /// Receives a file opened from another app (platform code), and imports it once the app is shown: on a cold
    /// start the shell does not exist yet when the file arrives.
    /// </summary>
    /// <param name="json">The content of the file, already read (the permission to read it may not last).</param>
    /// <param name="fileName">The name of the file.</param>
    public void Receive(string json, string fileName)
    {
        _pending = (json, fileName);
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await ProcessPendingAsync();
            }
            catch (Exception ex)
            {
                MauiProgram.LogCrash(ex); // fire-and-forget on the main thread: must not close the app
            }
        });
    }

    /// <summary>Gets whether a received file is waiting to be imported or being imported (its dialogs may be open).</summary>
    public bool IsBusy => _pending is not null || _processing;

    /// <summary>Imports the pending file, if any, after showing the section list.</summary>
    /// <returns>A task that completes when the import is done or cancelled.</returns>
    private async Task ProcessPendingAsync()
    {
        // Cold start: wait (up to 10 s) for the shell and its first page, so that the dialogs have a page to show on.
        for (var i = 0; i < 100 && Shell.Current?.CurrentPage?.Handler is null; i++)
            await Task.Delay(100);
        // A second file received while the dialogs of the first one are open waits for them, then is imported.
        if (_processing || Shell.Current is null) return;

        _processing = true;
        try
        {
            while (_pending is { } file)
            {
                _pending = null;
                await Shell.Current.GoToAsync("//sections");
                await ImportAsync(file.Json, file.FileName);
            }
        }
        finally
        {
            _processing = false;
        }
    }
}
