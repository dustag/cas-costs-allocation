using Android.App;
using Android.Content;
using Android.Provider;
using AndroidUri = Android.Net.Uri;
// Android.App also has a Person type.
using Person = FraisCAS.Core.Models.Person;

namespace FraisCAS;

/// <summary>
/// Picks one contact with the system pickers, which give the app access to the chosen contact only, without the
/// READ_CONTACTS permission (Google Play restricts that permission to apps the picker cannot serve).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Android 17 (API 37) and later: the Contacts Picker (<see cref="ContactsPickerSessionContract"/>) returns the
/// name, phone number and e-mail address of the chosen contact.</item>
/// <item>Earlier versions: the phone number picker (<see cref="Intent.ActionPick"/> on the phone numbers) grants read
/// access to the chosen number and its contact name. There is no permission-free way to get the e-mail address there,
/// so it is left empty and can be typed in the person form.</item>
/// </list>
/// The result comes back through <see cref="MainActivity"/>, which forwards <c>OnActivityResult</c> here.
/// </remarks>
internal static class ContactPicker
{
    /// <summary>Request code of the picker activity, unique within <see cref="MainActivity"/>.</summary>
    private const int RequestCode = 4711;

    /// <summary>Column of the data value (phone number, e-mail address) in <c>ContactsContract.Data</c> rows.</summary>
    private const string Data1Column = "data1";

    /// <summary>Column of the MIME type of a <c>ContactsContract.Data</c> row.</summary>
    private const string MimeTypeColumn = "mimetype";

    /// <summary>Column of the contact's display name, joined into <c>ContactsContract.Data</c> rows.</summary>
    private const string DisplayNameColumn = "display_name";

    /// <summary>The pick in progress, completed by <see cref="OnActivityResult"/>.</summary>
    private static TaskCompletionSource<Person?>? pending;

    /// <summary>Opens the system contact picker.</summary>
    /// <returns>The chosen person (name, phone number and, on Android 17+, e-mail), or null if the user cancelled.</returns>
    /// <exception cref="FeatureNotSupportedException">Thrown when no app on the device can pick a contact.</exception>
    public static Task<Person?> PickAsync()
    {
        var activity = Platform.CurrentActivity ?? throw new FeatureNotSupportedException("No current activity");

        // A pick still open (activity result lost) is abandoned rather than blocking every later pick.
        pending?.TrySetResult(null);
        var tcs = new TaskCompletionSource<Person?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending = tcs;

        Intent intent;
        if (OperatingSystem.IsAndroidVersionAtLeast(37))
        {
            intent = new Intent(ContactsPickerSessionContract.ActionPickContacts);
            // StructuredName is requested too: the picker only lists contacts having at least one requested field,
            // so a contact without phone number or e-mail can still be chosen.
            intent.PutStringArrayListExtra(ContactsPickerSessionContract.ExtraPickContactsRequestedDataFields,
            [
                ContactsContract.CommonDataKinds.StructuredName.ContentItemType,
                ContactsContract.CommonDataKinds.Phone.ContentItemType,
                ContactsContract.CommonDataKinds.Email.ContentItemType,
            ]);
            intent.PutExtra(ContactsPickerSessionContract.ExtraPickContactsSelectionLimit, 1);
        }
        else
        {
            intent = new Intent(Intent.ActionPick);
            intent.SetType(ContactsContract.CommonDataKinds.Phone.ContentType);
        }

        try
        {
            activity.StartActivityForResult(intent, RequestCode);
        }
        catch (ActivityNotFoundException)
        {
            pending = null;
            throw new FeatureNotSupportedException("No contact picker");
        }
        return tcs.Task;
    }

    /// <summary>Completes the pick in progress with the picker's result.</summary>
    /// <param name="activity">The main activity, used to read the granted contact data.</param>
    /// <param name="requestCode">The request code of the finished activity.</param>
    /// <param name="resultCode">Its result code.</param>
    /// <param name="data">Its result: the URI of the picker session (Android 17+) or of the chosen phone number.</param>
    /// <returns>true if the result belonged to the contact picker.</returns>
    public static bool OnActivityResult(Activity activity, int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != RequestCode) return false;
        var tcs = pending;
        pending = null;
        if (tcs is null) return true;

        try
        {
            tcs.TrySetResult(resultCode == Result.Ok && data?.Data is { } uri ? Read(activity, uri) : null);
        }
        catch (Exception ex)
        {
            // The grant is one-time and the provider may refuse a column: report it to the caller, never crash.
            tcs.TrySetException(ex);
        }
        return true;
    }

    /// <summary>Reads the chosen contact from the URI the picker granted access to.</summary>
    /// <param name="activity">The activity whose content resolver reads the URI.</param>
    /// <param name="uri">The session URI (Android 17+) or the phone number data URI (earlier versions).</param>
    /// <returns>The person, or null if the URI held no usable row.</returns>
    private static Person? Read(Activity activity, AndroidUri uri)
    {
        // No projection: a session URI returns ContactsContract.Data rows and refuses selections, and both URIs
        // carry the columns read below. Missing columns are skipped rather than assumed.
        using var cursor = activity.ContentResolver?.Query(uri, null, null, null, null);
        if (cursor is null) return null;

        string? name = null, phone = null, email = null;
        var nameIndex = cursor.GetColumnIndex(DisplayNameColumn);
        var mimeIndex = cursor.GetColumnIndex(MimeTypeColumn);
        var dataIndex = cursor.GetColumnIndex(Data1Column);
        while (cursor.MoveToNext())
        {
            if (nameIndex >= 0) name ??= NullIfBlank(cursor.GetString(nameIndex));
            if (dataIndex < 0) continue;
            var value = NullIfBlank(cursor.GetString(dataIndex));
            // The phone number picker returns a single phone row; a session returns one row per requested field.
            var mime = mimeIndex >= 0 ? cursor.GetString(mimeIndex) : ContactsContract.CommonDataKinds.Phone.ContentItemType;
            if (mime == ContactsContract.CommonDataKinds.Phone.ContentItemType) phone ??= value;
            else if (mime == ContactsContract.CommonDataKinds.Email.ContentItemType) email ??= value;
            else if (mime == ContactsContract.CommonDataKinds.StructuredName.ContentItemType) name ??= value;
        }

        if (name is null && phone is null) return null;
        return new Person { Name = name ?? phone!, Phone = phone, Email = email };
    }

    /// <summary>Turns an empty or blank string into null.</summary>
    /// <param name="value">The value read from the cursor.</param>
    /// <returns>The trimmed value, or null.</returns>
    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
