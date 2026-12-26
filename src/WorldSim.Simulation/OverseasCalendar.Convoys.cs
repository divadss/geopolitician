using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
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
            if (g.Mission is not { } m) return;
            int people = change ?? g.Personnel;
            var target = m.Lift?.LandingBattle ?? m.BattleId;
            var pair = (m.BattleId, target);
            assigned[pair] = assigned.GetValueOrDefault(pair) + people;
            foreach (var total in commitments.Values) total.Change(m.BattleId, target, people);
            if (m.Lift?.Returning == true) return;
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
