using System.Text;
using Violens.ProxyCore.Http;
using Violens.ProxyCore.Proxy;
using Xunit;

namespace Violens.ProxyCore.Tests;

public sealed class ComposerRedirectsTests
{
    private static readonly Uri From = new("https://a.test/form?x=1");

    [Fact]
    public void PostRedirectedWith302BecomesAGetWithoutTheBody()
    {
        var post = Request("POST", ("Host", "a.test"), ("Content-Type", "application/json"), ("Content-Length", "2"), ("Accept", "*/*")) with
        {
            Body = Encoding.UTF8.GetBytes("{}"),
        };

        Assert.True(ComposerRedirects.TryGetNext(From, post, Redirect(302, "/done?ok=1"), out var url, out var next));

        Assert.Equal("https://a.test/done?ok=1", url!.AbsoluteUri);
        Assert.Equal(("GET", "/done?ok=1"), (next!.Method, next.Target));
        Assert.Empty(next.Body);
        Assert.Equal([("Host", "a.test"), ("Accept", "*/*")], next.Headers);
    }

    [Theory]
    [InlineData(307)]
    [InlineData(308)]
    public void TemporaryAndPermanentRedirectsResendTheSameMethodAndBody(int status)
    {
        var put = Request("PUT", ("Host", "a.test"), ("Content-Type", "text/plain")) with { Body = [1, 2, 3] };

        Assert.True(ComposerRedirects.TryGetNext(From, put, Redirect(status, "https://a.test/other"), out _, out var next));

        Assert.Equal("PUT", next!.Method);
        Assert.Equal(new byte[] { 1, 2, 3 }, next.Body);
        Assert.Contains(("Content-Type", "text/plain"), next.Headers);
    }

    [Fact]
    public void AnotherOriginGetsItsOwnHostAndNoAuthorization()
    {
        var get = Request("GET", ("Host", "a.test"), ("Authorization", "Bearer secret"), ("Cookie", "c=1"));

        Assert.True(ComposerRedirects.TryGetNext(From, get, Redirect(301, "http://b.test:8080/p"), out var url, out var next));

        Assert.Equal("http://b.test:8080/p", url!.AbsoluteUri);
        Assert.Equal([("Host", "b.test:8080"), ("Cookie", "c=1")], next!.Headers);
    }

    [Fact]
    public void TheSameOriginKeepsAuthorization()
    {
        var get = Request("GET", ("Host", "a.test"), ("Authorization", "Bearer secret"));

        Assert.True(ComposerRedirects.TryGetNext(From, get, Redirect(302, "other"), out var url, out var next));

        Assert.Equal("https://a.test/other", url!.AbsoluteUri);
        Assert.Contains(("Authorization", "Bearer secret"), next!.Headers);
    }

    [Theory]
    [InlineData(200, "/elsewhere")]
    [InlineData(304, "/elsewhere")]
    [InlineData(302, null)]
    [InlineData(302, "ftp://a.test/file")]
    public void OnlyARedirectWithAnHttpLocationIsFollowed(int status, string? location)
    {
        var response = location is null
            ? new CapturedResponse("HTTP/1.1", status, "Found", [], [])
            : Redirect(status, location);

        Assert.False(ComposerRedirects.TryGetNext(From, Request("GET", ("Host", "a.test")), response, out _, out _));
    }

    private static CapturedRequest Request(string method, params (string, string)[] headers) =>
        new(method, "/form?x=1", "HTTP/1.1", headers, []);

    private static CapturedResponse Redirect(int status, string location) =>
        new("HTTP/1.1", status, "Redirect", [("Location", location)], []);
}
