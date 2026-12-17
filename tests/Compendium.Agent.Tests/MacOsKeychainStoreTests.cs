using Compendium.Agent.KeyStore;

namespace Compendium.Agent.Tests;

public class MacOsKeychainStoreTests
{
    [Fact]
    public void StoreCommandKeepsTheKeyOutOfTheArguments()
    {
        var (args, stdin) = MacOsKeychainStore.StoreCommand("svc", "acct", "sk-secret-123");

        Assert.DoesNotContain(args, a => a.Contains("sk-secret-123"));
        Assert.DoesNotContain("sk-secret-123", stdin);
        Assert.Contains("-X 736B2D7365637265742D313233", stdin);
    }

    // Runs against the real Keychain on macOS (CI has a macOS runner), under a service name of its own.
    [Fact]
    public async Task StoresAndReadsBackAKeyOnMacOs()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var store = new MacOsKeychainStore("compendium-test-" + Guid.NewGuid(), "llm-api-key");
        try
        {
            await store.StoreAsync("sk-first \"quoted\" key");
            Assert.Equal("sk-first \"quoted\" key", await store.RetrieveAsync());

            await store.StoreAsync("sk-second");
            Assert.Equal("sk-second", await store.RetrieveAsync());
        }
        finally
        {
            await store.DeleteAsync();
        }

        Assert.Null(await store.RetrieveAsync());
    }
}
