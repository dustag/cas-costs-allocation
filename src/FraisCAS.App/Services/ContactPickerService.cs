using FraisCAS.Core.Models;
using Microsoft.Maui.ApplicationModel.Communication;

namespace FraisCAS.Services;

/// <summary>
/// Picks a person from the device address book with the system picker, which gives access to the chosen contact
/// only: the app never asks for permission to read the whole address book.
/// </summary>
public sealed class ContactPickerService
{
    /// <summary>Opens the address book and converts the chosen contact into a <see cref="Person"/>.</summary>
    /// <returns>
    /// The chosen person (name, first phone number and e-mail; no e-mail before Android 17), or null if the user
    /// cancelled.
    /// </returns>
    /// <exception cref="FeatureNotSupportedException">Thrown when the device has no contact picker.</exception>
    public async Task<Person?> PickAsync()
    {
#if ANDROID
        // MAUI's picker needs READ_CONTACTS to read the phone numbers and e-mails: use the system pickers instead.
        return await ContactPicker.PickAsync();
#else
        // iOS (CNContactPickerViewController) and Windows (ContactPicker) pickers need no permission.
        Contact? contact;
        try
        {
            // Fully qualified: on iOS, "Contacts" also names Apple's Contacts framework namespace.
            contact = await Microsoft.Maui.ApplicationModel.Communication.Contacts.Default.PickContactAsync();
        }
        catch (OperationCanceledException)
        {
            // A picker closed without a choice may be reported as a cancelled task.
            return null;
        }
        if (contact is null) return null;

        // Some contacts have no display name: rebuild it from given and family names.
        var name = !string.IsNullOrWhiteSpace(contact.DisplayName)
            ? contact.DisplayName
            : $"{contact.GivenName} {contact.FamilyName}".Trim();

        return new Person
        {
            Name = name,
            Phone = contact.Phones.FirstOrDefault()?.PhoneNumber,
            Email = contact.Emails.FirstOrDefault()?.EmailAddress,
        };
#endif
    }
}
