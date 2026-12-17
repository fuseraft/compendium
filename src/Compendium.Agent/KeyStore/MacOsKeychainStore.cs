using System.Diagnostics;

namespace Compendium.Agent.KeyStore;

// macOS: Keychain via the security CLI.
internal sealed class MacOsKeychainStore : IApiKeyStore
{
    private readonly string _service;
    private readonly string _account;

    public MacOsKeychainStore()
        : this("compendium", "llm-api-key")
    {
    }

    internal MacOsKeychainStore(string service, string account)
    {
        _service = service;
        _account = account;
    }

    public string StoreName => "macOS Keychain";

    public bool IsAvailable => OperatingSystem.IsMacOS();

    public async Task<string?> RetrieveAsync()
    {
        var (exit, stdout, _) = await RunAsync(
            ["find-generic-password", "-s", _service, "-a", _account, "-w"], stdin: null);
        return exit == 0 && !string.IsNullOrEmpty(stdout) ? stdout.Trim() : null;
    }

    public async Task StoreAsync(string apiKey)
    {
        var (args, stdin) = StoreCommand(_service, _account, apiKey);
        var (exit, _, stderr) = await RunAsync(args, stdin);

        // `security -i` doesn't reliably report a failed command in its exit code, so read the key back.
        if (exit != 0 || await RetrieveAsync() != apiKey)
        {
            throw new InvalidOperationException($"security store failed: {stderr.Trim()}");
        }
    }

    public async Task DeleteAsync()
    {
        await RunAsync(["delete-generic-password", "-s", _service, "-a", _account], stdin: null);
    }

    // The key goes in on stdin, hex-encoded for -X, so it never appears in an argument list that `ps` shows.
    internal static (string[] Args, string Stdin) StoreCommand(string service, string account, string apiKey)
    {
        var hex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(apiKey));
        // -U updates the entry if it already exists.
        var command = $"add-generic-password -U -s \"{service}\" -a \"{account}\" -X {hex}\n";
        return (["-i"], command);
    }

    private static async Task<(int Exit, string Stdout, string Stderr)> RunAsync(string[] args, string? stdin)
    {
        var psi = new ProcessStartInfo("security")
        {
            RedirectStandardInput  = stdin is not null,
            RedirectStandardOutput = true,
            RedirectStandardError  = true,
            UseShellExecute        = false,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var p   = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start security.");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        if (stdin is not null)
        {
            await p.StandardInput.WriteAsync(stdin);
            p.StandardInput.Close();
        }

        // Read stdout and stderr concurrently to prevent pipe-buffer deadlocks.
        var stdoutTask = p.StandardOutput.ReadToEndAsync(cts.Token);
        var stderrTask = p.StandardError.ReadToEndAsync(cts.Token);
        await Task.WhenAll(stdoutTask, stderrTask);
        await p.WaitForExitAsync(cts.Token);
        return (p.ExitCode, stdoutTask.Result, stderrTask.Result);
    }
}
