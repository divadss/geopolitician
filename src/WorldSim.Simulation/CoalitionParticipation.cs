using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct ParticipationRequest(string BattleId, string RegionId, string CountryId, ConflictSide Side,
    double Commitment, double Morale, double? Readiness = null, string? ActorName = null, int? DeployedPersonnel = null);

internal static class ParticipationCalendar
{
    public static BattleState UpdateRoster(BattleState battle, FrontDefinition front, IReadOnlyDictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder? events, IReadOnlyDictionary<string, DefenseState>? defense = null)
    {
        if (front.Coalition is not { IsEmpty: false } definitions) return battle;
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
            if (defense?.GetValueOrDefault(member.CountryId)?.Governance?.CanAuthorize == false) continue;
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
        yield return new(battle.Id, battle.RegionId, dispute.SideA, ConflictSide.A, front.ParticipationA, battle.MoraleA ?? 50);
        var opposition = dispute.DomesticOpposition;
        yield return new(battle.Id, battle.RegionId, opposition?.Id ?? dispute.SideB, ConflictSide.B, front.ParticipationB,
            battle.MoraleB ?? 50, opposition?.Readiness, opposition?.Name);
        foreach (var member in front.Coalition ?? [])
        {
            if (member.From <= date && (member.Until is null || member.Until > date) &&
                battle.Coalition?.Any(item => item.CountryId == member.CountryId && item.JoinedOn <= date && item.LeftOn is null) == true)
                yield return new(battle.Id, battle.RegionId, member.CountryId, member.Side, member.Commitment, member.Morale);
        }
    }

    public static ILookup<string, BattleParticipation> Allocate(IEnumerable<ParticipationRequest> requests,
        IReadOnlyDictionary<string, DefenseState> defense)
    {
        return requests.Where(item => item.Commitment > 0).GroupBy(item => item.CountryId, StringComparer.Ordinal).SelectMany(country =>
        {
            var force = defense.GetValueOrDefault(country.Key);
            if (force?.ActivePersonnel == 0) return Enumerable.Empty<(string Battle, BattleParticipation Entry)>();
            var groups = country.GroupBy(item => item.RegionId, StringComparer.Ordinal);
            var available = (force?.Composition?.Presence ?? []).ToLookup(item => item.RegionId, StringComparer.Ordinal);
            var formations = force?.Composition?.Formations;
            var regional = groups.SelectMany(group =>
            {
                var presence = available[group.Key].ToArray();
                var local = formations is { } roster
                    ? roster.Where(item => item.RegionId == group.Key && item.Movement is null &&
                        (item.Mission is null || item.Mission.RegionId == group.Key)).Sum(item => DeploymentLogistics.EffectivePersonnel(item, force))
                    : presence.Sum(item => item.Personnel);
                var totalRequested = group.Sum(item => item.Commitment);
                var coverage = force?.DeploymentSupply?.Regions.FirstOrDefault(item => item.RegionId == group.Key)?.Coverage ?? 1;
                return group.Select(item =>
                {
                    var assigned = formations?.Where(formation => formation.Mission?.BattleId == item.BattleId).ToArray();
                    var arrived = assigned?.Where(formation => formation.Movement is null).ToArray();
                    var support = arrived?.Where(formation => formation.RegionId != group.Key)
                        .Sum(formation => DeploymentLogistics.EffectivePersonnel(formation, force)) ?? 0;
                    var ready = assigned is { Length: > 0 } ? arrived!.Sum(formation => formation.Personnel) : (int?)null;
                    var commitment = force?.ActivePersonnel is > 0 && presence.Length > 0
                        ? Math.Min(item.Commitment, (local * item.Commitment / totalRequested + support) / force.ActivePersonnel.Value)
                        : item.Commitment * coverage;
                    return item with { Commitment = commitment, DeployedPersonnel = ready };
                });
            }).Where(item => item.Commitment > 0).ToArray();
            var total = Math.Max(1, regional.Sum(item => item.Commitment));
            return regional.Select(item => (Battle: item.BattleId,
                Entry: new BattleParticipation(item.CountryId, item.Side, item.Commitment / total,
                    item.Readiness ?? force?.Readiness ?? 50, item.Morale, item.ActorName, item.DeployedPersonnel)));
        }).ToLookup(row => row.Battle, row => row.Entry, StringComparer.Ordinal);
    }
}
