using System.Diagnostics;

namespace Compendium.Web.Tests;

/// <summary>Turns a bundle folder into a git repository whose changes Compendium commits.</summary>
internal static class TestGit
{
    public static void KeepHistory(string bundleRoot)
    {
        Directory.CreateDirectory(Path.Combine(bundleRoot, ".compendium"));
        File.WriteAllText(Path.Combine(bundleRoot, ".compendium", "config.json"), """{ "history": "git" }""");
        Run(bundleRoot, "init", "-q");
        Run(bundleRoot, "add", "-A");
        Run(bundleRoot, "-c", "user.name=Setup", "-c", "user.email=setup@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "Start");
    }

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

    public static string Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output;
    }
}
