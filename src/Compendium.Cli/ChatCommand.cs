using Compendium.Agent;
using Compendium.Okf;
using DotNetEnv;

namespace Compendium.Cli;

public static class ChatCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        var envPath = RepoLocator.EnvPath();
        if (File.Exists(envPath))
        {
            Env.Load(envPath);
        }

        var settings = AgentSettings.TryLoad();
        if (settings is null)
        {
            Console.WriteLine("Not configured yet — run `compendium init` first.");
            return 1;
        }

        var bundlePath = ParseBundlePath(args) ?? RepoLocator.DefaultBundlePath();
        if (bundlePath is null)
        {
            Console.WriteLine("--bundle <path> is required.");
            return 1;
        }
        var allowWrite = args.Contains("--allow-write");
        var bundle = BundleLoader.LoadBundle(bundlePath);
        var tools = new CompendiumTools(bundle);
        var agent = CompendiumAgentFactory.Create(settings, tools, allowWrite);

        Console.WriteLine($"Compendium — {bundle.Concepts.Count} concept(s) loaded from {bundle.RootPath}");
        Console.WriteLine(allowWrite
            ? "Write access enabled — the agent may create/update concepts, add links, and flag concepts for review."
            : "Read-only session — pass --allow-write to let the agent create or modify concepts.");
        Console.WriteLine("Ask a question, or type 'exit' to quit.");

        var session = await agent.CreateSessionAsync();

        while (true)
        {
            Console.Write("\n> ");
            var input = Console.ReadLine();
            if (string.IsNullOrWhiteSpace(input) || input.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            tools.ResetSources();
            Microsoft.Agents.AI.AgentResponse response;
            try
            {
                response = await agent.RunAsync(input, session);
            }
            catch (Exception ex) when (ex is System.ClientModel.ClientResultException or HttpRequestException or TaskCanceledException)
            {
                // A model or network failure ends this question, not the session.
                Console.WriteLine($"The model request failed: {ex.Message.Split('\n')[0]}");
                continue;
            }

            Console.WriteLine(response.Text);
            if (tools.SourcesRead.Count > 0)
            {
                var now = DateTimeOffset.UtcNow;
                var current = Compendium.Okf.BundleLoader.LoadBundle(bundle.RootPath);
                Console.WriteLine("\nSources the agent read:");
                foreach (var id in tools.SourcesRead.Where(current.Concepts.ContainsKey))
                {
                    Console.WriteLine($"  {id} ({Compendium.Okf.ConceptTrust.Describe(current.Concepts[id], now)})");
                }
            }
            else
            {
                Console.WriteLine("\nThe agent didn't open any concept for this answer. Check it against the bundle before relying on it.");
            }
        }

        return 0;
    }

    private static string? ParseBundlePath(string[] cliArgs)
    {
        for (var i = 0; i < cliArgs.Length - 1; i++)
        {
            if (cliArgs[i] == "--bundle")
            {
                return cliArgs[i + 1];
            }
        }

        return null;
    }
}
