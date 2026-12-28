using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record DepotThreat(string Owner, string RegionId, string Enemy, string DisputeId,
    bool Overrun, double Pressure, double Readiness, ImmutableArray<string> Destinations)
{
    internal bool Surrendered { get; init; }
    internal ImmutableArray<string> WarheadDestinations { get; init; } = Destinations;

    internal string Id(DateOnly date, bool nuclear) =>
        FormattableString.Invariant($"{date:yyyyMMdd}/depot/{Owner}/{RegionId}/{(nuclear ? "warheads" : "ammunition")}");

    internal DepotReport Report(DateOnly date, bool nuclear) => new(Id(date, nuclear), date, Owner, RegionId, Enemy);
}

internal static class DepotSecurity
{
    // Game thresholds. The upper bound matches the supply cutoff in MovementDay.
    internal const double Warning = .45;
    private const double Cutoff = .8;

    // A rapid breakthrough or several days of pressure give earlier warning
    // than one isolated skirmish. Never use projections or a future sample.
    internal static bool Warned(BattleState battle, bool ownerA, double pressure, DateOnly on)
    {
        if (pressure >= Warning) return true;
        if (pressure < .30 || battle.Track is not { IsEmpty: false } track) return false;
        var days = 0;
        for (var i = track.Length - 1; i >= 0; i--)
        {
            var sample = track[i];
            var age = on.DayNumber - sample.On.DayNumber;
            if (age <= 0) continue;
            if (age > 3) break;
            var prior = ownerA ? sample.B : sample.A;
            if (age == 1 && pressure - prior >= .12) return true;
            if (prior >= .30) days++;
        }
        return days == 3;
    }

    internal static ImmutableArray<DepotThreat> Assess(Scenario scenario, SecurityState state, DateOnly date, MovementDay? day)
    {
        SortedDictionary<string, DepotThreat>? threats = null;
        HashSet<string>? fighting = null;
        foreach (var occupation in state.Occupations ?? [])
        {
            if (occupation.Since != date || occupation.WithdrawalOn != null || occupation.CessionOn != null ||
                Unsettled(occupation.RegionId) || AlreadyReported(occupation.RegionId)) continue;
            var war = state.Disputes.FirstOrDefault(w => w.Id == occupation.DisputeId);
            if (war == null || (war.ActiveWarId ?? war.Id) != occupation.WarId ||
                !war.Opposes(occupation.Sovereign, occupation.Controller, date)) continue;
            var battle = war.Battles.FirstOrDefault(b => b.Id == occupation.BattleId && b.RegionId == occupation.RegionId);
            if (battle?.ClosedOn is not { } closed || closed >= date) continue;
            var owner = occupation.Sovereign;
            var force = state.Defense.FirstOrDefault(f => f.CountryId == owner);
            if (force == null) continue;
            // Count warning before the defeat. The occupation is entered a day later,
            // so the last sample (the fall itself) cannot provide advance notice.
            var enemyA = (battle.LocalParties?.SideA ?? war.SideA) == occupation.Controller;
            var warningDays = 0;
            foreach (var sample in battle.Track ?? [])
                if (closed.DayNumber - sample.On.DayNumber is >= 1 and <= 3 &&
                    Warned(battle, !enemyA, enemyA ? sample.A : sample.B, sample.On)) warningDays++;
            var response = closed == date.AddDays(-1) ? Readiness(force) * Math.Min(1, warningDays / 3d) : 0;
            (threats ??= new(StringComparer.Ordinal))[occupation.RegionId] =
                new(owner, occupation.RegionId, occupation.Controller, war.Id, true, 1, response, []);
        }

        // A signed capitulation can hand over intact conventional field stores
        // on a front actually held by the victor. It grants no national reserve,
        // new territory or access to warheads. A normal peace never does this.
        foreach (var war in state.Disputes)
        {
            if (war.Surrender is not { SignedOn: { } signed } surrender || signed != date ||
                war.DomesticOpposition != null) continue;
            var owner = surrender.Country;
            var enemy = owner == war.SideA ? war.SideB : war.SideA;
            foreach (var battle in war.Battles)
            {
                if (battle.Administrator != owner || battle.LocalParties != null ||
                    battle.ClosedOn < date.AddDays(-1) || battle.Line is not { LimitedTheatre: false, Sectors.Length: > 0 } line ||
                    line.On < date.AddDays(-2) || line.On > date || Unsettled(battle.RegionId) || AlreadyReported(battle.RegionId) ||
                    (owner == war.SideA ? line.ControlB : line.ControlA) < Warning ||
                    (owner == war.SideA ? line.Right : line.Left).Committed <= 0 ||
                    state.Occupations?.Any(o => o.RegionId == battle.RegionId && o.Controller != enemy) == true) continue;
                (threats ??= new(StringComparer.Ordinal)).TryAdd(battle.RegionId,
                    new DepotThreat(owner, battle.RegionId, enemy, war.Id, true, 1, 0, []) { Surrendered = true });
            }
        }

        // A live regional front can trigger evacuation. A battle score alone, a
        // small enclave or an old line from a suspended battle cannot.
        if (day != null && scenario.Security?.FormationNetwork is { } network)
        {
            foreach (var war in state.Disputes)
            {
                if (war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null) continue;
                foreach (var battle in war.Battles)
                {
                    if (battle.ClosedOn != null || battle.Suspended || battle.CeasefireUntil >= date ||
                        battle.Line is not { LimitedTheatre: false, Sectors.Length: > 0 } line || line.On != date) continue;
                    var region = battle.RegionId;
                    var owner = battle.Administrator;
                    var a = battle.LocalParties?.SideA ?? war.SideA;
                    var b = battle.LocalParties?.SideB ?? war.SideB;
                    if (owner != a && owner != b) continue;
                    var pressure = owner == a ? line.ControlB : line.ControlA;
                    var enemy = owner == a ? b : a;
                    if (pressure >= Cutoff || !Warned(battle, owner == a, pressure, date) || !war.Opposes(owner, enemy, date) ||
                        (owner == a ? line.Left : line.Right).Isolation > 0) continue;
                    var force = state.Defense.FirstOrDefault(f => f.CountryId == owner);
                    if (force == null || Readiness(force) <= 0) continue;
                    var nuclear = state.NuclearAffairs?.Countries.GetValueOrDefault(owner)?.Doctrine?.Inventory?.Stores
                        .Any(s => s.RegionId == region && !s.Blocked && s.Available > 0) == true;
                    // Today's unused issues may still be returned at close.
                    if (!nuclear && (force.DeploymentSupply is not { SpareFreightTons: > 0 } supply ||
                        supply.At(region)?.Warehouse is not ({ Stock.Rounds.Tons: > 0 } or { Used.Rounds.Tons: > 0 }))) continue;
                    if (AlreadyReported(region) || !Controlled(owner, region)) continue;
                    if (threats?.GetValueOrDefault(region) is { } prior && (prior.Pressure > pressure ||
                        prior.Pressure == pressure && string.CompareOrdinal(prior.DisputeId, war.Id) <= 0)) continue;
                    var reachable = Reachable(FormationRoutes.Graph.For(scenario, network), owner, region, nuclear);
                    if (reachable.Neighbours.IsEmpty) continue;
                    (threats ??= new(StringComparer.Ordinal))[region] =
                        new(owner, region, enemy, war.Id, false, pressure, Readiness(force), reachable.Neighbours)
                        { WarheadDestinations = reachable.All };
                }
            }
        }
        return threats == null ? [] : [.. threats.Values];

        bool AlreadyReported(string region) =>
            state.DepotReports?.Any(r => r.On == date && r.RegionId == region &&
                r.Stage is null or "Overrun" or "Evacuation") == true;

        bool Unsettled(string region) =>
            state.ContestedControl?.Any(c => c.RegionId == region && c.Since <= date) == true;

        bool Controlled(string owner, string region) =>
            DepotTransport.Controlled(scenario, state, day, owner, region, date);

        // Ordinary freight moves to the adjacent rear. Dedicated warhead stores
        // are sparse, so search up to three connected regions, nearest first.
        (ImmutableArray<string> Neighbours, ImmutableArray<string> All) Reachable(
            FormationRoutes.Graph graph, string owner, string region, bool nuclear)
        {
            fighting ??= state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null)
                .SelectMany(w => w.Battles).Where(b => b.ClosedOn == null || b.ClosedOn >= date)
                .Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
            var reached = new HashSet<string>(StringComparer.Ordinal) { region };
            var result = ImmutableArray.CreateBuilder<string>();
            ImmutableArray<string> neighbours = [];
            IEnumerable<string> layer = [region];
            for (var depth = 1; depth <= (nuclear ? 3 : 1); depth++)
            {
                var next = new List<string>();
                foreach (var from in layer)
                    foreach (var link in graph[from])
                    {
                        if (link.SeaCrossing || link.FleetOnly || !reached.Add(link.To) ||
                            fighting.Contains(link.To) || !Controlled(owner, link.To)) continue;
                        next.Add(link.To);
                    }
                if (next.Count == 0) break;
                next.Sort(StringComparer.Ordinal);
                result.AddRange(next);
                if (depth == 1) neighbours = [.. next];
                layer = next;
            }
            return (neighbours, nuclear ? result.DrainToImmutable() : neighbours);
        }
    }

    private static double Readiness(DefenseState force)
    {
        if (force.Governance?.CanAuthorize == false) return 0;
        var command = force.Governance?.Authority switch
        {
            MilitaryAuthority.NoAuthority => 0,
            MilitaryAuthority.Transition => .55,
            MilitaryAuthority.Caretaker => .8,
            _ => 1d
        };
        return command * Math.Clamp(force.Readiness / 100, 0, 1);
    }

    internal static SecurityState Record(SecurityState state, DateOnly date, ImmutableArray<DepotReport>.Builder? reports,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var old = state.DepotReports ?? [];
        if (reports is not { Count: > 0 } && (old.IsEmpty || old[0].VisibleOn(date))) return state;
        var recent = ImmutableArray.CreateBuilder<DepotReport>();
        foreach (var report in old)
            if (report.VisibleOn(date)) recent.Add(report);
        if (reports != null)
            foreach (var report in reports)
            {
                recent.Add(report);
                // Individual replenishment and retirement rows stay in the
                // logistics view. Only exceptional movements enter the journal.
                if (report.Stage is "Supply" or "Supplied" or "Expired") continue;
                var (title, explanation) = Describe(report);
                var type = report.Stage switch
                {
                    "Released" or "Recovered" => "depot_recovery",
                    "Diverted" or "Delivered" or "Returned" => "depot_transfer",
                    _ => report.Destination == null ? "depot_overrun" : "depot_evacuated"
                };
                var cause = type == "depot_overrun" ? events.LastOrDefault(e => e.Type == "region_occupied" && e.Date == date &&
                    e.RegionId == report.RegionId && e.CountryId == report.Enemy)?.Id : null;
                var actor = report.Stage == "Released" ? report.Enemy : report.Owner;
                events.Add(new(report.EventId, type, date, actor, report.RegionId, title, explanation, cause,
                    PartnerCountryId: type == "depot_overrun" ? report.Enemy : report.Stage == "Released" ? report.Owner : null));
            }
        return state with { DepotReports = recent.Count == 0 ? null : recent.DrainToImmutable() };
    }

    private static (string Title, string Explanation) Describe(DepotReport report)
    {
        if (report.Stage == "Released")
            return ("Captured ammunition released", FormattableString.Invariant($"{report.Enemy} cleared {report.Captured.Tons:0.###} t of captured ammunition for use."));
        if (report.Stage == "Recovered")
            return ("Abandoned ammunition recovered", FormattableString.Invariant($"{report.Owner} recovered {report.Recovered.Tons:0.###} t of ammunition."));
        if (report.Stage == "Diverted") return ("Transfer diverted", $"New destination · {report.Destination}");
        var delivered = report.Stage is "Delivered" or "Returned";
        if (report.Moved > 0)
            return delivered ? ("Warheads moved to safety", FormattableString.Invariant($"{report.Moved} warheads moved to {report.Destination}."))
                : ("Warhead evacuation started", FormattableString.Invariant($"{report.Moved} warheads dispatched to {report.Destination}."));
        if (report.Disabled + report.Blocked > 0)
            return ("Warhead store overrun", FormattableString.Invariant($"{report.Disabled} warheads disabled. {report.Blocked} remain inaccessible to both sides."));
        if (report.Destination != null)
            return delivered ? ("Ammunition evacuated", FormattableString.Invariant($"{report.Evacuated.Tons:0.###} t of ammunition moved to {report.Destination}."))
                : ("Ammunition evacuation started", FormattableString.Invariant($"{report.Evacuated.Tons:0.###} t of ammunition dispatched to {report.Destination}."));
        return ("Ammunition depot overrun", FormattableString.Invariant($"Defenders destroyed {report.Destroyed.Tons:0.###} t. {report.Enemy} is inspecting {report.Pending.Tons:0.###} t. {report.Abandoned.Tons:0.###} t were abandoned."));
    }
}
