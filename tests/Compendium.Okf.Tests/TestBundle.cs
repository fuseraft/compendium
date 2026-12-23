namespace Compendium.Okf.Tests;

/// <summary>A throwaway bundle written from (relative path, file text) pairs.</summary>
internal sealed class TestBundle : IDisposable
{
    public TestBundle(params (string Path, string Text)[] files)
    {
        Root = Directory.CreateTempSubdirectory("compendium-okf-").FullName;
        foreach (var (path, text) in files)
        {
            Write(path, text);
        }
    }

    public string Root { get; }

    public Bundle Load() => BundleLoader.LoadBundle(Root);

    public void Write(string path, string text)
    {
        var full = System.IO.Path.Combine(Root, path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    public string Read(string path) => File.ReadAllText(System.IO.Path.Combine(Root, path));

    public static string Concept(string title, string description = "", string body = "", string extra = "") =>
        $"---\ntype: System\ntitle: {title}\ndescription: {description}\n{extra}---\n\n{body}\n";

    public void Dispose() => DeleteTree(Root);

    /// <summary>Deletes a folder that may hold a git repository: git writes its objects read-only, which Windows won't delete.</summary>
    public static void DeleteTree(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(path, recursive: true);
    }
}
