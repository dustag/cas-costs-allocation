namespace FraisCAS.Core.Models;

/// <summary>A person taking part in a course (participant or leader).</summary>
public sealed class Person
{
    /// <summary>Gets or sets the unique identifier of the person.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the display name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets the optional phone number (used for sharing and TWINT).</summary>
    public string? Phone { get; set; }

    /// <summary>Gets or sets the optional e-mail address.</summary>
    public string? Email { get; set; }

    /// <summary>Gets or sets whether the person is a tour/course leader: leaders do not pay their share of costs split among participants.</summary>
    public bool IsLeader { get; set; }
}
