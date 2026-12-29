using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // A border changes the operator of a physical line. Its load, paid extensions
    // and new capacity are divided on exactly the same basis as the opening atlas.
    private sealed record Division(string Parent, string Child, double Share, double Ports,
        HashSet<string> Retained, HashSet<string> Transferred, double Grid)
    {
        internal double Part(string peer)
        {
            if (Transferred.Contains(peer)) return Retained.Contains(peer) ? Share : 1;
            // Keep a submarine connection with the established operator unless
            // the entire coast has passed to its successor.
            return Retained.Contains(peer) || Ports != 1 ? 0 : 1;
        }

        internal static Division At(Scenario scenario, Dictionary<string, string> owners, Independence state)
        {
            var parent = state.Parent;
            var child = state.Id;
            foreach (var region in state.Regions) owners[region] = child;
            var leaves = new HashSet<string>(StringComparer.Ordinal);
            var stays = new HashSet<string>(StringComparer.Ordinal);
            var network = scenario.Security?.FormationNetwork;
            foreach (var link in network?.Links ?? [])
            {
                if (link.SeaCrossing || link.FleetOnly || OpeningAtlas.Islands.Contains(link.From) ||
                    OpeningAtlas.Islands.Contains(link.To) || !owners.TryGetValue(link.From, out var from) ||
                    !owners.TryGetValue(link.To, out var to) || from == to) continue;
                if (from == parent) stays.Add(to);
                if (from == child) leaves.Add(to);
                if (to == parent) stays.Add(from);
                if (to == child) leaves.Add(from);
            }
            long local = 0, total = 0;
            foreach (var country in scenario.Countries)
                foreach (var region in country.Regions)
                {
                    if (owners[region.Id] == child) local += region.Population;
                    if (owners[region.Id] == parent || owners[region.Id] == child) total += region.Population;
                }
            var share = total > 0 ? (double)local / total : .5;
            var ports = network?.Ports ?? [];
            var retainedPorts = ports.Count(p => owners.GetValueOrDefault(p) == parent);
            var transferredPorts = ports.Count(p => owners.GetValueOrDefault(p) == child);
            var coast = retainedPorts + transferredPorts;
            return new(parent, child, share, coast == 0 ? 0 : (double)transferredPorts / coast, stays, leaves,
                leaves.Contains(parent) ? state.Terms?.GridCapacity ?? 0 : 0);
        }

        private string Replace(string endpoint) => endpoint == Parent ? Child : endpoint;

        internal EnergyAtlas Apply(EnergyAtlas atlas)
        {
            var lines = new List<Corridor>(atlas.Lines.Length + 4);
            foreach (var line in atlas.Lines)
            {
                if (line.A != Parent && line.B != Parent) { lines.Add(line); continue; }
                var part = Part(line.A == Parent ? line.B : line.A);
                if (part < 1) lines.Add(line with { Annual = line.Annual * (1 - part) });
                if (part > 0) lines.Add(line with
                {
                    A = Replace(line.A),
                    B = Replace(line.B),
                    Annual = line.Annual * part
                });
            }
            if (Grid > 0) lines.Add(new(4, Parent, Child, Grid * 12, 0));
            var terminals = new List<Terminal>(atlas.Terminals.Length + 1);
            foreach (var terminal in atlas.Terminals)
            {
                if (terminal.Country != Parent) { terminals.Add(terminal); continue; }
                if (Ports < 1) terminals.Add(terminal with { Annual = terminal.Annual * (1 - Ports) });
                if (Ports > 0) terminals.Add(terminal with { Country = Child, Annual = terminal.Annual * Ports });
            }
            var exchanges = new List<Exchange>(atlas.Exchanges.Length);
            foreach (var flow in atlas.Exchanges)
            {
                if (flow.A != Parent && flow.B != Parent) { exchanges.Add(flow); continue; }
                var part = Part(flow.A == Parent ? flow.B : flow.A);
                if (part < 1) exchanges.Add(flow with { Volume = flow.Volume * (1 - part) });
                if (part > 0) exchanges.Add(flow with
                {
                    A = Replace(flow.A),
                    B = Replace(flow.B),
                    Volume = flow.Volume * part
                });
            }
            Dictionary<string, double> Divide(Dictionary<string, double> values)
            {
                if (!values.TryGetValue(Parent, out var amount)) return values;
                return new(values) { [Parent] = amount * (1 - Share), [Child] = amount * Share };
            }
            return atlas with
            {
                Lines = [.. lines],
                Terminals = [.. terminals],
                Exchanges = [.. exchanges],
                NetImports = Divide(atlas.NetImports),
                Refineries = Divide(atlas.Refineries)
            };
        }

        private IEnumerable<EnergyLine> Reassign(EnergyLine line)
        {
            if (line.A != Parent && line.B != Parent) { yield return line; yield break; }
            var part = Part(line.A == Parent ? line.B : line.A);
            EnergyLine Scale(double fraction) => line with
            {
                Capacity = line.Capacity * fraction,
                Added = line.Added * fraction,
                Used = line.Used * fraction
            };
            if (part < 1) yield return Scale(1 - part);
            if (part > 0) yield return Scale(part) with { A = Replace(line.A), B = Replace(line.B) };
        }

        internal PowerSystem Apply(PowerSystem power, HashSet<string> selected, double residents)
        {
            var books = power.Countries.ToDictionary();
            var origin = books[Parent];
            var lines = (origin.Lines ?? []).SelectMany(Reassign).ToList();
            if (Grid > 0) lines.Add(new(4, Parent, Child, Grid, 0));

            double Obligation(EnergyContract deal, string peer) => deal.Mode == "LNG" ? Ports :
                deal.Mode is "pipeline" or "grid" && origin.Lines?.Any(l => l.Carrier == deal.Carrier &&
                    (l.A == peer || l.B == peer)) == true ? Part(peer) : residents;
            PowerAccount Account(bool child)
            {
                var country = child ? Child : Parent;
                double Portion(double value) => child ? value : 1 - value;
                var share = Portion(Ports);
                var account = Partition(origin, selected, child, Portion(residents));
                account.Fuels[1] = account.Fuels[1] with { InTransit = origin.Fuels[1].InTransit * share };
                return account with
                {
                    Lines = lines.Where(l => l.A == country || l.B == country).ToArray(),
                    Contracts = origin.Contracts?.Select(c => (Deal: c, Share: Portion(Obligation(c, c.Supplier))))
                        .Where(x => x.Share > 0).Select(x => x.Deal with { Minimum = x.Deal.Minimum * x.Share }).ToArray(),
                    LngCapacity = origin.LngCapacity * share,
                    LngImportCapacity = origin.LngImportCapacity * share,
                    LngExportCapacity = origin.LngExportCapacity * share,
                    AtSea = origin.AtSea * share,
                    LngSent = origin.LngSent * share
                };
            }
            books[Child] = Account(true);
            books[Parent] = Account(false);
            foreach (var (id, account) in power.Countries)
            {
                if (id == Parent) continue;
                var other = account;
                if (account.Lines?.Any(l => l.A == Parent || l.B == Parent) == true)
                    other = other with { Lines = account.Lines.SelectMany(Reassign).ToArray() };
                if (account.Contracts?.Any(c => c.Supplier == Parent) == true)
                {
                    var updated = new List<EnergyContract>(account.Contracts.Length + 1);
                    foreach (var deal in account.Contracts)
                    {
                        if (deal.Supplier != Parent) { updated.Add(deal); continue; }
                        var part = Obligation(deal, id);
                        if (part < 1) updated.Add(deal with { Minimum = deal.Minimum * (1 - part) });
                        if (part > 0) updated.Add(deal with { Supplier = Child, Minimum = deal.Minimum * part });
                    }
                    other = other with { Contracts = [.. updated] };
                }
                if (other != account) books[id] = other;
            }
            return power with { Countries = books };
        }
    }

    private static EnergyAtlas InheritedAtlas(Scenario scenario, Dictionary<string, string> owners)
    {
        var atlas = OpeningAtlas;
        // Rewind the temporary owner index and replay chronologically. A successor
        // may itself split, and both ends of a line may change hands.
        foreach (var state in scenario.Successions.Reverse())
            foreach (var region in state.Regions) owners[region] = state.Parent;
        foreach (var state in scenario.Successions)
            atlas = Division.At(scenario, owners, state).Apply(atlas);
        return atlas;
    }

    internal static PowerSystem Partition(PowerSystem power, Scenario scenario, Independence state,
        HashSet<string> regions, double share)
    {
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id))).ToDictionary();
        // Other partitions may already have settled at this same monthly close.
        foreach (var (id, account) in power.Countries)
            foreach (var grid in account.Regions) owners[grid.Region] = id;
        return Division.At(scenario, owners, state).Apply(power, regions, share);
    }

    internal static double TransferCapacity(Scenario scenario, PowerAccount? account, HashSet<string> regions)
    {
        if (account == null) return 0;
        var grid = account.Regions.ToDictionary(g => g.Region);
        var here = new HashSet<string>();
        var there = new HashSet<string>();
        foreach (var link in scenario.Security?.FormationNetwork?.Links ?? [])
        {
            if (link.SeaCrossing || link.FleetOnly || !grid.ContainsKey(link.From) || !grid.ContainsKey(link.To) ||
                OpeningAtlas.Islands.Contains(link.From) || OpeningAtlas.Islands.Contains(link.To) ||
                regions.Contains(link.From) == regions.Contains(link.To)) continue;
            here.Add(regions.Contains(link.From) ? link.From : link.To);
            there.Add(regions.Contains(link.From) ? link.To : link.From);
        }
        // Count a substation once even when several neighbours share it.
        return Math.Max(0, Math.Min(here.Sum(id => grid[id].Capacity), there.Sum(id => grid[id].Capacity)));
    }
}
