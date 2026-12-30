using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class MaterialMarket
{
    private readonly record struct Path(string Route, double Access, double Preference, bool Ally, bool Indirect = false);

    // Price and route access are common to all minerals in this close. Physical freight rides inside
    // the industrial invoices, so looking up a passage must not reserve its tonnage a second time.
    private sealed class Routes
    {
        private readonly Path?[,] _paths;
        private readonly Func<int, int, Path> _find;
        internal Path Between(int from, int to) => _paths[from, to] ??= _find(from, to);

        internal Routes(WorldState world, Scenario scenario, Geography geography, Dictionary<string, int> ids)
        {
            _paths = new Path?[ids.Count, ids.Count];
            var wars = WarCoalition.HostilePairs(world.Security);
            var disputes = BilateralDiplomacy.IndexDisputes(world.Security?.Disputes ?? [], new HashSet<string>());
            var payments = new TransitRoutes.CommercialAccess(world);
            var sanctions = (world.Security?.Disputes ?? []).Where(d => d.WarSince != null && d.PeaceOn == null)
                .SelectMany(d => d.Politics?.Responses ?? []).Where(r => r.Decision == "Economic sanctions")
                .Select(r => (r.CountryId, r.Partner)).ToHashSet();
            var partners = new HashSet<(string, string)>();
            foreach (var pact in world.Security?.DefensePacts ?? [])
                if (pact.DissolvedOn == null && pact.Since <= world.Date)
                    foreach (var a in pact.Members)
                        foreach (var b in pact.Members) partners.Add((a, b));
            var borders = world.Countries.Select(_ => new HashSet<int>()).ToArray();
            foreach (var (a, b) in Exposure.LandCrossings(scenario))
                if (geography.Owners.TryGetValue(a, out var i) && geography.Owners.TryGetValue(b, out var j) && i != j &&
                    !wars.Contains(BilateralDiplomacy.Key(world.Countries[i].Id, world.Countries[j].Id)))
                {
                    borders[i].Add(j);
                    borders[j].Add(i);
                }
            var security = (world.Security?.Defense ?? []).ToDictionary(f => f.CountryId);
            var sea = world.CivilTransport?.Maritime;
            var reports = (sea?.Ports ?? []).ToDictionary(p => p.TerminalId);
            var restrictions = (sea?.Passages ?? []).ToDictionary(p => p.Id, p => p.RestrictedShare);
            var ports = new (CivilTerminal? Site, double Capacity, double Access)[ids.Count];
            foreach (var t in scenario.CivilTransport?.Terminals ?? [])
            {
                if (t.Mode != "port" || !geography.Owners.TryGetValue(t.RegionId, out var owner)) continue;
                var report = reports.GetValueOrDefault(t.Id);
                var defence = security.GetValueOrDefault(world.Countries[owner].Id);
                var free = defence?.Approaches is { } risk ? MaritimeTrade.PortAvailability(risk, t.Id) : 1;
                free /= 1 + Math.Min(3, (report?.Waiting ?? 0) / Math.Max(1, report?.Capacity ?? 0));
                var capacity = free * (1 + t.MonthlyCapacity.Food + t.MonthlyCapacity.Energy);
                if (ports[owner].Site == null || ports[owner].Capacity < capacity) ports[owner] = (t, capacity, free);
            }
            // Landlocked markets use a reachable port, with a penalty for each transit border.
            var queue = new Queue<int>(Enumerable.Range(0, ids.Count).Where(i => ports[i].Site != null)
                .OrderByDescending(i => ports[i].Capacity));
            var gateway = Enumerable.Range(0, ids.Count).ToArray();
            while (queue.TryDequeue(out var i))
                foreach (var j in borders[i])
                    if (ports[j].Site == null)
                    {
                        ports[j] = (ports[i].Site, ports[i].Capacity, .88 * ports[i].Access);
                        gateway[j] = gateway[i];
                        queue.Enqueue(j);
                    }
            var contracts = new Dictionary<(int, int), double>();
            foreach (var (i, c) in world.Countries.Index())
                foreach (var deal in c.EconomyReport?.Suppliers ?? [])
                    if (ids.TryGetValue(deal.Supplier, out var source) && deal.OrderedUsd > 0)
                        contracts[(source, i)] = Math.Clamp(deal.DeliveredUsd / deal.OrderedUsd, 0, 1);
            _find = (i, j) =>
            {
                var a = world.Countries[i].Id;
                var b = world.Countries[j].Id;
                var key = BilateralDiplomacy.Key(a, b);
                if (i == j || wars.Contains(key)) return default;
                var ally = partners.Contains((a, b));
                var relationship = BilateralDiplomacy.Score(a, b, BilateralDiplomacy.Opening(scenario.Security, a, b),
                    disputes.GetValueOrDefault(key), world.Security?.DiplomaticRelations, key).FromFirst;
                var policy = world.PlayerStates?.Restrictions(a, b, world.Date);
                var sanction = sanctions.Contains((a, b)) || sanctions.Contains((b, a)) || policy?.Sanctions == true;
                var blocked = policy?.Embargo == true || relationship <= -85 || relationship < 20 &&
                    (geography.Origins.GetValueOrDefault(a)?.Access?.Embargo == b || geography.Origins.GetValueOrDefault(b)?.Access?.Embargo == a);
                var legal = blocked ? 0 : payments.Fraction(key) * (sanction ? .32 : 1);
                var direct = borders[i].Contains(j);
                var road = direct || borders[i].Overlaps(borders[j]);
                string route;
                double access;
                if (road)
                {
                    route = direct ? "land" : "transit";
                    access = direct ? 1 : .92;
                }
                else if (ports[i].Site is { } origin && ports[j].Site is { } destination)
                {
                    if (wars.Contains(BilateralDiplomacy.Key(world.Countries[gateway[i]].Id, b)) ||
                        wars.Contains(BilateralDiplomacy.Key(a, world.Countries[gateway[j]].Id))) return default;
                    route = "sea";
                    access = ports[i].Access * ports[j].Access;
                    foreach (var link in SeaPassages.Corridor(SeaPassages.Area(origin.Longitude, origin.Latitude),
                        SeaPassages.Area(destination.Longitude, destination.Latitude)))
                        access *= Math.Clamp(1 - restrictions.GetValueOrDefault(link), 0, 1);
                }
                else if (contracts.ContainsKey((i, j))) (route, access) = ("transit", .75);
                else return default;
                var known = contracts.TryGetValue((i, j), out var delivered);
                if (known) access *= .35 + .65 * delivered;
                var preference = (1 + relationship / 250) * (ally ? 1.42 : 1) * (known ? 1.34 : 1) * (direct ? 1.45 : road ? 1.19 : 1);
                // Leakage requires open physical access and a third market. A war or closed passage has no leakage.
                var leak = (blocked || sanction || legal <= 0) && access > 0 && (borders[i].Count > 1 || borders[j].Count > 1);
                if (leak && legal == 0) return new("indirect", .025 * access, .25, false, true);
                return new(route, Math.Clamp(access * legal, 0, 1), preference, ally, leak);
            };
        }
    }
}
