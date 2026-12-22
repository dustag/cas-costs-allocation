using FraisCAS.Core.Models;
using Microsoft.Maui.ApplicationModel.Communication;

namespace FraisCAS.Services;

/// <summary>Picks a person from the device address book.</summary>
public sealed class ContactPickerService
{
    /// <summary>Opens the address book and converts the chosen contact into a <see cref="Person"/>.</summary>
    /// <returns>The chosen person (name, first phone number and e-mail), or null if the user cancelled.</returns>
    /// <exception cref="PermissionException">Thrown on Android/iOS when the contacts permission is denied.</exception>
    public async Task<Person?> PickAsync()
    {
        // Only mobile platforms require the runtime contacts permission.
        if (DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.iOS)
        {
            var status = await Permissions.CheckStatusAsync<Permissions.ContactsRead>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.ContactsRead>();
            if (status != PermissionStatus.Granted)
                throw new PermissionException("ContactsRead");
        }

        Contact? contact;
        try
        {
            // Fully qualified: on iOS, "Contacts" also names Apple's Contacts framework namespace.
            contact = await Microsoft.Maui.ApplicationModel.Communication.Contacts.Default.PickContactAsync();
        }
        catch (OperationCanceledException)
        {
            // MAUI reports a picker closed without a choice as a cancelled task (Android).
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
    }
}
