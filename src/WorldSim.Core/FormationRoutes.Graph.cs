using System.Runtime.CompilerServices;

namespace WorldSim.Core;

public sealed partial class FormationRoutes
{
    // Ordinal ids preserve the old queue tie-break. Keep parallel links and
    // input order for routing, but expose a distinct, sorted ground graph.
    internal sealed class Graph
    {
        internal readonly string[] Names;
        internal readonly Dictionary<string, int> Ids;
        private readonly int[] offsets;
        private readonly int[][] neighbours;
        internal readonly int[][] OwnedNeighbours;
        internal readonly IReadOnlyDictionary<string, string> Owners;
        internal readonly ILookup<string, string> Clusters;
        private readonly FormationLink[] links;
        internal readonly int[] Targets;
        // The graph is scoped to the exact scenario and network. Parallel
        // links have independent entries even if their endpoints coincide.
        internal sealed record Cost(JourneyLeg? Leg);
        internal readonly Cost?[] BaseCosts;
        internal readonly bool[] Dated;
        internal readonly SailingMap Sailing = new();

        private static readonly ConditionalWeakTable<Scenario, ConditionalWeakTable<FormationNetwork, Graph>> Maps = new();

        internal static Graph For(Scenario scenario, FormationNetwork network) =>
            Maps.GetValue(scenario, static _ => new()).GetValue(network, n => new Graph(scenario, n));

        private Graph(Scenario scenario, FormationNetwork network)
        {
            Names = scenario.Countries.SelectMany(c => c.Regions).Select(r => r.Id)
                .Concat((network.SeaRegions ?? []).Select(r => r.Id))
                .Concat(network.Links.SelectMany(l => new[] { l.From, l.To }))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            Ids = Names.Index().ToDictionary(x => x.Item, x => x.Index, StringComparer.Ordinal);
            offsets = new int[Names.Length + 1];
            Owners = ScenarioIndex.For(scenario).Owners;
            Clusters = Owners.ToLookup(p => p.Value, p => p.Key, StringComparer.Ordinal);
            foreach (var link in network.Links)
            {
                offsets[Ids[link.From] + 1]++;
                offsets[Ids[link.To] + 1]++;
            }
            for (int i = 1; i < offsets.Length; i++) offsets[i] += offsets[i - 1];
            var write = (int[])offsets.Clone();
            links = new FormationLink[offsets[^1]];
            Targets = new int[links.Length];
            BaseCosts = new Cost[checked(4 * links.Length)];
            Dated = new bool[links.Length];
            var restricted = (scenario.Security?.Disputes ?? []).SelectMany(w => w.Fronts)
                .Where(f => f.AccessRestrictions is { Length: > 0 }).Select(f => f.RegionId).ToHashSet();
            foreach (var link in network.Links)
            {
                Add(link);
                Add(link with { From = link.To, To = link.From });
            }
            neighbours = new int[Names.Length][];
            OwnedNeighbours = new int[Names.Length][];
            var ground = new List<int>();
            for (var i = 0; i < Names.Length; i++)
            {
                ground.Clear();
                for (int j = offsets[i]; j < offsets[i + 1]; j++)
                    if (!links[j].FleetOnly) ground.Add(Targets[j]);
                ground.Sort();
                for (int j = ground.Count - 1; j > 0; j--)
                    if (ground[j] == ground[j - 1]) ground.RemoveAt(j);
                neighbours[i] = ground.ToArray();
                // Most rows are entirely on land. Share them between the
                // general graph and marches using the scenario's own borders.
                OwnedNeighbours[i] = ground.RemoveAll(n => !Owners.ContainsKey(Names[n])) == 0
                    ? neighbours[i] : ground.ToArray();
            }

            void Add(FormationLink link)
            {
                var j = write[Ids[link.From]]++;
                links[j] = link;
                Dated[j] = !link.SeaCrossing && (restricted.Contains(link.From) || restricted.Contains(link.To));
                Targets[j] = Ids[link.To];
            }
        }

        internal ReadOnlySpan<int> Adjacent(int id) => neighbours[id];
        internal int Start(int id) => offsets[id];
        internal int End(int id) => offsets[id + 1];
        internal FormationLink Link(int index) => links[index];
        internal ArraySegment<FormationLink> this[string name] => Ids.TryGetValue(name, out var i)
            ? new(links, offsets[i], offsets[i + 1] - offsets[i]) : ArraySegment<FormationLink>.Empty;
    }

    internal Graph Network => _links;
}
