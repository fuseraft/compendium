namespace Compendium.Agent.Tests;

public class ReadRootsTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "compendium-readroots-" + Guid.NewGuid());
    private readonly string _root;
    private readonly string _outside;

    public ReadRootsTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_temp, "root")).FullName;
        _outside = Directory.CreateDirectory(Path.Combine(_temp, "outside")).FullName;
        File.WriteAllText(Path.Combine(_root, "inside.md"), "inside");
        File.WriteAllText(Path.Combine(_outside, "secret.txt"), "outside");
    }

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Fact]
    public void AbsolutePathInsideARootResolves()
    {
        var roots = new ReadRoots([_root]);

        Assert.True(roots.TryResolve(Path.Combine(_root, "inside.md"), out var full, out _));
        Assert.EndsWith("inside.md", full);
    }

    [Fact]
    public void RelativePathResolvesAgainstTheFirstRoot()
    {
        var roots = new ReadRoots([_root, _outside]);

        // The resolved path can be the real one (macOS's /var is a link to /private/var).
        Assert.True(roots.TryResolve("inside.md", out var full, out _));
        Assert.EndsWith(Path.Combine("root", "inside.md"), full);
        Assert.Equal("inside", File.ReadAllText(full));
    }

    [Fact]
    public void ParentTraversalOutOfTheRootIsDenied()
    {
        var roots = new ReadRoots([_root]);

        Assert.False(roots.TryResolve(Path.Combine("..", "outside", "secret.txt"), out _, out var error));
        Assert.Contains("outside the directories", error);
    }

    [Fact]
    public void AbsolutePathOutsideEveryRootIsDenied()
    {
        var roots = new ReadRoots([_root]);

        Assert.False(roots.TryResolve(Path.Combine(_outside, "secret.txt"), out _, out _));
    }

    [Fact]
    public void SiblingWithTheRootAsAPrefixIsDenied()
    {
        var sibling = Directory.CreateDirectory(_root + "-sibling").FullName;
        var roots = new ReadRoots([_root]);

        Assert.False(roots.TryResolve(Path.Combine(sibling, "x.md"), out _, out _));
    }

    [Fact]
    public void ExtraRootIsReadable()
    {
        var roots = new ReadRoots([_root, _outside]);

        Assert.True(roots.TryResolve(Path.Combine(_outside, "secret.txt"), out _, out _));
    }

    [Fact]
    public void FileLinkPointingOutsideIsDenied()
    {
        var link = Path.Combine(_root, "link.txt");
        if (!TryCreateLink(() => File.CreateSymbolicLink(link, Path.Combine(_outside, "secret.txt"))))
        {
            return;
        }

        var roots = new ReadRoots([_root]);

        Assert.False(roots.TryResolve(link, out _, out _));
    }

    [Fact]
    public void FileUnderADirectoryLinkPointingOutsideIsDenied()
    {
        var link = Path.Combine(_root, "linked-dir");
        if (!TryCreateLink(() => Directory.CreateSymbolicLink(link, _outside)))
        {
            return;
        }

        var roots = new ReadRoots([_root]);

        Assert.False(roots.TryResolve(Path.Combine(link, "secret.txt"), out _, out _));
    }

    [Theory]
    [InlineData(".env")]
    [InlineData(".env.production")]
    [InlineData("server.pem")]
    [InlineData("tls.key")]
    [InlineData("id_ed25519")]
    [InlineData("id_rsa.pub")]
    public void SecretFilesAreDenied(string name)
    {
        var roots = new ReadRoots([_root]);

        Assert.False(roots.TryResolve(Path.Combine(_root, name), out _, out var error));
        Assert.Contains("may hold secrets", error);
    }

    [Fact]
    public void EnvExampleIsReadable()
    {
        Assert.False(ReadRoots.IsSecret(Path.Combine(_root, ".env.example")));
    }

    [Fact]
    public void NoRootsDeniesEverything()
    {
        var roots = new ReadRoots([]);

        Assert.False(roots.TryResolve(Path.Combine(_root, "inside.md"), out _, out var error));
        Assert.Contains("No directory", error);
    }

    // Creating a link needs a privilege on Windows that a test runner may not have.
    private static bool TryCreateLink(Action create)
    {
        try
        {
            create();
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
