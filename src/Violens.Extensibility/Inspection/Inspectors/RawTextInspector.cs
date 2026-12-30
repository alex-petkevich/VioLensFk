using System.Text;
using Violens.ProxyCore.Http;

namespace Violens.Extensibility.Inspection.Inspectors;

/// <summary>
/// Fiddler Classic's Raw view: the start line and headers, a blank line,
/// then the body as text, decompressed and decoded with its charset by
/// <see cref="ContentDecoder"/>. No pretty-printing.
/// </summary>
public sealed class RawTextInspector : IInspector
{
    public string Id => "violens.raw";

    public string DisplayName => "Raw";

    public int SortOrder => 10;

    public bool CanInspect(InspectorContext context) => true;

    public InspectorContent Inspect(InspectorContext context)
    {
        var head = BuildHead(context);

        if (context.Body.Length == 0)
        {
            return new TextContent(head);
        }

        if (!ContentDecoder.TryDecode(context.Body, context.FindHeader("Content-Encoding"), out var decoded, out var error))
        {
            return new TextContent(head + $"[{error}]");
        }

        return new TextContent(head + ContentDecoder.DecodeText(decoded, context.FindHeader("Content-Type")));
    }

    /// <summary>The start line and headers, ending in the blank line; empty for a response that hasn't arrived.</summary>
    private static string BuildHead(InspectorContext context)
    {
        string startLine;
        if (context.Side == InspectorSide.Request)
        {
            var request = context.Session.Request;
            startLine = $"{request.Method} {request.Target} {request.HttpVersion}";
        }
        else
        {
            var response = context.Session.Response;
            if (response.StatusCode == 0 && response.Headers.Count == 0)
            {
                return string.Empty;
            }

            startLine = $"{response.HttpVersion} {response.StatusCode} {response.ReasonPhrase}".TrimEnd();
        }

        var head = new StringBuilder(startLine).Append("\r\n");
        foreach (var (name, value) in context.Headers)
        {
            head.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        return head.Append("\r\n").ToString();
    }
}
