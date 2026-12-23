using Compendium.Okf;

namespace Compendium.Cli;

public static class IndexCommand
{
    public const string Usage = "Usage: compendium index --bundle <path> [--folder <folder>] [--write]";

    public static Task<int> RunAsync(string[] args)
    {
        var at = Array.IndexOf(args, "--bundle");
        var bundlePath = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        var folderAt = Array.IndexOf(args, "--folder");
        var folder = folderAt >= 0 && folderAt + 1 < args.Length ? args[folderAt + 1] : null;

        if (bundlePath is null)
        {
            Console.WriteLine(Usage);
            return Task.FromResult(1);
        }

        if (!Directory.Exists(bundlePath))
        {
            Console.WriteLine($"Bundle not found: {bundlePath}");
            return Task.FromResult(1);
        }

        var bundle = BundleLoader.LoadBundle(bundlePath);
        if (args.Contains("--write"))
        {
            var written = BundleIndex.Write(bundle);
            Console.WriteLine(written.Count == 0
                ? "Every index.md is up to date. Indexes written by a person are left alone."
                : string.Join('\n', written.Select(p => $"Wrote {p}")) + "\nIndexes written by a person were left alone.");
            return Task.FromResult(0);
        }

        var index = BundleIndex.For(bundle, folder);
        if (index is null)
        {
            Console.WriteLine($"No folder '{folder}' in this bundle.");
            return Task.FromResult(1);
        }

        var now = DateTimeOffset.UtcNow;
        Console.Write(BundleIndex.Render(index, id => ConceptTrust.Describe(bundle.Concepts[id], now)));
        return Task.FromResult(0);
    }
}
