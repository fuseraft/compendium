using Compendium.Web.Services;

namespace Compendium.Web.Tests;

public class BookmarkStoreTests : IDisposable
{
    private static readonly DateTime AtUtc = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
    private const string Ann = "human:ann@agency.gov";
    private const string Bob = "human:bob@agency.gov";

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-bookmarks-").FullName;
    private readonly BundleEntry _hr = new("hr", "HR", "/srv/hr", null);
    private readonly BundleEntry _eng = new("eng", "Eng", "/srv/eng", null);
    private readonly BookmarkStore _store;

    public BookmarkStoreTests() => _store = new BookmarkStore(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void EveryoneStartsWithSaved()
    {
        var folder = Assert.Single(_store.Folders(_hr, Ann));

        Assert.Equal((BookmarkStore.DefaultFolder, "Saved", 0), (folder.Id, folder.Name, folder.Items.Count));
        Assert.Empty(Directory.GetFiles(_dir, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void ToggleSavesThenRemovesNewestFirst()
    {
        _store.Toggle(_hr, Ann, "saved", "a", AtUtc);
        _store.Toggle(_hr, Ann, "saved", "b", AtUtc);
        Assert.Equal(["b", "a"], _store.Folders(_hr, Ann)[0].Items.Select(i => i.Concept));

        _store.Toggle(_hr, Ann, "saved", "a", AtUtc);

        Assert.Equal(["b"], _store.Folders(_hr, Ann)[0].Items.Select(i => i.Concept));
        Assert.Equal(["saved"], _store.FoldersHolding(_hr, Ann, "b"));
    }

    [Fact]
    public void EachBundleAndPersonKeepsTheirOwn()
    {
        _store.Toggle(_hr, Ann, "saved", "a", AtUtc);

        Assert.Empty(_store.Folders(_eng, Ann)[0].Items);
        Assert.Empty(_store.Folders(_hr, Bob)[0].Items);
        Assert.DoesNotContain("ann", string.Join(" ", Directory.GetFiles(_dir, "*", SearchOption.AllDirectories)));
    }

    [Fact]
    public void FoldersAreCreatedRenamedAndDeletedButSavedStays()
    {
        Assert.Null(_store.CreateFolder(_hr, Ann, "  Onboarding ", out var id));
        Assert.Null(_store.Rename(_hr, Ann, id!, "New hires"));
        Assert.Equal(["Saved", "New hires"], _store.Folders(_hr, Ann).Select(f => f.Name));

        Assert.Contains("can't be deleted", _store.DeleteFolder(_hr, Ann, "saved"));
        Assert.Contains("keeps its name", _store.Rename(_hr, Ann, "saved", "Mine"));
        Assert.Null(_store.DeleteFolder(_hr, Ann, id!));
        Assert.Single(_store.Folders(_hr, Ann));
    }

    [Theory]
    [InlineData("")]
    [InlineData("two\nlines")]
    public void AFolderNeedsAOneLineName(string name)
    {
        Assert.NotNull(_store.CreateFolder(_hr, Ann, name, out _));
    }

    [Fact]
    public void ASharedFolderShowsToThoseNamedInThatBundleOnly()
    {
        _store.CreateFolder(_hr, Ann, "Onboarding", out var id);
        _store.Toggle(_hr, Ann, id!, "a", AtUtc);

        Assert.Null(_store.Share(_hr, Ann, id!, ["HUMAN:BOB@agency.gov", Ann]));

        var shared = Assert.Single(_store.SharedWith(_hr, Bob));
        Assert.Equal(("Onboarding", Ann), (shared.Name, shared.Owner));
        Assert.Equal(["a"], shared.Items.Select(i => i.Concept));
        Assert.Empty(_store.SharedWith(_eng, Bob));
        Assert.Empty(_store.SharedWith(_hr, Ann));
        Assert.Equal(["HUMAN:BOB@agency.gov"], _store.Folders(_hr, Ann)[1].SharedWith);

        _store.Share(_hr, Ann, id!, []);
        Assert.Empty(_store.SharedWith(_hr, Bob));
    }

    [Fact]
    public void SomeoneElsesFoldersCantBeChanged()
    {
        _store.CreateFolder(_hr, Ann, "Onboarding", out var id);

        Assert.Equal("No such folder.", _store.Toggle(_hr, Bob, id!, "a", AtUtc));
        Assert.Equal("No such folder.", _store.DeleteFolder(_hr, Bob, id!));
        Assert.Equal(2, _store.Folders(_hr, Ann).Count);
    }

    [Fact]
    public void WithoutADataFolderBookmarksAreOff()
    {
        var off = new BookmarkStore(null);

        Assert.Contains("off", off.Toggle(_hr, Ann, "saved", "a", AtUtc));
        Assert.Empty(off.SharedWith(_hr, Bob));
    }
}
