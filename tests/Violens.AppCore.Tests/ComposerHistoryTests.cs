using Violens.AppCore.Composer;
using Xunit;

namespace Violens.AppCore.Tests;

public sealed class ComposerHistoryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "violens-composer-history-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, ComposerHistory.FileName);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void NewestComesFirstAndSurvivesARestart()
    {
        var history = new ComposerHistory(FilePath);
        history.Add(Entry("GET https://a.test/ HTTP/1.1\r\n\r\n"));
        history.Add(Entry("POST https://b.test/x HTTP/1.1\r\n\r\nbody", bodySource: 1, hex: "01 02", file: "c:\\f.bin"));

        var reloaded = new ComposerHistory(FilePath).Entries;

        Assert.Equal(["https://b.test/x", "https://a.test/"], reloaded.Select(e => e.Url));
        Assert.Equal("POST", reloaded[0].Method);
        Assert.Equal((1, "01 02", "c:\\f.bin"), (reloaded[0].BodySource, reloaded[0].HexBody, reloaded[0].BodyFile));
    }

    [Fact]
    public void SendingTheSameRequestAgainMovesItToTheTop()
    {
        var history = new ComposerHistory(FilePath);
        history.Add(Entry("GET https://a.test/ HTTP/1.1\r\n\r\n"));
        history.Add(Entry("GET https://b.test/ HTTP/1.1\r\n\r\n"));
        history.Add(Entry("GET https://a.test/ HTTP/1.1\r\n\r\n"));

        Assert.Equal(["https://a.test/", "https://b.test/"], history.Entries.Select(e => e.Url));
    }

    [Fact]
    public void KeepsOnlyTheNewest()
    {
        var history = new ComposerHistory(FilePath);
        for (var i = 0; i <= ComposerHistory.MaxEntries; i++)
        {
            history.Add(Entry($"GET https://a.test/{i} HTTP/1.1\r\n\r\n"));
        }

        Assert.Equal(ComposerHistory.MaxEntries, history.Entries.Count);
        Assert.Equal($"https://a.test/{ComposerHistory.MaxEntries}", history.Entries[0].Url);
        Assert.DoesNotContain(history.Entries, e => e.Url == "https://a.test/0");
    }

    [Fact]
    public void ClearForgetsEverythingOnDiskToo()
    {
        var history = new ComposerHistory(FilePath);
        history.Add(Entry("GET https://a.test/ HTTP/1.1\r\n\r\n"));

        Assert.Null(history.Clear());

        Assert.Empty(new ComposerHistory(FilePath).Entries);
    }

    [Fact]
    public void AnUnreadableFileStartsAnEmptyHistory()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{ not json");

        Assert.Empty(new ComposerHistory(FilePath).Entries);
    }

    private static ComposerHistoryEntry Entry(string text, int bodySource = 0, string hex = "", string file = "") =>
        new(DateTimeOffset.Now, text, bodySource, hex, file);
}
