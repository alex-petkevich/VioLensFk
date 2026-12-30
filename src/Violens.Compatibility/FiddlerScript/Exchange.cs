using Violens.ProxyCore.Http;
using Violens.ProxyCore.Scripting;

namespace Violens.Compatibility.FiddlerScript;

/// <summary>
/// The session object FiddlerScript handlers receive. Named <c>Exchange</c>,
/// as in Clearinet's samples, but its members keep Fiddler Classic's exact
/// names and casing (<c>hostname</c>, <c>responseCode</c>), since Jint
/// resolves script property names against them and existing
/// <c>CustomRules.js</c> files use them. Wraps editable copies of the
/// request and response; <see cref="ToRequest"/> and <see cref="ToResponse"/>
/// return the results.
/// </summary>
public sealed class Exchange
{
    private readonly Dictionary<string, string> _flags;

    public Exchange(int id, string hostname, ExchangeRequest request, ExchangeResponse response, IReadOnlyDictionary<string, string>? flags = null)
        : this(id, new ScriptTarget("https", hostname, 443), request, response, flags)
    {
        // Without a known destination, the port comes from the Host header.
        var hostHeader = request.headers["Host"];
        if (hostHeader is not null && TrySplitHostPort(hostHeader, out _, out var headerPort) && headerPort is { } explicitPort)
        {
            _port = explicitPort;
        }
    }

    /// <summary>For a request headed to <paramref name="target"/>; <see cref="host"/>, <see cref="fullUrl"/> and the like can send it elsewhere (<see cref="RoutingTarget"/>).</summary>
    public Exchange(int id, ScriptTarget target, ExchangeRequest request, ExchangeResponse response, IReadOnlyDictionary<string, string>? flags = null)
    {
        id_ = id;
        _scheme = target.Scheme.ToLowerInvariant();
        _hostname = target.Host;
        _port = target.Port;
        oRequest = request;
        oResponse = response;
        _flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (flags is not null)
        {
            foreach (var (name, value) in flags)
            {
                _flags[name] = value;
            }
        }

        oFlags = new ExchangeFlags(_flags);
    }

    /// <summary>
    /// For <c>OnBeforeRequest</c>: there's no response yet, so
    /// <see cref="oResponse"/> is empty.
    /// </summary>
    public static Exchange ForRequest(int id, string hostname, CapturedRequest request) =>
        new(id, hostname, ExchangeRequest.From(request), ExchangeResponse.Empty);

    /// <summary>Same as the hostname overload, with the request's full destination.</summary>
    public static Exchange ForRequest(int id, ScriptTarget target, CapturedRequest request) =>
        new(id, target, ExchangeRequest.From(request), ExchangeResponse.Empty);

    /// <summary>For <c>OnBeforeResponse</c> and <c>OnPeekAtResponseHeaders</c>.</summary>
    public static Exchange ForResponse(int id, string hostname, CapturedRequest request, CapturedResponse response) =>
        new(id, hostname, ExchangeRequest.From(request), ExchangeResponse.From(response));

    // C# won't let a property and its field differ only by case, hence the
    // underscore.
    private readonly int id_;
    private string _scheme;
    private string _hostname;
    private int _port;

    /// <summary>Fiddler's <c>oSession.id</c> -- the session's ordinal, matching <see cref="Violens.ProxyCore.Sessions.Session.Id"/>.</summary>
    public int id => id_;

    /// <summary>
    /// Fiddler's <c>oSession.hostname</c>: the server's name, without the
    /// port. Setting it sends the request there (same port) and updates the
    /// Host header.
    /// </summary>
    public string hostname
    {
        get => _hostname;
        set
        {
            _hostname = value;
            SyncHostHeader();
        }
    }

    /// <summary>Fiddler's <c>oSession.port</c>. Setting it sends the request to that port.</summary>
    public int port
    {
        get => _port;
        set
        {
            _port = value;
            SyncHostHeader();
        }
    }

    /// <summary>
    /// Fiddler's <c>oSession.host</c>: <see cref="hostname"/>, plus
    /// <c>:port</c> when it isn't the scheme's default. Setting it
    /// (<c>"localhost:8080"</c>) sends the request there; with no port, the
    /// scheme's default.
    /// </summary>
    public string host
    {
        get => IsDefaultPort(_scheme, _port) ? _hostname : $"{_hostname}:{_port}";
        set
        {
            TrySplitHostPort(value, out var newHost, out var newPort);
            _hostname = newHost;
            _port = newPort ?? DefaultPort(_scheme);
            SyncHostHeader();
        }
    }

    /// <summary>Fiddler's <c>oSession.isHTTPS</c>.</summary>
    public bool isHTTPS => _scheme == "https";

    /// <summary>
    /// Fiddler's <c>oSession.url</c>: <see cref="host"/> plus the path and
    /// query, without the scheme. Setting it changes the server and path;
    /// a leading <c>http://</c> or <c>https://</c> changes the scheme too.
    /// </summary>
    public string url
    {
        get => $"{host}{oRequest.PathAndQuery}";
        set => SetUrl(value, requireScheme: false);
    }

    /// <summary>Fiddler's <c>oSession.fullUrl</c>: <c>scheme://host/path?query</c>. Setting it sends the request to that URL.</summary>
    public string fullUrl
    {
        get => $"{_scheme}://{url}";
        set => SetUrl(value, requireScheme: true);
    }

    /// <summary>
    /// Where the request goes after the script: <see cref="fullUrl"/>'s
    /// server, or the <c>x-overridehost</c> flag's <c>host[:port]</c>
    /// (which, as in Fiddler, connects elsewhere but leaves the Host header
    /// alone).
    /// </summary>
    public ScriptTarget RoutingTarget
    {
        get
        {
            var overrideHost = this["x-overridehost"];
            if (!string.IsNullOrWhiteSpace(overrideHost))
            {
                TrySplitHostPort(overrideHost.Trim(), out var overrideName, out var overridePort);
                return new ScriptTarget(_scheme, overrideName, overridePort ?? DefaultPort(_scheme));
            }

            return new ScriptTarget(_scheme, _hostname, _port);
        }
    }

    /// <summary>Fiddler's <c>oSession.PathAndQuery</c> -- get/set passthrough to <see cref="ExchangeRequest.PathAndQuery"/>.</summary>
    public string PathAndQuery
    {
        get => oRequest.PathAndQuery;
        set => oRequest.PathAndQuery = value;
    }

    /// <summary>Fiddler's <c>oSession.bypassGateway</c>. Recorded, but doesn't affect routing yet.</summary>
    public bool bypassGateway { get; set; }

    /// <summary>Fiddler's <c>oSession.responseCode</c> -- read-only passthrough, 0 before a response exists (see <see cref="ForRequest"/>).</summary>
    public int responseCode => oResponse.StatusCode;

    /// <summary>Fiddler's <c>oSession.requestBodyBytes</c> -- get/set passthrough.</summary>
    public byte[] requestBodyBytes
    {
        get => oRequest.Body;
        set => oRequest.Body = value;
    }

    /// <summary>Fiddler's <c>oSession.responseBodyBytes</c> -- get/set passthrough.</summary>
    public byte[] responseBodyBytes
    {
        get => oResponse.Body;
        set => oResponse.Body = value;
    }

    public ExchangeRequest oRequest { get; }

    public ExchangeResponse oResponse { get; }

    /// <summary>
    /// Fiddler's <c>oSession.oFlags</c>, for scripts that call
    /// <c>oFlags.Remove(...)</c>. Shares its flags with the indexer.
    /// </summary>
    public ExchangeFlags oFlags { get; }

    /// <summary>
    /// Fiddler's <c>oSession["flag-name"]</c>: UI hints (<c>ui-color</c>,
    /// <c>ui-hide</c>), debug flags (<c>x-breakrequest</c>) and the like, which
    /// most scripts rely on. Case-insensitive, as in Fiddler.
    /// </summary>
    public string? this[string flagName]
    {
        get => _flags.GetValueOrDefault(flagName);
        set
        {
            if (value is null)
            {
                _flags.Remove(flagName);
            }
            else
            {
                _flags[flagName] = value;
            }
        }
    }

    /// <summary>Fiddler's <c>oSession.HostnameIs(sHostname)</c> -- ordinal, case-insensitive, matching real DNS hostname comparison semantics.</summary>
    public bool HostnameIs(string candidateHostname) =>
        string.Equals(hostname, candidateHostname, StringComparison.OrdinalIgnoreCase);

    /// <summary>Fiddler's <c>oSession.HTTPMethodIs(sMethod)</c>.</summary>
    public bool HTTPMethodIs(string method) =>
        string.Equals(oRequest.Method, method, StringComparison.OrdinalIgnoreCase);

    /// <summary>Fiddler's <c>oSession.uriContains(sText)</c> -- checked against <see cref="url"/>, matching real Fiddler's own "the whole URL, not just the path" behavior.</summary>
    public bool uriContains(string text) =>
        url.Contains(text, StringComparison.OrdinalIgnoreCase);

    /// <summary>Fiddler's <c>oSession.utilDecodeResponse()</c>: undoes Content-Encoding in place.</summary>
    public void utilDecodeResponse() => ExchangeCodec.DecodeInPlace(oResponse);

    /// <summary>Fiddler's <c>oSession.utilFindInResponse(sText, bCaseSensitive)</c> -- returns the character index, or -1, matching Fiddler's own contract (not a bool).</summary>
    public int utilFindInResponse(string text, bool caseSensitive = false) =>
        IndexOfInBody(oResponse.Body, text, caseSensitive);

    /// <summary>Fiddler's <c>oSession.utilFindInRequest(sText, bCaseSensitive)</c>.</summary>
    public int utilFindInRequest(string text, bool caseSensitive = false) =>
        IndexOfInBody(oRequest.Body, text, caseSensitive);

    /// <summary>Fiddler's <c>oSession.utilReplaceInResponse(sSearch, sReplace)</c> -- returns the number of replacements made, matching Fiddler's own contract.</summary>
    public int utilReplaceInResponse(string search, string replace)
    {
        var text = System.Text.Encoding.UTF8.GetString(oResponse.Body);
        // Counted against the ORIGINAL text before replacing, not inferred
        // from a before/after length difference -- a same-length
        // replacement (as short a case as "foo" -> "qux") would otherwise
        // make every occurrence look like zero replacements happened.
        var count = CountOccurrences(text, search);
        oResponse.Body = System.Text.Encoding.UTF8.GetBytes(text.Replace(search, replace, StringComparison.OrdinalIgnoreCase));
        return count;
    }

    /// <summary>Fiddler's <c>oSession.utilSetResponseBody(sBody)</c> -- replaces the whole body with a plain UTF-8 string, same as real Fiddler's own convenience helper.</summary>
    public void utilSetResponseBody(string body) => oResponse.Body = System.Text.Encoding.UTF8.GetBytes(body);

    /// <summary>Fiddler's <c>oSession.SaveResponseBody(sFilename)</c> -- writes the raw response bytes as-is (not decoded), matching real Fiddler's own behavior.</summary>
    public void SaveResponseBody(string filename) => File.WriteAllBytes(filename, oResponse.Body);

    private static int IndexOfInBody(byte[] body, string text, bool caseSensitive)
    {
        var haystack = System.Text.Encoding.UTF8.GetString(body);
        return haystack.IndexOf(text, caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        if (needle.Length == 0)
        {
            return 0;
        }

        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }

    /// <summary>The request as the script left it.</summary>
    public CapturedRequest ToRequest() => oRequest.ToCapturedRequest();

    private void SyncHostHeader() => oRequest.headers["Host"] = host;

    private void SetUrl(string value, bool requireScheme)
    {
        var rest = value.Trim();
        var scheme = _scheme;
        var separator = rest.IndexOf("://", StringComparison.Ordinal);
        if (separator >= 0)
        {
            scheme = rest[..separator].ToLowerInvariant();
            if (scheme is not ("http" or "https"))
            {
                throw new ArgumentException($"Unsupported URL scheme '{scheme}' in '{value}'.", nameof(value));
            }

            rest = rest[(separator + 3)..];
        }
        else if (requireScheme)
        {
            throw new ArgumentException($"fullUrl needs a scheme (http:// or https://): '{value}'.", nameof(value));
        }

        var pathStart = rest.IndexOfAny(['/', '?']);
        var authority = pathStart < 0 ? rest : rest[..pathStart];
        var pathAndQuery = pathStart < 0 ? "/" : rest[pathStart..];
        if (pathAndQuery.StartsWith('?'))
        {
            pathAndQuery = "/" + pathAndQuery;
        }

        if (authority.Length == 0)
        {
            throw new ArgumentException($"No host in URL '{value}'.", nameof(value));
        }

        TrySplitHostPort(authority, out var newHost, out var newPort);
        _scheme = scheme;
        _hostname = newHost;
        _port = newPort ?? DefaultPort(scheme);
        oRequest.PathAndQuery = pathAndQuery;
        SyncHostHeader();
    }

    private static int DefaultPort(string scheme) => scheme == "http" ? 80 : 443;

    private static bool IsDefaultPort(string scheme, int port) => port == DefaultPort(scheme);

    /// <summary>Splits <c>host[:port]</c>; IPv6 literals keep their brackets. Always returns true; <paramref name="port"/> is null when there's none.</summary>
    private static bool TrySplitHostPort(string value, out string hostName, out int? port)
    {
        port = null;
        hostName = value;
        var colon = value.LastIndexOf(':');
        if (colon > 0 && !value.EndsWith(']') && (value.StartsWith('[') || value.IndexOf(':') == colon)
            && int.TryParse(value[(colon + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            hostName = value[..colon];
            port = parsed;
        }

        return true;
    }

    /// <summary>The response as the script left it.</summary>
    public CapturedResponse ToResponse() => oResponse.ToCapturedResponse();
}
