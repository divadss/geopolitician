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
        var roster = (battle.Coalition ?? []).ToBuilder();
        for (var index = 0; index < roster.Count; index++)
        {
            var membership = roster[index];
            if (membership.LeftOn is not null) continue;
            if (eligible.TryGetValue(membership.CountryId, out var mandate) && membership.MandatedFrom == mandate.From)
            {
                eligible.Remove(membership.CountryId);
                continue;
            }
            roster[index] = membership with { LeftOn = date };
            Report(membership.CountryId, "coalition_left", "Coalition participant withdraws", "Its regional mandate ended.");
        }
        foreach (var member in eligible.Values)
        {
            if (!existingAtOpening && defense?.GetValueOrDefault(member.CountryId)?.Governance?.CanAuthorize == false) continue;
            roster.Add(new(member.CountryId, member.Side, date, null, member.Reason, member.From));
            Report(member.CountryId, "coalition_joined", "Coalition participant enters", member.Reason);
        }
        return battle with { Coalition = roster.ToImmutable() };

        void Report(string country, string type, string title, string reason) => events?.Add(new(
            FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{battle.Id}-{country}"), type, date, country,
            battle.RegionId, title, reason, null));
    }

    public static IEnumerable<ParticipationRequest> Requests(DisputeState dispute, BattleState battle, FrontDefinition front, DateOnly date)
    {
        yield return new(battle.Id, battle.RegionId, battle.LocalParties?.SideA ?? dispute.SideA, ConflictSide.A, front.ParticipationA, battle.MoraleA ?? 50);
        var opposition = dispute.DomesticOpposition;
        yield return new(battle.Id, battle.RegionId, opposition?.Id ?? battle.LocalParties?.SideB ?? dispute.SideB, ConflictSide.B, front.ParticipationB,
            battle.MoraleB ?? 50, opposition?.Readiness, opposition?.Name);
        foreach (var member in front.Coalition ?? [])
        {
            if (member.From <= date && (member.Until is null || member.Until > date) &&
                battle.Coalition?.Any(item => item.CountryId == member.CountryId && item.JoinedOn <= date && item.LeftOn is null) == true)
                yield return new(battle.Id, battle.RegionId, member.CountryId, member.Side, member.Commitment, member.Morale);
        }
    }

    public static ILookup<string, BattleParticipation> Allocate(IEnumerable<ParticipationRequest> requests,
        IReadOnlyDictionary<string, DefenseState> defense, bool landOnly = false)
    {
        return requests.Where(item => item.Commitment > 0).GroupBy(item => item.CountryId, StringComparer.Ordinal).SelectMany(country =>
        {
            var force = defense.GetValueOrDefault(country.Key);
            if (force?.ActivePersonnel == 0) return Enumerable.Empty<(string Battle, BattleParticipation Entry)>();
            var nationalCount = force?.ActivePersonnel;
            var composition = force?.Composition;
            var roster = composition is null ? [] : ArmyFormations.For(composition);
            var ground = roster.Where(g => !landOnly || g.Branch == MilitaryBranch.Land).ToArray();
            // The field model accounts for fatigue and deliveries after allocating the people present.
            double Personnel(ArmyFormation group) => landOnly ? group.Personnel : DeploymentLogistics.EffectivePersonnel(group, force);
            var stationary = ground.Where(item => item.Movement is null).ToLookup(item => item.RegionId, StringComparer.Ordinal);
            var assigned = ground.Where(item => item.Movement is null && item.Mission is not null &&
                    (item.Mission.Lift == null || item.Mission.Lift is { Arrived: true, LandingBattle: not null }))
                .ToLookup(item => item.Mission!.Lift?.LandingBattle ?? item.Mission!.BattleId, StringComparer.Ordinal);
            var regional = country.GroupBy(item => item.RegionId, StringComparer.Ordinal).SelectMany(group =>
            {
                var ready = stationary[group.Key].Where(item => item.Mission is null)
                    .Sum(Personnel);
                var totalRequested = group.Sum(item => item.Commitment);
                return group.Select(item =>
                {
                    if (composition is null || nationalCount is null) return item;
                    var deployed = assigned[item.BattleId].Where(g => !landOnly || g.Mission?.Lift != null ||
                        g.RegionId == item.RegionId).Sum(Personnel);
                    var people = Math.Min(item.Commitment * nationalCount.Value, deployed + ready * item.Commitment / totalRequested);
                    return item with { Commitment = people / nationalCount.Value };
                });
            }).Where(item => item.Commitment > 0).ToArray();
            var total = Math.Max(1, regional.Sum(item => item.Commitment));
            return regional.Select(item =>
            {
                var share = item.Commitment / total;
                int? people = composition is not null && nationalCount is { } count ? (int)Math.Floor(share * count + 1e-8) : null;
                return (Battle: item.BattleId,
                    Entry: new BattleParticipation(item.CountryId, item.Side, share,
                        item.Readiness ?? (force?.Readiness ?? 50) * CampaignEconomy.Effectiveness(force?.Stores),
                        force?.Service is { } service ? (item.Morale + service.Morale) / 2 : item.Morale, item.ActorName, people));
            }).Where(item => item.Entry.DeployedPersonnel is not 0);
        }).ToLookup(row => row.Battle, row => row.Entry, StringComparer.Ordinal);
    }
}
