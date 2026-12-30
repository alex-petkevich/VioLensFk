using Violens.ProxyCore.Http;

namespace Violens.ProxyCore.Proxy;

/// <summary>
/// What the Composer sends next when it follows a redirect, the way a
/// browser does: 301, 302, 303, 307 and 308 with a Location header, which
/// may be relative. 303, and 301 or 302 after a POST, become a GET without
/// the body; 307 and 308 send the same method and body again. A redirect
/// to another origin drops the Authorization header.
/// </summary>
public static class ComposerRedirects
{
    /// <summary>How many redirects in a row the Composer follows, as browsers stop at a limit too.</summary>
    public const int MaxRedirects = 10;

    private static readonly string[] BodyHeaders = ["Content-Length", "Content-Type", "Content-Encoding", "Transfer-Encoding"];

    /// <summary>
    /// True when <paramref name="response"/> to <paramref name="request"/>
    /// (sent to <paramref name="url"/>, as returned by
    /// <see cref="ComposerClient.TryResolve"/>) is a redirect to follow, with
    /// the URL and request to send next.
    /// </summary>
    public static bool TryGetNext(
        Uri url, CapturedRequest request, CapturedResponse response, out Uri? nextUrl, out CapturedRequest? nextRequest)
    {
        nextUrl = null;
        nextRequest = null;

        if (response.StatusCode is not (301 or 302 or 303 or 307 or 308) ||
            ContentDecoder.FindHeader(response.Headers, "Location") is not { } location ||
            string.IsNullOrWhiteSpace(location) ||
            !Uri.TryCreate(url, location.Trim(), out var target) ||
            (target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        var method = request.Method;
        var body = request.Body;
        var toGet =
            (response.StatusCode == 303 && !string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase)) ||
            (response.StatusCode is 301 or 302 && string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase));
        if (toGet)
        {
            method = "GET";
            body = [];
        }

        var sameOrigin = Uri.Compare(url, target, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
        var authority = target.IsDefaultPort ? target.Host : $"{target.Host}:{target.Port}";
        var headers = new List<(string Name, string Value)>(request.Headers.Count);
        foreach (var (name, value) in request.Headers)
        {
            if (string.Equals(name, "Host", StringComparison.OrdinalIgnoreCase))
            {
                headers.Add((name, authority));
            }
            else if ((toGet && BodyHeaders.Contains(name, StringComparer.OrdinalIgnoreCase)) ||
                     (!sameOrigin && string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            else
            {
                headers.Add((name, value));
            }
        }

        // HTTP/2 only over TLS, as in TryResolve.
        var version = HttpVersions.IsHttp2(request.HttpVersion) && target.Scheme != Uri.UriSchemeHttps
            ? HttpVersions.Http11
            : request.HttpVersion;

        nextUrl = target;
        nextRequest = request with { Method = method, Target = target.PathAndQuery, HttpVersion = version, Headers = headers, Body = body };
        return true;
    }
}
