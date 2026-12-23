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
