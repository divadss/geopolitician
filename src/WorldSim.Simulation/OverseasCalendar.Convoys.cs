using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    // Retain every unexpired booking in dispatch order. Avoid rebuilding
    // yesterday's entire list on days with no new sailings or releases.
    internal struct ReturnRoster
    {
        private readonly ImmutableArray<ReturnLift> opening;
        private ImmutableArray<ReturnLift>.Builder? updated;
        internal int Aircraft { get; private set; }
        internal int Ships { get; private set; }
        internal int Charters { get; private set; }

        internal ReturnRoster(ImmutableArray<ReturnLift>? returns, DateOnly date)
        {
            opening = returns ?? [];
            for (var i = 0; i < opening.Length; i++)
            {
                var lift = opening[i];
                if (lift.Available <= date)
                {
                    if (updated == null)
                    {
                        updated = ImmutableArray.CreateBuilder<ReturnLift>(opening.Length);
                        updated.AddRange(opening.AsSpan(0, i));
                    }
                    continue;
                }
                updated?.Add(lift);
                var slots = lift.AircraftSlots ?? (lift.Seats + lift.Freight);
                if (lift.Mode == "port") Ships = checked(Ships + slots);
                if (lift.Mode == "airport") Aircraft = checked(Aircraft + slots);
                Charters = checked(Charters + lift.CharteredSlots);
            }
        }

        internal void Book(ReturnLift lift) => (updated ??= opening.ToBuilder()).Add(lift);

        internal readonly DefenseState Close(DefenseState force) => updated == null ? force :
            force with { ReturningLift = updated.Count == 0 ? null : updated.DrainToImmutable() };
    }

    // The landing wave and the route's maturity are decided from the
    // opening roster. Only the unloading count changes during the day.
    internal sealed class LandingRoster(string? beach)
    {
        internal int Ashore, Offshore, Disembarked;
        private int? airDays, surfaceDays;
        internal bool HasPort { get; private set; }
        internal bool Equipped => airDays != null || surfaceDays != null;
        internal int SupplyDays => Math.Max(airDays ?? 0, surfaceDays ?? 0);

        // RouteFactor is monotone in the number of supply days for each
        // mode. Keep the two maxima separate, including zero-day routes.
        internal double Factor(double access) => Math.Max(
            RouteFactor(airDays ?? 0, true, access), RouteFactor(surfaceDays ?? 0, false, access));

        private void Observe(ArmyFormation group, OverseasLift lift)
        {
            if (lift.Mode == "port")
            {
                // A partially unloaded column counts once even across days.
                if (lift.LandingBattle != null)
                    Disembarked = checked(Disembarked + (lift.Arrived ? group.Personnel : Math.Min(group.Personnel, lift.Unloaded)));
                if (lift.Arrived && beach != null)
                {
                    if (lift.LandingBattle == beach) Ashore = checked(Ashore + group.Personnel);
                    if (lift.LandingBattle == null) Offshore = checked(Offshore + group.Personnel);
                }
            }
            if (!lift.Equipped) return;
            HasPort |= lift.Mode == "port";
            if (lift.Mode == "airport") airDays = Math.Max(airDays ?? 0, lift.SupplyDays);
            else surfaceDays = Math.Max(surfaceDays ?? 0, lift.SupplyDays);
        }

        internal static Dictionary<string, LandingRoster> Capture(ReadOnlySpan<ArmyFormation> formations,
            OverseasCampaign[] offshore, Dictionary<string, int> supported)
        {
            var routes = new Dictionary<string, LandingRoster>(Math.Max(offshore.Length, supported.Count), StringComparer.Ordinal);
            foreach (var campaign in offshore) routes.TryAdd(campaign.Id, new(campaign.LandingBattle));
            foreach (var id in supported.Keys)
                if (!routes.ContainsKey(id)) routes.Add(id, new(null));
            foreach (var group in formations)
            {
                if (group.Mission is not { Lift: { Returning: false } lift } mission) continue;
                if (!routes.TryGetValue(mission.BattleId, out var route))
                {
                    if (!lift.Equipped) continue;
                    routes.Add(mission.BattleId, route = new(null));
                }
                route.Observe(group, lift);
            }
            return routes;
        }
    }

    // One loading phase. A ship in transit still occupies a hull, an unfinished
    // load blocks another departure, a convoy on the road does neither.
    private sealed class Berth
    {
        private int sailing, unfinished, boarding;
        private List<(int Days, long Load)>? approaches;
        internal bool CanSail(double fleet) => unfinished == 0 && sailing < fleet;
        internal bool CanBoard => boarding == 0;
        internal long Approaching(int horizon)
        {
            long sum = 0;
            if (approaches != null)
                foreach (var (days, load) in approaches)
                    if (days <= horizon) sum += load;
            return sum;
        }
        internal void Change(ArmyFormation group, int delta, bool trackRoad = false)
        {
            var lift = group.Mission!.Lift!;
            if (lift.Approach is { Length: > 0 } road)
            {
                if (trackRoad) (approaches ??= []).Add((road.Length, (long)group.Personnel + lift.Cargo));
                return;
            }
            if (lift.Loaded < group.Personnel) boarding += delta;
            if (lift.Loaded < group.Personnel + (lift.Freight == null ? lift.Cargo : 0) ||
                lift.Freight is { } freight && freight.Loaded < lift.Cargo) unfinished += delta;
            else if (!lift.Arrived) sailing += delta;
        }
    }

    private sealed class Convoys(MovementDay day)
    {
        private readonly Dictionary<(string Battle, string Mode), (int Count, int People, int Ashore, int Moving)> active = [];
        private readonly Dictionary<(string Battle, string Mode, string Site), Berth> berths = [];
        private readonly Dictionary<(string Battle, string Landing), int> assigned = [];
        private readonly Dictionary<string, int> committed = [], landed = [];
        private readonly Dictionary<(string Battle, string Landing), int> incoming = [];

        internal (int Count, int People, int Ashore, int Moving) Route(string battle, string mode) =>
            active.GetValueOrDefault((battle, mode));
        internal Berth Site(string battle, string mode, string terminal)
        {
            var key = (battle, mode, terminal);
            if (!berths.TryGetValue(key, out var dock)) berths.Add(key, dock = new());
            return dock;
        }
        internal int Committed(string battle) => committed.GetValueOrDefault(battle);
        internal int Elsewhere(string battle, string? landing) => landing == null ? 0 :
            landed.GetValueOrDefault(landing) - incoming.GetValueOrDefault((battle, landing));
        internal TheatreBudget? Theatre(ForceBudget? budget, string campaign, string? target)
        {
            foreach (var t in budget?.Theatres ?? [])
                if (day.InCampaign(t.War, campaign) || target != null && day.Sector(t, target) != null) return t;
            return null;
        }

        private sealed class Total(MovementDay day, string campaign, string? target, TheatreBudget? theatre)
        {
            internal int People;
            internal void Change(string battle, string landing, int people)
            {
                if (battle == campaign || (theatre == null ? landing == target :
                    day.InCampaign(theatre.War, battle) || day.Sector(theatre, landing) != null))
                    People = checked(People + people);
            }
        }
        private readonly Dictionary<(string, string?, TheatreBudget?), Total> commitments = [];
        internal int Sent(string campaign, string? target, TheatreBudget? theatre)
        {
            var key = (campaign, target, theatre);
            if (commitments.TryGetValue(key, out var known)) return known.People;
            var total = new Total(day, campaign, target, theatre);
            foreach (var (pair, people) in assigned) total.Change(pair.Battle, pair.Landing, people);
            commitments.Add(key, total);
            return total.People;
        }

        // Staging columns lose exactly the dispatched amount. The new
        // transport receives that amount once under its actual campaign.
        internal void Track(ArmyFormation g, int? change = null)
        {
            if (DeploymentLogistics.CommittedMission(g) is not { } m) return;
            int people = change ?? g.Personnel;
            var target = m.Lift?.LandingBattle ?? m.BattleId;
            var pair = (m.BattleId, target);
            assigned[pair] = assigned.GetValueOrDefault(pair) + people;
            foreach (var total in commitments.Values) total.Change(m.BattleId, target, people);
            landed[target] = landed.GetValueOrDefault(target) + people;
            incoming[pair] = incoming.GetValueOrDefault(pair) + people;
            if (g.Branch == MilitaryBranch.Land) committed[target] = Committed(target) + people;
            if (m.Lift is not { } lift) return;
            var key = (m.BattleId, lift.Mode);
            var prior = active.GetValueOrDefault(key);
            active[key] = (prior.Count + 1, prior.People + people,
                prior.Ashore + (lift.Arrived && lift.LandingBattle != null ? people : 0),
                prior.Moving + (lift.Arrived ? 0 : 1));
            Site(m.BattleId, lift.Mode, lift.Terminal).Change(g, 1, true);
        }
    }
}
