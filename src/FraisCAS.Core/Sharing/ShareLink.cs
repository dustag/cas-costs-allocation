using System.Globalization;

namespace FraisCAS.Core.Sharing;

/// <summary>
/// The personal link to a shared course, carried by a QR code: <c>https://&lt;server&gt;/j/&lt;id&gt;#t=&lt;token&gt;&amp;k=&lt;key&gt;[&amp;e=&lt;editor key&gt;]</c>.
/// </summary>
/// <remarks>
/// The token and keys sit in the fragment, which browsers never send to the server. The page of the server forwards
/// them to the app as the query of <c>fraiscas://j/&lt;id&gt;?t=…&amp;k=…</c> when the operating system does not open
/// the https link in the app directly (iOS without Universal Links, Android before the link is verified).
/// </remarks>
/// <param name="ServerId">The server id of the course.</param>
/// <param name="Token">The person's access token.</param>
/// <param name="Key">The key of the private blob.</param>
/// <param name="EditorKey">The key of the editor blob; only in a CdC link.</param>
public sealed record ShareLink(long ServerId, string Token, string Key, string? EditorKey)
{
    /// <summary>The custom scheme of the app, used when the https link cannot open it.</summary>
    public const string AppScheme = "fraiscas";

    /// <summary>Builds the https link of a person.</summary>
    /// <param name="baseUri">The address of the server, ending with a slash.</param>
    /// <returns>The link.</returns>
    public string ToUri(Uri baseUri) =>
        $"{baseUri}j/{ServerId.ToString(CultureInfo.InvariantCulture)}#t={Token}&k={Key}" + (EditorKey is null ? "" : $"&e={EditorKey}");

    /// <summary>Reads a link, in its https or custom-scheme form.</summary>
    /// <param name="text">The link.</param>
    /// <param name="link">The link read, or null.</param>
    /// <returns>true if <paramref name="text"/> is a complete link to a shared course.</returns>
    public static bool TryParse(string? text, out ShareLink? link)
    {
        link = null;
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri)) return false;

        string idText;
        string parameters;
        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            // https://<server>/j/<id>#t=…
            var segments = uri.AbsolutePath.Trim('/').Split('/');
            if (segments is not ["j", var id]) return false;
            idText = id;
            parameters = uri.Fragment.TrimStart('#');
        }
        else if (uri.Scheme == AppScheme)
        {
            // fraiscas://j/<id>?t=… : "j" is the host.
            if (!string.Equals(uri.Host, "j", StringComparison.OrdinalIgnoreCase)) return false;
            idText = uri.AbsolutePath.Trim('/');
            parameters = uri.Query.TrimStart('?');
            // Some browsers keep the fragment form when forwarding: accept it too.
            if (parameters.Length == 0) parameters = uri.Fragment.TrimStart('#');
        }
        else
        {
            return false;
        }

        // 53-bit ids: at most 16 digits, like the server's route.
        if (idText.Length is 0 or > 16 || !long.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var serverId))
            return false;

        var values = parameters.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .Where(p => p.Length == 2 && IsBase64Url(p[1]))
            .GroupBy(p => p[0])
            .ToDictionary(g => g.Key, g => g.First()[1]);
        if (!values.TryGetValue("t", out var token) || !values.TryGetValue("k", out var key)) return false;

        link = new ShareLink(serverId, token, key, values.GetValueOrDefault("e"));
        return true;
    }

    /// <summary>Checks that a value only holds base64url characters, as the tokens and keys do.</summary>
    /// <param name="value">The value.</param>
    /// <returns>true if the value is non-empty base64url text of a sensible length.</returns>
    private static bool IsBase64Url(string value) =>
        value.Length is > 0 and <= 128 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
