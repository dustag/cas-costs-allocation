namespace FraisCAS.Core.Models;

/// <summary>A person taking part in a course (participant or leader).</summary>
public sealed class Person
{
    /// <summary>Gets or sets the unique identifier of the person.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the number of the person in a shared course (1, 2, 3…, unique within the course only), or null
    /// while the course is not shared. The server knows people by this number and their access token, never by name.
    /// </summary>
    public int? ShareId { get; set; }

    /// <summary>Gets or sets the display name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets the optional phone number (used for sharing and TWINT).</summary>
    public string? Phone { get; set; }

    /// <summary>Gets or sets the optional e-mail address.</summary>
    public string? Email { get; set; }

    /// <summary>Gets or sets whether the person is a tour/course leader: leaders do not pay their share of costs split among participants.</summary>
    public bool IsLeader { get; set; }

    /// <summary>
    /// Gets or sets whether the person goes to the start of the course by their own means instead of
    /// travelling with the group. Such a participant only pays their part of the leaders' share of the
    /// car costs (common usage, depends on the section). Ignored for leaders.
    /// </summary>
    public bool TravelsIndependently { get; set; }

    /// <summary>Gets whether the person is a participant (not a leader) who travels by their own means.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsIndependentParticipant => !IsLeader && TravelsIndependently;
}
