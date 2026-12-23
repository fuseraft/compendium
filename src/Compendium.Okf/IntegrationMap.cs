namespace Compendium.Okf;

/// <summary>A system on the map: a concept when one is found, otherwise just the name a data map gave it.</summary>
public sealed record MapNode(string Key, string Label, string? ConceptId);

/// <summary>Data moving from one system to another, as one concept describes it.</summary>
public sealed record MapEdge(string From, string To, string Via, string Title, string Purpose, IReadOnlyList<string> Evidence, string Trust);

/// <summary>
/// The systems in a bundle and how data moves between them, read from its concepts: a Data Map's
/// <c>source_systems</c> and <c>destination_systems</c>, and an Integration's <c>from</c> and <c>to</c>, or else the
/// systems it links to, in order. Nothing is inferred beyond what the concepts say.
/// </summary>
public sealed class IntegrationMap
{
    public const int MaxHops = 6;
    public const int MaxPaths = 20;

    private static readonly string[] SystemTypes = ["System", "Application", "Service", "Database"];

    private IntegrationMap(IReadOnlyDictionary<string, MapNode> nodes, IReadOnlyList<MapEdge> edges)
    {
        Nodes = nodes;
        Edges = edges;
    }

    public IReadOnlyDictionary<string, MapNode> Nodes { get; }

    public IReadOnlyList<MapEdge> Edges { get; }

    public static IntegrationMap Build(Bundle bundle, DateTimeOffset now)
    {
        var nodes = new Dictionary<string, MapNode>(StringComparer.Ordinal);
        var byTitle = bundle.Concepts.Values
            .Where(c => SystemTypes.Contains(c.Type, StringComparer.OrdinalIgnoreCase))
            .GroupBy(c => c.Title.Trim().ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.Id, StringComparer.Ordinal).First());

        string NodeFor(string reference)
        {
            var trimmed = reference.Trim();
            var concept = bundle.Concepts.GetValueOrDefault(trimmed.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? trimmed[..^3] : trimmed)
                ?? byTitle.GetValueOrDefault(trimmed.ToLowerInvariant());
            var key = concept?.Id ?? "name:" + trimmed.ToLowerInvariant();
            if (!nodes.ContainsKey(key))
            {
                nodes[key] = new MapNode(key, concept?.Title ?? trimmed, concept?.Id);
            }

            return key;
        }

        var edges = new List<MapEdge>();
        foreach (var concept in bundle.Concepts.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            var (sources, destinations) = Ends(bundle, concept);
            if (sources.Count == 0 || destinations.Count == 0)
            {
                continue;
            }

            var evidence = Evidence(concept);
            var trust = ConceptTrust.Describe(concept, now);
            foreach (var from in sources.Select(NodeFor).Distinct())
            {
                foreach (var to in destinations.Select(NodeFor).Distinct().Where(to => to != from))
                {
                    edges.Add(new MapEdge(from, to, concept.Id, concept.Title, concept.Description, evidence, trust));
                }
            }
        }

        foreach (var system in byTitle.Values)
        {
            NodeFor(system.Id);
        }

        return new IntegrationMap(nodes, edges);
    }

    /// <summary>Every way data gets from one system to another, shortest first, up to <see cref="MaxHops"/> hops.</summary>
    public IReadOnlyList<IReadOnlyList<MapEdge>> Paths(string from, string to)
    {
        var found = new List<IReadOnlyList<MapEdge>>();
        if (!Nodes.ContainsKey(from) || !Nodes.ContainsKey(to) || from == to)
        {
            return found;
        }

        var outgoing = Edges.ToLookup(e => e.From);
        var path = new List<MapEdge>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { from };

        void Walk(string at)
        {
            if (found.Count >= MaxPaths * 4 || path.Count >= MaxHops)
            {
                return;
            }

            foreach (var edge in outgoing[at])
            {
                if (edge.To == to)
                {
                    found.Add([.. path, edge]);
                }
                else if (visited.Add(edge.To))
                {
                    path.Add(edge);
                    Walk(edge.To);
                    path.RemoveAt(path.Count - 1);
                    visited.Remove(edge.To);
                }
            }
        }

        Walk(from);
        return [.. found.OrderBy(p => p.Count).ThenBy(p => string.Join(">", p.Select(e => e.Via)), StringComparer.Ordinal).Take(MaxPaths)];
    }

    /// <summary>The systems whose name or id contains <paramref name="text"/>, with every system they exchange data with.</summary>
    public IntegrationMap Around(string text)
    {
        var needle = text.Trim();
        if (needle.Length == 0)
        {
            return this;
        }

        var matched = Nodes.Values
            .Where(n => n.Label.Contains(needle, StringComparison.OrdinalIgnoreCase) || n.Key.Contains(needle, StringComparison.OrdinalIgnoreCase))
            .Select(n => n.Key)
            .ToHashSet(StringComparer.Ordinal);
        var edges = Edges.Where(e => matched.Contains(e.From) || matched.Contains(e.To)).ToList();
        var keep = edges.SelectMany(e => new[] { e.From, e.To }).Concat(matched).ToHashSet(StringComparer.Ordinal);
        return new IntegrationMap(Nodes.Where(n => keep.Contains(n.Key)).ToDictionary(n => n.Key, n => n.Value, StringComparer.Ordinal), edges);
    }

    /// <summary>A column for each node so data flows left to right: a node sits one column past the furthest node feeding it.</summary>
    public IReadOnlyDictionary<string, int> Columns()
    {
        var column = Nodes.Keys.ToDictionary(k => k, _ => 0, StringComparer.Ordinal);

        // Relaxing at most once per node bounds the work and leaves cycles where they first settle.
        for (var round = 0; round < Nodes.Count; round++)
        {
            var changed = false;
            foreach (var edge in Edges)
            {
                if (column[edge.To] < column[edge.From] + 1 && column[edge.From] + 1 < Nodes.Count)
                {
                    column[edge.To] = column[edge.From] + 1;
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        return column;
    }

    private static (IReadOnlyList<string> Sources, IReadOnlyList<string> Destinations) Ends(Bundle bundle, Concept concept)
    {
        if (concept.Type.Equals("Data Map", StringComparison.OrdinalIgnoreCase))
        {
            return (Names(concept, "source_systems"), Names(concept, "destination_systems"));
        }

        if (!concept.Type.Equals("Integration", StringComparison.OrdinalIgnoreCase))
        {
            return ([], []);
        }

        var from = Names(concept, "from");
        var to = Names(concept, "to");
        if (from.Count > 0 && to.Count > 0)
        {
            return (from, to);
        }

        var systems = Links.OutgoingLinks(bundle, concept.Id)
            .Where(id => SystemTypes.Contains(bundle.Concepts[id].Type, StringComparer.OrdinalIgnoreCase))
            .ToList();
        return systems.Count >= 2 ? ([systems[0]], systems.Skip(1).ToList()) : ([], []);
    }

    private static IReadOnlyList<string> Names(Concept concept, string field) =>
        concept.Frontmatter.GetValueOrDefault(field) switch
        {
            string text => [.. text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(n => !n.Equals("N/A", StringComparison.OrdinalIgnoreCase))],
            IEnumerable<object> list => [.. list.Select(o => o?.ToString()?.Trim() ?? "").Where(n => n.Length > 0)],
            _ => [],
        };

    private static IReadOnlyList<string> Evidence(Concept concept) =>
        concept.Frontmatter.GetValueOrDefault("sources") is IEnumerable<object> sources
            ? [.. sources.OfType<IDictionary<object, object>>()
                .Select(s => new[] { "title", "resource", "id" }.Select(k => s.TryGetValue(k, out var v) ? v?.ToString() : null).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)))
                .OfType<string>()]
            : [];
}
