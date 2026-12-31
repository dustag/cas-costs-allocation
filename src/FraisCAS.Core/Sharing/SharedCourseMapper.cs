using System.Text.Json;
using System.Text.Json.Nodes;
using FraisCAS.Core.Models;

namespace FraisCAS.Core.Sharing;

/// <summary>A course as sent to the server: a document of numbers and ids, plus two encrypted blobs.</summary>
/// <param name="Document">The part the server reads: dates, parameters, people's roles, expenses' numbers. No text.</param>
/// <param name="PrivateBlob">The texts (title, names, contacts, places…), encrypted with the key of every link.</param>
/// <param name="EditorBlob">The people's access tokens, encrypted with the key of CdC links only; null for a reader.</param>
public sealed record SharedPayload(JsonObject Document, string PrivateBlob, string? EditorBlob);

/// <summary>
/// Converts a course to the shared form and back. The server only ever sees numbers and random ids: every text that
/// could identify someone (names, phone numbers, emails, title, notes, places) goes into the encrypted blob.
/// </summary>
/// <remarks>
/// The document keeps the model's own JSON names (PascalCase, "kind" for the type of expense), so the shared form and
/// the stored files are the same model: only the listed text properties are moved out. People and expenses keep their
/// random Guid (<c>Id</c>), which the merge uses to match them across phones, and get a per-course number
/// (<c>ShareId</c>), which the server uses for the access tokens.
/// </remarks>
public static class SharedCourseMapper
{
    /// <summary>Text properties of the course, moved to the encrypted blob.</summary>
    internal static readonly string[] CourseTexts = ["Title", "Notes", "SectionName"];

    /// <summary>Text properties of a person, moved to the encrypted blob.</summary>
    internal static readonly string[] PersonTexts = ["Name", "Phone", "Email"];

    /// <summary>Text properties of the expenses (each type has some of them), moved to the encrypted blob.</summary>
    internal static readonly string[] ExpenseTexts = ["Label", "Place", "Route", "GuideName"];

    /// <summary>Properties that only make sense on this phone and are never shared.</summary>
    private static readonly string[] LocalOnly = ["Sharing", "CreatedAt", "UpdatedAt"];

    /// <summary>Serializer options of the shared form: the model's defaults, compact.</summary>
    private static readonly JsonSerializerOptions Options = new();

    /// <summary>Gives a share number to every person and expense that has none yet (highest number + 1).</summary>
    /// <param name="course">The course; changed in place.</param>
    public static void AssignShareIds(Course course)
    {
        var next = course.People.Max(p => p.ShareId) ?? 0;
        foreach (var p in course.People.Where(p => p.ShareId is null)) p.ShareId = ++next;
        next = course.Expenses.Max(e => e.ShareId) ?? 0;
        foreach (var e in course.Expenses.Where(e => e.ShareId is null)) e.ShareId = ++next;
    }

    /// <summary>Builds the shared form of a course.</summary>
    /// <param name="course">The course; its people and expenses must have share numbers (<see cref="AssignShareIds"/>).</param>
    /// <param name="key">The key of the private blob, base64url.</param>
    /// <param name="editorKey">The key of the editor blob, base64url; null to leave the editor blob out.</param>
    /// <returns>The document and the encrypted blobs.</returns>
    /// <exception cref="InvalidOperationException">A person or an expense has no share number.</exception>
    public static SharedPayload Export(Course course, string key, string? editorKey)
    {
        var doc = JsonSerializer.SerializeToNode(course, Options)!.AsObject();
        foreach (var name in LocalOnly) doc.Remove(name);

        var secret = new JsonObject
        {
            ["Course"] = MoveTexts(doc, CourseTexts),
            ["People"] = MoveEntityTexts(doc["People"]!.AsArray(), PersonTexts),
            ["Expenses"] = MoveEntityTexts(doc["Expenses"]!.AsArray(), ExpenseTexts),
        };
        var privateBlob = CourseCrypto.Encrypt(secret.ToJsonString(), key);

        string? editorBlob = null;
        if (editorKey is not null)
        {
            var tokens = course.Sharing?.PersonTokens ?? [];
            editorBlob = CourseCrypto.Encrypt(JsonSerializer.Serialize(tokens, Options), editorKey);
        }
        return new SharedPayload(doc, privateBlob, editorBlob);
    }

    /// <summary>
    /// Serializes the shared content of a course, without its local-only properties: two courses with the same
    /// canonical form look the same to every member. Used to detect unsent changes against the last synchronised copy.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <returns>The canonical JSON text.</returns>
    public static string Canonical(Course course)
    {
        var doc = JsonSerializer.SerializeToNode(course, Options)!.AsObject();
        foreach (var name in LocalOnly) doc.Remove(name);
        return doc.ToJsonString();
    }

    /// <summary>Reads a course from its canonical form.</summary>
    /// <param name="canonical">The text returned by <see cref="Canonical"/>.</param>
    /// <returns>The course, without sharing state.</returns>
    /// <exception cref="JsonException">The text is not a course.</exception>
    public static Course FromCanonical(string canonical) =>
        JsonSerializer.Deserialize<Course>(canonical, Options) ?? throw new JsonException("Empty course.");

    /// <summary>Rebuilds a course from its shared form.</summary>
    /// <param name="document">The document received from the server.</param>
    /// <param name="privateBlob">The encrypted texts.</param>
    /// <param name="key">The key of the private blob, base64url.</param>
    /// <returns>The course, without sharing state (the caller sets it).</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">Wrong key or altered blob.</exception>
    /// <exception cref="JsonException">The document or the blob is not a valid course.</exception>
    public static Course Import(JsonObject document, string privateBlob, string key)
    {
        var doc = document.DeepClone().AsObject();
        var secret = JsonNode.Parse(CourseCrypto.Decrypt(privateBlob, key))?.AsObject()
                     ?? throw new JsonException("Empty private blob.");

        RestoreTexts(doc, secret["Course"]?.AsObject());
        RestoreEntityTexts(doc["People"]?.AsArray(), secret["People"]?.AsObject());
        RestoreEntityTexts(doc["Expenses"]?.AsArray(), secret["Expenses"]?.AsObject());
        return doc.Deserialize<Course>(Options) ?? throw new JsonException("Empty course document.");
    }

    /// <summary>Reads the people's access tokens from the editor blob.</summary>
    /// <param name="editorBlob">The encrypted tokens.</param>
    /// <param name="editorKey">The key of the editor blob, base64url.</param>
    /// <returns>The token of each person, by share number.</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">Wrong key or altered blob.</exception>
    /// <exception cref="JsonException">The blob does not hold a token table.</exception>
    public static Dictionary<int, string> ReadTokens(string editorBlob, string editorKey) =>
        JsonSerializer.Deserialize<Dictionary<int, string>>(CourseCrypto.Decrypt(editorBlob, editorKey), Options) ?? [];

    /// <summary>Moves text properties out of a JSON object.</summary>
    /// <param name="source">The object; the properties are removed from it.</param>
    /// <param name="names">The names of the properties to move.</param>
    /// <returns>A new object holding the moved properties (those present).</returns>
    private static JsonObject MoveTexts(JsonObject source, string[] names)
    {
        var moved = new JsonObject();
        foreach (var name in names)
        {
            if (source.Remove(name, out var value)) moved[name] = value;
        }
        return moved;
    }

    /// <summary>Moves the text properties of each entity of an array, indexed by share number.</summary>
    /// <param name="entities">The people or expenses; their texts are removed.</param>
    /// <param name="names">The text properties.</param>
    /// <returns>An object mapping each share number to the moved texts.</returns>
    /// <exception cref="InvalidOperationException">An entity has no share number.</exception>
    private static JsonObject MoveEntityTexts(JsonArray entities, string[] names)
    {
        var result = new JsonObject();
        foreach (var entity in entities.Select(e => e!.AsObject()))
        {
            var id = entity["ShareId"]?.GetValue<int?>()
                     ?? throw new InvalidOperationException("Every person and expense needs a share number.");
            result[id.ToString(System.Globalization.CultureInfo.InvariantCulture)] = MoveTexts(entity, names);
        }
        return result;
    }

    /// <summary>Puts moved texts back into a JSON object.</summary>
    /// <param name="target">The object.</param>
    /// <param name="texts">The texts, or null for none.</param>
    private static void RestoreTexts(JsonObject target, JsonObject? texts)
    {
        if (texts is null) return;
        foreach (var (name, value) in texts.ToList())
        {
            // Appended after "kind": a polymorphic expense must start with its type discriminator.
            target[name] = value?.DeepClone();
        }
    }

    /// <summary>Puts the texts of each entity back, matched by share number.</summary>
    /// <param name="entities">The people or expenses, or null.</param>
    /// <param name="texts">The texts by share number, or null.</param>
    private static void RestoreEntityTexts(JsonArray? entities, JsonObject? texts)
    {
        if (entities is null || texts is null) return;
        foreach (var entity in entities.Select(e => e!.AsObject()))
        {
            var id = entity["ShareId"]?.GetValue<int?>();
            if (id is not null) RestoreTexts(entity, texts[id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)]?.AsObject());
        }
    }
}
