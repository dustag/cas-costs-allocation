using System.Text.Json;
using System.Text.Json.Serialization;
using FraisCAS.Core.Models;

namespace FraisCAS.Core.Services;

/// <summary>
/// Converts a section to and from the file shared between users ("export" and "import" of a section).
/// The file holds the name and the parameters only: the identifier is local to each device, and the
/// "default section" choice belongs to the user who imports it.
/// </summary>
public static class SectionExchange
{
    /// <summary>Value of the "format" member, which identifies a section file among other JSON files.</summary>
    public const string FormatName = "fraiscas-section";

    /// <summary>Version of the file layout written by <see cref="Serialize(Section)"/>.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Recommended file extension, so that the file opens as JSON everywhere.</summary>
    public const string FileExtension = ".json";

    /// <summary>Serializer options: indented so that the file stays readable, camelCase like most JSON files.</summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        // Amounts must be numbers; a number written as a string ("0.70") is still accepted when reading.
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>Layout of the shared file.</summary>
    private sealed class SectionFile
    {
        /// <summary>Gets or sets the format marker; must be <see cref="FormatName"/>.</summary>
        public string? Format { get; set; }

        /// <summary>Gets or sets the layout version.</summary>
        public int Version { get; set; }

        /// <summary>Gets or sets the section name.</summary>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the parameters. Members missing from the file (e.g. written by an older version of the
        /// app) keep their default values; unknown members (written by a newer version) are ignored.
        /// </summary>
        public CostParameters? Parameters { get; set; }
    }

    /// <summary>Writes a section to the shared file format.</summary>
    /// <param name="section">The section to export.</param>
    /// <returns>The JSON text of the file.</returns>
    public static string Serialize(Section section) => JsonSerializer.Serialize(new SectionFile
    {
        Format = FormatName,
        Version = CurrentVersion,
        Name = section.Name,
        Parameters = section.Parameters,
    }, Options);

    /// <summary>Reads a section from the shared file format.</summary>
    /// <param name="json">The JSON text of the file.</param>
    /// <returns>A new section, with a new identifier, the name and the parameters of the file.</returns>
    /// <exception cref="FormatException">
    /// The text is not JSON, is not a section file, comes from a newer, incompatible layout, has no name or
    /// contains a negative amount.
    /// </exception>
    public static Section Deserialize(string json)
    {
        SectionFile? file;
        try
        {
            file = JsonSerializer.Deserialize<SectionFile>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new FormatException("The file is not valid JSON.", ex);
        }

        if (file is null || file.Format != FormatName)
            throw new FormatException("The file is not a section file.");
        // A future layout may change the meaning of members: refuse it rather than import wrong amounts.
        if (file.Version < 1 || file.Version > CurrentVersion)
            throw new FormatException($"Unsupported section file version {file.Version}.");
        if (string.IsNullOrWhiteSpace(file.Name))
            throw new FormatException("The section has no name.");

        var p = file.Parameters ?? new CostParameters();
        if (p.RatePerKm < 0 || p.MaxOvernightPerNight < 0 || p.RoundingStep < 0 || p.ContributionPerDay < 0
            || p.CascoPerPerson < 0 || p.OvernightFlatRate < 0 || p.MaxOvernightPerPerson < 0)
            throw new FormatException("The section contains a negative amount.");

        return new Section { Name = file.Name.Trim(), Parameters = p };
    }

    /// <summary>Builds a file name for an exported section, e.g. "Section Yverdon.json".</summary>
    /// <param name="sectionName">The section name.</param>
    /// <param name="prefix">The translated word put before the name (e.g. "Section").</param>
    /// <returns>The file name, with characters that are invalid in file names replaced by '_'.</returns>
    public static string FileName(string sectionName, string prefix)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var safe = string.Concat($"{prefix} {sectionName}".Trim().Select(c => invalid.Contains(c) ? '_' : c));
        return safe + FileExtension;
    }
}
