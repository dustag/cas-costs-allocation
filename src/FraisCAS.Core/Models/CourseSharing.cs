namespace FraisCAS.Core.Models;

/// <summary>What this phone may do with a shared course.</summary>
public enum ShareRole
{
    /// <summary>Sees the course but cannot change it (participant).</summary>
    Reader,

    /// <summary>Can change the course (CdC).</summary>
    Editor,

    /// <summary>Put the course online: can change it, and delete it from the server.</summary>
    Owner,
}

/// <summary>
/// The online state of a shared course, kept on this phone only: never sent to the server or to other phones as such.
/// </summary>
public sealed class CourseSharing
{
    /// <summary>Gets or sets the identifier of the course on the server (random, assigned by the server).</summary>
    public long ServerId { get; set; }

    /// <summary>Gets or sets the revision of the server copy this phone last saw.</summary>
    public long Revision { get; set; }

    /// <summary>Gets or sets what this phone may do with the course.</summary>
    public ShareRole Role { get; set; }

    /// <summary>Gets or sets the access token of this phone (owner token, or the token of the person's link).</summary>
    public string Token { get; set; } = "";

    /// <summary>Gets or sets the person of the course this phone's link belongs to (null for the owner).</summary>
    public int? PersonShareId { get; set; }

    /// <summary>Gets or sets the key of the encrypted texts (names, contacts, title…), base64url.</summary>
    public string Key { get; set; } = "";

    /// <summary>Gets or sets the key of the CdC-only data (the people's tokens), base64url; null for a reader.</summary>
    public string? EditorKey { get; set; }

    /// <summary>
    /// Gets or sets the access token of each person, by share id. Known to CdC only, so that they can show the QR code
    /// of anyone in the course.
    /// </summary>
    public Dictionary<int, string> PersonTokens { get; set; } = [];

    /// <summary>
    /// Gets or sets the course as it was at the last synchronisation (JSON), the common ancestor of the three-way merge
    /// between local changes and changes from other CdC.
    /// </summary>
    public string? BaseJson { get; set; }

    /// <summary>
    /// Gets or sets the shared expenses as they were at the last synchronisation (JSON), or null for none. Kept apart
    /// from <see cref="BaseJson"/> because every member sends their own shared expenses, one by one, while only the
    /// CdC send the rest of the course.
    /// </summary>
    public string? SharedBaseJson { get; set; }

    /// <summary>Gets or sets the revision of the shared expenses on the server this phone last saw.</summary>
    public long SharedRevision { get; set; }

    /// <summary>
    /// Gets or sets whether the people's tokens changed and the editor blob must be sent again. Changes to the course
    /// itself are found by comparing it with <see cref="BaseJson"/>.
    /// </summary>
    public bool Dirty { get; set; }

    /// <summary>Gets or sets when the course was last synchronised (local time), or null.</summary>
    public DateTime? LastSync { get; set; }

    /// <summary>
    /// Gets or sets whether the course no longer synchronises: its link was revoked, or it was deleted from the server.
    /// The local copy stays, read-only.
    /// </summary>
    public bool Detached { get; set; }

    /// <summary>Gets whether this phone may change the course.</summary>
    public bool CanEdit => !Detached && Role != ShareRole.Reader;
}
