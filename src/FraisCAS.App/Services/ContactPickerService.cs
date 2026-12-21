using FraisCAS.Core.Models;
using Microsoft.Maui.ApplicationModel.Communication;

namespace FraisCAS.Services;

public sealed class ContactPickerService
{
    /// <summary>Ouvre le carnet d'adresses ; null si annulé ou refusé.</summary>
    public async Task<Person?> PickAsync()
    {
        if (DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.iOS)
        {
            var status = await Permissions.CheckStatusAsync<Permissions.ContactsRead>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.ContactsRead>();
            if (status != PermissionStatus.Granted)
                throw new PermissionException("ContactsRead");
        }

        var contact = await Contacts.Default.PickContactAsync();
        if (contact is null) return null;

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
