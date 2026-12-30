using System.Text.Json;
using System.Text.Json.Serialization;
using Violens.ProxyCore;

namespace Violens.AppCore.Composer;

/// <summary>
/// One request sent from the Composer, as it was in the editor: the request
/// text as typed, and where its body came from (the text, hex, or a file,
/// whose path is kept rather than its bytes).
/// </summary>
public sealed record ComposerHistoryEntry(
    DateTimeOffset SentAt,
    string RequestText,
    int BodySource,
    string HexBody,
    string BodyFile)
{
    /// <summary>The method, from the request line.</summary>
    [JsonIgnore]
    public string Method => StartLineParts().Method;

    /// <summary>The URL as typed, from the request line.</summary>
    [JsonIgnore]
    public string Url => StartLineParts().Url;

    /// <summary>Whether this is the same request as <paramref name="other"/>, whenever each was sent.</summary>
    public bool IsSameRequest(ComposerHistoryEntry other) =>
        RequestText == other.RequestText && BodySource == other.BodySource &&
        HexBody == other.HexBody && BodyFile == other.BodyFile;

    private (string Method, string Url) StartLineParts()
    {
        var end = RequestText.IndexOfAny(['\r', '\n']);
        var parts = (end < 0 ? RequestText : RequestText[..end]).Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => (string.Empty, string.Empty),
            1 => (parts[0], string.Empty),
            _ => (parts[0], parts[1]),
        };
    }
}

/// <summary>
/// The Composer's history, like Fiddler Classic's: the requests sent from
/// the Composer, newest first, saved in <c>composer-history.json</c> so they
/// outlast a restart. Sending one again moves it to the top rather than
/// adding a copy. Not thread-safe.
/// </summary>
public sealed class ComposerHistory
{
    public const string FileName = "composer-history.json";

    /// <summary>How many are kept; the oldest go first.</summary>
    public const int MaxEntries = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _filePath;
    private readonly List<ComposerHistoryEntry> _entries;

    /// <param name="filePath">For tests; defaults to <c>composer-history.json</c> in the app's data folder.</param>
    public ComposerHistory(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(ProxyEngine.Identity.ResolveDataFolder(), FileName);
        _entries = Load();
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<ComposerHistoryEntry> Entries => _entries;

    /// <summary>Puts the request at the top and saves. Returns why saving failed, or null.</summary>
    public string? Add(ComposerHistoryEntry entry)
    {
        _entries.RemoveAll(existing => existing.IsSameRequest(entry));
        _entries.Insert(0, entry);
        if (_entries.Count > MaxEntries)
        {
            _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
        }

        return Save();
    }

    /// <summary>Forgets every request and saves. Returns why saving failed, or null.</summary>
    public string? Clear()
    {
        _entries.Clear();
        return Save();
    }

    private List<ComposerHistoryEntry> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return [];
            }

            var loaded = JsonSerializer.Deserialize<List<ComposerHistoryEntry>>(File.ReadAllText(_filePath), JsonOptions) ?? [];
            return loaded
                .Where(entry => entry is { RequestText: not null, HexBody: not null, BodyFile: not null })
                .Take(MaxEntries)
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Only a convenience: an unreadable file means starting afresh.
            return [];
        }
    }

    private string? Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_filePath))!);
            var temporary = _filePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_entries, JsonOptions));
            File.Move(temporary, _filePath, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return $"Couldn't save the Composer history: {ex.Message}";
        }
    }
}
