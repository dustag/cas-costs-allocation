using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FraisCAS.Core.Models;
using FraisCAS.Core.Sharing;

namespace FraisCAS.Services;

/// <summary>A course as returned by the server.</summary>
/// <param name="Revision">The server revision.</param>
/// <param name="Document">The shared document (numbers and ids).</param>
/// <param name="PrivateBlob">The encrypted texts.</param>
/// <param name="EditorBlob">The encrypted people's tokens; null for a reader.</param>
/// <param name="Role">What the token used allows.</param>
/// <param name="PersonId">The share number of the token's person; null for the owner.</param>
/// <param name="SharedRevision">The revision of the shared expenses.</param>
/// <param name="Shared">The shared expenses, one row each.</param>
public sealed record RemoteCourse(long Revision, JsonObject Document, string PrivateBlob, string? EditorBlob, ShareRole Role, int? PersonId,
    long SharedRevision, IReadOnlyList<SharedExpensePayload> Shared);

/// <summary>What the server did with a change of a shared expense.</summary>
public enum SharedWriteResult
{
    /// <summary>The server stored the change.</summary>
    Done,

    /// <summary>The shared expense no longer exists on the server (a CdC deleted it).</summary>
    Gone,

    /// <summary>This phone may not change it (only its author or a CdC may), e.g. after losing the CdC role.</summary>
    Refused,
}

/// <summary>Why a call to the server failed.</summary>
public enum OnlineFailure
{
    /// <summary>No network, server unreachable or timeout: try again later.</summary>
    Offline,

    /// <summary>The token is no longer valid: the person was removed, the link was renewed or the course deleted.</summary>
    Revoked,

    /// <summary>Any other refusal or server error.</summary>
    Error,
}

/// <summary>A failed call to the online-mode server.</summary>
/// <param name="failure">The kind of failure.</param>
/// <param name="message">A technical message, for the logs.</param>
/// <param name="inner">The underlying exception, if any.</param>
public sealed class OnlineException(OnlineFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>Gets the kind of failure.</summary>
    public OnlineFailure Failure { get; } = failure;
}

/// <summary>HTTP client of the online-mode server (see server/src/index.ts).</summary>
public sealed class OnlineApi
{
    /// <summary>
    /// Host name of the server: the free workers.dev address of the "cas-costs-allocation" Worker. The links shared
    /// by QR code point to it too, and the Android App Links filter of <c>MainActivity</c> matches it (hence a
    /// constant).
    /// </summary>
    public const string Host = "cas-costs-allocation.dustag.workers.dev";

    /// <summary>Address of the server.</summary>
    public static readonly Uri BaseUri = DebugServer() ?? new($"https://{Host}/");

    /// <summary>
    /// Debug builds only: the address of a local server (<c>wrangler dev</c>) from the "debugServer" preference, e.g.
    /// "http://10.0.2.2:8787/" from the Android emulator.
    /// </summary>
    /// <returns>The address, or null to use the real server.</returns>
    private static Uri? DebugServer()
    {
#if DEBUG
        return Uri.TryCreate(Preferences.Default.Get("debugServer", ""), UriKind.Absolute, out var uri) ? uri : null;
#else
        return null;
#endif
    }

    /// <summary>The HTTP client, with a short timeout: a phone in the mountains should fail fast and retry later.</summary>
    private readonly HttpClient _http = new() { BaseAddress = BaseUri, Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>JSON options of the API: camelCase envelope, the shared document kept as is.</summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>Puts a course online.</summary>
    /// <param name="payload">The shared form of the course.</param>
    /// <param name="ownerToken">The owner token of this phone.</param>
    /// <param name="personTokens">The token of each person, by share number.</param>
    /// <returns>The server id of the course and its first revision.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the course.</exception>
    public async Task<(long Id, long Revision)> CreateAsync(SharedPayload payload, string ownerToken, IReadOnlyDictionary<int, string> personTokens)
    {
        var body = new
        {
            document = payload.Document,
            privateBlob = payload.PrivateBlob,
            editorBlob = payload.EditorBlob,
            ownerTokenHash = CourseCrypto.HashToken(ownerToken),
            tokens = TokenHashes(personTokens),
        };
        using var response = await SendAsync(HttpMethod.Post, "courses", null, body);
        var created = await ReadAsync<CreatedResponse>(response);
        return (created.Id, created.Revision);
    }

    /// <summary>Gets a course.</summary>
    /// <param name="id">The server id.</param>
    /// <param name="token">The access token.</param>
    /// <param name="knownRevision">The revision already on this phone, or null to always get the course.</param>
    /// <param name="knownSharedRevision">The revision of the shared expenses already on this phone.</param>
    /// <returns>The course, or null when the server copy is still at the known revisions.</returns>
    /// <exception cref="OnlineException">The server could not be reached, or the token is no longer valid.</exception>
    public async Task<RemoteCourse?> GetAsync(long id, string token, long? knownRevision, long knownSharedRevision = 0)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"courses/{id}");
        Authorize(request, token);
        if (knownRevision is { } rev)
            request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{rev}.{knownSharedRevision}\""));
        using var response = await SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotModified) return null;
        return ToRemote(await ReadAsync<CourseResponse>(response));
    }

    /// <summary>Replaces a course on the server (CdC only).</summary>
    /// <param name="id">The server id.</param>
    /// <param name="token">The access token.</param>
    /// <param name="baseRevision">The revision the change is based on.</param>
    /// <param name="payload">The shared form of the changed course.</param>
    /// <returns>The new revision, or the current server course when another CdC changed it in the meantime.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the change.</exception>
    public async Task<(long? Revision, RemoteCourse? Conflict)> PutAsync(long id, string token, long baseRevision, SharedPayload payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"courses/{id}")
        {
            Content = JsonContent.Create(new { document = payload.Document, privateBlob = payload.PrivateBlob, editorBlob = payload.EditorBlob }, options: Options),
        };
        Authorize(request, token);
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{baseRevision}\""));
        using var response = await SendAsync(request, HttpStatusCode.Conflict);
        if (response.StatusCode == HttpStatusCode.Conflict) return (null, ToRemote(await ReadAsync<CourseResponse>(response)));
        return ((await ReadAsync<RevisionResponse>(response)).Revision, null);
    }

    /// <summary>Adds or replaces people's tokens (CdC only); a new token revokes the previous one of the same person.</summary>
    /// <param name="id">The server id.</param>
    /// <param name="token">The access token.</param>
    /// <param name="personTokens">The new token of each person, by share number.</param>
    /// <returns>A task that completes when the server stored the tokens.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the tokens.</exception>
    public async Task PutTokensAsync(long id, string token, IReadOnlyDictionary<int, string> personTokens)
    {
        using var response = await SendAsync(HttpMethod.Put, $"courses/{id}/tokens", token, new { tokens = TokenHashes(personTokens) });
    }

    /// <summary>Adds a shared expense (any member); sending the same expense again returns the number it already has.</summary>
    /// <param name="id">The server id of the course.</param>
    /// <param name="token">The access token.</param>
    /// <param name="document">The shared form of the expense, without label.</param>
    /// <param name="blob">The encrypted label.</param>
    /// <returns>The number the server gave the expense.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the expense.</exception>
    public async Task<int> AddSharedAsync(long id, string token, JsonObject document, string blob)
    {
        using var response = await SendAsync(HttpMethod.Post, $"courses/{id}/shared", token, new { document, blob });
        return (await ReadAsync<SharedAddedResponse>(response)).Id;
    }

    /// <summary>Replaces a shared expense (its author or a CdC).</summary>
    /// <param name="id">The server id of the course.</param>
    /// <param name="token">The access token.</param>
    /// <param name="number">The number of the shared expense.</param>
    /// <param name="document">The shared form of the expense, without label.</param>
    /// <param name="blob">The encrypted label.</param>
    /// <returns>Whether the server stored it, no longer has it, or refused it.</returns>
    /// <exception cref="OnlineException">The server could not be reached, or the token is no longer valid.</exception>
    public async Task<SharedWriteResult> PutSharedAsync(long id, string token, int number, JsonObject document, string blob)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"courses/{id}/shared/{number}")
        {
            Content = JsonContent.Create(new { document, blob }, options: Options),
        };
        Authorize(request, token);
        return await SendSharedAsync(request);
    }

    /// <summary>Deletes a shared expense (its author or a CdC).</summary>
    /// <param name="id">The server id of the course.</param>
    /// <param name="token">The access token.</param>
    /// <param name="number">The number of the shared expense.</param>
    /// <returns>Whether the server deleted it, no longer had it, or refused it.</returns>
    /// <exception cref="OnlineException">The server could not be reached, or the token is no longer valid.</exception>
    public async Task<SharedWriteResult> DeleteSharedAsync(long id, string token, int number)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"courses/{id}/shared/{number}");
        Authorize(request, token);
        return await SendSharedAsync(request);
    }

    /// <summary>Sends the change of a shared expense, where 404 and 403 are answers rather than failures.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// A 403 here means "not your expense"; a revoked link is answered 401 or 403 on the next fetch too, which then
    /// ends the sharing as usual.
    /// </remarks>
    /// <exception cref="OnlineException">The server could not be reached, or the token is no longer valid.</exception>
    private async Task<SharedWriteResult> SendSharedAsync(HttpRequestMessage request)
    {
        using var response = await SendAsync(request, HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        return response.StatusCode switch
        {
            HttpStatusCode.NotFound => SharedWriteResult.Gone,
            HttpStatusCode.Forbidden => SharedWriteResult.Refused,
            _ => SharedWriteResult.Done,
        };
    }

    /// <summary>Deletes a course from the server (owner only).</summary>
    /// <param name="id">The server id.</param>
    /// <param name="token">The owner token.</param>
    /// <returns>A task that completes when the course is deleted.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the deletion.</exception>
    public async Task DeleteAsync(long id, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"courses/{id}");
        Authorize(request, token);
        using var response = await SendAsync(request);
    }

    /// <summary>Converts the token table into the list of hashes the server stores.</summary>
    /// <param name="personTokens">The token of each person, by share number.</param>
    /// <returns>The person numbers and token hashes.</returns>
    private static object[] TokenHashes(IReadOnlyDictionary<int, string> personTokens) =>
        personTokens.Select(t => (object)new { personId = t.Key, tokenHash = CourseCrypto.HashToken(t.Value) }).ToArray();

    /// <summary>Adds the bearer token to a request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="token">The token.</param>
    private static void Authorize(HttpRequestMessage request, string token) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

    /// <summary>Sends a JSON request.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path, relative to <see cref="BaseUri"/>.</param>
    /// <param name="token">The access token, or null.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <returns>The successful response.</returns>
    /// <exception cref="OnlineException">The request failed.</exception>
    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, object body)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body, options: Options) };
        if (token is not null) Authorize(request, token);
        return SendAsync(request);
    }

    /// <summary>Sends a request and turns failures into <see cref="OnlineException"/>.</summary>
    /// <param name="request">The request.</param>
    /// <param name="accepted">Error statuses to return instead of throwing (e.g. 409 on a change).</param>
    /// <returns>The response: successful, 304, or an accepted status.</returns>
    /// <exception cref="OnlineException">No network, timeout, revoked token, or any other error status.</exception>
    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, params HttpStatusCode[] accepted)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new OnlineException(OnlineFailure.Offline, $"{request.Method} {request.RequestUri}: {ex.Message}", ex);
        }
        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotModified || accepted.Contains(response.StatusCode))
            return response;

        var status = response.StatusCode;
        var detail = await response.Content.ReadAsStringAsync();
        response.Dispose();
        var failure = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? OnlineFailure.Revoked
            // Cloudflare answers 5xx when the Worker is briefly unavailable: worth retrying like an outage.
            : (int)status >= 500 ? OnlineFailure.Offline
            : OnlineFailure.Error;
        throw new OnlineException(failure, $"{request.Method} {request.RequestUri}: {(int)status} {detail}");
    }

    /// <summary>Reads a JSON response body.</summary>
    /// <typeparam name="T">The body type.</typeparam>
    /// <param name="response">The response.</param>
    /// <returns>The body.</returns>
    /// <exception cref="OnlineException">The body is not the expected JSON.</exception>
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Options) ?? throw new JsonException("Empty body.");
        }
        catch (JsonException ex)
        {
            throw new OnlineException(OnlineFailure.Error, "Unexpected response from the server.", ex);
        }
    }

    /// <summary>Converts a course response.</summary>
    /// <param name="r">The response body.</param>
    /// <returns>The course.</returns>
    /// <remarks>
    /// The document is parsed again from its raw text: read through the case-insensitive web options, a polymorphic
    /// expense (discriminator "kind" next to the property "Kind") would look like a duplicate key.
    /// </remarks>
    /// <exception cref="OnlineException">The document is not a JSON object.</exception>
    private static RemoteCourse ToRemote(CourseResponse r)
    {
        var document = r.Document.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(r.Document.GetRawText())!.AsObject()
            : throw new OnlineException(OnlineFailure.Error, "The shared document is not an object.");
        var shared = (r.Shared ?? [])
            .Where(x => x.Document.ValueKind == JsonValueKind.Object)
            .Select(x => new SharedExpensePayload(x.Id, x.Author, JsonNode.Parse(x.Document.GetRawText())!.AsObject(), x.Blob))
            .ToList();
        return new(r.Revision, document, r.PrivateBlob, r.EditorBlob,
            r.Role switch { "owner" => ShareRole.Owner, "editor" => ShareRole.Editor, _ => ShareRole.Reader }, r.PersonId,
            r.SharedRevision, shared);
    }

    /// <summary>Body of POST /courses.</summary>
    /// <param name="Id">The server id.</param>
    /// <param name="Revision">The first revision.</param>
    private sealed record CreatedResponse(long Id, long Revision);

    /// <summary>Body of a successful PUT /courses/:id.</summary>
    /// <param name="Revision">The new revision.</param>
    private sealed record RevisionResponse(long Revision);

    /// <summary>Body of GET /courses/:id and of a 409.</summary>
    /// <param name="Revision">The revision.</param>
    /// <param name="Document">The shared document.</param>
    /// <param name="PrivateBlob">The encrypted texts.</param>
    /// <param name="EditorBlob">The encrypted tokens, or null.</param>
    /// <param name="Role">"owner", "editor" or "reader".</param>
    /// <param name="PersonId">The caller's share number, or null.</param>
    /// <param name="SharedRevision">The revision of the shared expenses (0 from a server that has none).</param>
    /// <param name="Shared">The shared expenses, or null from a server that has none.</param>
    private sealed record CourseResponse(long Revision, JsonElement Document, string PrivateBlob, string? EditorBlob, string Role, int? PersonId,
        long SharedRevision = 0, List<SharedRow>? Shared = null);

    /// <summary>One shared expense in the body of GET /courses/:id.</summary>
    /// <param name="Id">The number of the expense.</param>
    /// <param name="Author">The share number of its author, or null for the owner.</param>
    /// <param name="Document">The shared form of the expense.</param>
    /// <param name="Blob">The encrypted label.</param>
    private sealed record SharedRow(int Id, int? Author, JsonElement Document, string Blob);

    /// <summary>Body of POST /courses/:id/shared.</summary>
    /// <param name="Id">The number of the expense.</param>
    /// <param name="SharedRevision">The new revision of the shared expenses.</param>
    private sealed record SharedAddedResponse(int Id, long SharedRevision);
}
