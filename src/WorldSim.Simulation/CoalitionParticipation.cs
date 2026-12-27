using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct ParticipationRequest(string BattleId, string RegionId, string CountryId, ConflictSide Side,
    double Commitment, double Morale, double? Readiness = null, string? ActorName = null);

internal static class ParticipationCalendar
{
    public static BattleState UpdateRoster(BattleState battle, FrontDefinition front, IReadOnlyDictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder? events, IReadOnlyDictionary<string, DefenseState>? defense = null,
        bool existingAtOpening = false)
    {
        var definitions = front.Coalition ?? [];
        if (definitions.IsEmpty && battle.Coalition is not { Length: > 0 }) return battle;
        var eligible = definitions.Where(item => item.From <= date && (item.Until is null || item.Until > date) &&
            countries[item.CountryId].Institutions?.HasState != false &&
            defense?.GetValueOrDefault(item.CountryId)?.Governance?.CanContinue != false)
            .ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var roster = battle.Coalition ?? [];
        ImmutableArray<CoalitionParticipation>.Builder? changes = null;
        for (var index = 0; index < roster.Length; index++)
        {
            var membership = roster[index];
            if (membership.LeftOn is not null) continue;
            if (eligible.TryGetValue(membership.CountryId, out var mandate) && membership.MandatedFrom == mandate.From)
            {
                eligible.Remove(membership.CountryId);
                continue;
            }
            (changes ??= roster.ToBuilder())[index] = membership with { LeftOn = date };
            Report(membership.CountryId, "coalition_left", "Coalition participant withdraws", "Its regional mandate ended.");
        }
        foreach (var member in eligible.Values)
        {
            if (!existingAtOpening && defense?.GetValueOrDefault(member.CountryId)?.Governance?.CanAuthorize == false) continue;
            (changes ??= roster.ToBuilder()).Add(new(member.CountryId, member.Side, date, null, member.Reason, member.From));
            Report(member.CountryId, "coalition_joined", "Coalition participant enters", member.Reason);
        }
        if (changes == null && battle.Coalition != null) return battle;
        return battle with { Coalition = changes?.DrainToImmutable() ?? roster };

        void Report(string country, string type, string title, string reason) => events?.Add(new(
            FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{battle.Id}-{country}"), type, date, country,
            battle.RegionId, title, reason, null));
    }

    // Two principals and at most one entry per mandate, before filtering.
    internal static int RequestCapacity(FrontDefinition front) => 2 + (front.Coalition?.Length ?? 0);

    public static IEnumerable<ParticipationRequest> Requests(DisputeState dispute, BattleState battle, FrontDefinition front, DateOnly date)
    {
        yield return new(battle.Id, battle.RegionId, battle.LocalParties?.SideA ?? dispute.SideA, ConflictSide.A, front.ParticipationA, battle.MoraleA ?? 50);
        var opposition = dispute.DomesticOpposition;
        yield return new(battle.Id, battle.RegionId, opposition?.Id ?? battle.LocalParties?.SideB ?? dispute.SideB, ConflictSide.B, front.ParticipationB,
            battle.MoraleB ?? 50, opposition?.Readiness, opposition?.Name);
        if (front.Coalition is not { Length: > 0 } mandates || battle.Coalition is not { Length: > 0 } roster) yield break;
        // Check a roster once per battle. Iterate the mandates, not the set,
        // to retain their order even after withdrawals and later returns.
        var present = new HashSet<string>(roster.Length);
        foreach (var item in roster)
            if (item.JoinedOn <= date && item.LeftOn == null) present.Add(item.CountryId);
        foreach (var member in mandates)
        {
            if (member.From <= date && (member.Until is null || member.Until > date) &&
                present.Contains(member.CountryId))
                yield return new(battle.Id, battle.RegionId, member.CountryId, member.Side, member.Commitment, member.Morale);
        }
    }

    public static ILookup<string, BattleParticipation> Allocate(IEnumerable<ParticipationRequest> requests,
        IReadOnlyDictionary<string, DefenseState> defense, bool landOnly = false)
    {
        // Consume front orders once, in plan order. A national roster is shared by
        // all of its fronts, including different wars in the same region.
        var orders = new Dictionary<string, NationalOrders>(StringComparer.Ordinal);
        foreach (var item in requests)
        {
            if (!(item.Commitment > 0)) continue;
            if (!orders.TryGetValue(item.CountryId, out var country))
            {
                var force = defense.GetValueOrDefault(item.CountryId);
                if (force?.ActivePersonnel == 0) continue;
                orders.Add(item.CountryId, country = new(force, landOnly));
            }
            country.Add(item);
        }
        return orders.Values.SelectMany(country => country.Entries())
            .ToLookup(row => row.Battle, row => row.Entry, StringComparer.Ordinal);
    }

    private sealed class NationalOrders
    {
        private readonly DefenseState? force;
        private readonly bool landOnly;
        private readonly int? strength;
        private readonly Dictionary<string, double> ready = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<ArmyFormation>> assigned = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<ParticipationRequest>?> regions = new(StringComparer.Ordinal);

        internal NationalOrders(DefenseState? force, bool landOnly)
        {
            this.force = force;
            this.landOnly = landOnly;
            if (force?.Composition is not { } composition || force.ActivePersonnel is null) return;
            strength = force.ActivePersonnel;
            foreach (var group in ArmyFormations.For(composition))
            {
                if (group.Movement != null || landOnly && group.Branch != MilitaryBranch.Land) continue;
                if (group.Mission is not { } mission)
                {
                    ready[group.RegionId] = ready.GetValueOrDefault(group.RegionId) + Personnel(group);
                    continue;
                }
                if (mission.Lift != null && mission.Lift is not { Arrived: true, LandingBattle: not null }) continue;
                var battle = mission.Lift?.LandingBattle ?? mission.BattleId;
                if (!assigned.TryGetValue(battle, out var units)) assigned.Add(battle, units = new(1));
                units.Add(group);
            }
        }

        // In the field model fatigue and deliveries affect combat after the head count.
        private double Personnel(ArmyFormation group) => landOnly
            ? group.Personnel : DeploymentLogistics.EffectivePersonnel(group, force);

        internal void Add(ParticipationRequest item)
        {
            if (strength != null && !ready.ContainsKey(item.RegionId) && !assigned.ContainsKey(item.BattleId))
            {
                // A later order here may have its own detachment. Keep the region's
                // original place in the national sum without storing empty orders.
                regions.TryAdd(item.RegionId, null);
                return;
            }
            if (!regions.TryGetValue(item.RegionId, out var requests) || requests == null)
                regions[item.RegionId] = requests = new(1);
            requests.Add(item);
        }

        internal IEnumerable<(string Battle, BattleParticipation Entry)> Entries()
        {
            double total = 0;
            foreach (var (region, requests) in regions)
            {
                if (requests == null) continue;
                var available = ready.GetValueOrDefault(region);
                var requested = available == 0 ? 1 : requests.Sum(item => item.Commitment);
                for (var i = 0; i < requests.Count; i++)
                {
                    var item = requests[i];
                    if (strength is { } count)
                    {
                        double deployed = 0;
                        if (assigned.TryGetValue(item.BattleId, out var units))
                            foreach (var group in units)
                                if (!landOnly || DeploymentLogistics.PresentAt(group, item.BattleId, region))
                                    deployed += Personnel(group);
                        var people = Math.Min(item.Commitment * count, deployed + available * item.Commitment / requested);
                        requests[i] = item = item with { Commitment = people / count };
                    }
                    if (item.Commitment > 0) total += item.Commitment;
                }
            }
            total = Math.Max(1, total);
            foreach (var requests in regions.Values)
            {
                if (requests == null) continue;
                foreach (var item in requests)
                {
                    if (!(item.Commitment > 0)) continue;
                    var share = item.Commitment / total;
                    int? people = strength is { } count ? (int)Math.Floor(share * count + 1e-8) : null;
                    if (people == 0) continue;
                    yield return (item.BattleId, new(item.CountryId, item.Side, share,
                        item.Readiness ?? (force?.Readiness ?? 50) * CampaignEconomy.Effectiveness(force?.Stores),
                        force?.Service is { } service ? (item.Morale + service.Morale) / 2 : item.Morale, item.ActorName, people));
                }
            }
        }
    }
}
