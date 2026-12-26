using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The regional-relations catalog includes ordinary neighbours. Its mere presence
// must not veto an agreement or freeze an outstanding loan.
internal sealed class CooperationClimate
{
    private readonly Dictionary<string, DisputeState> _pairs;
    private readonly HashSet<string> _blocked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DisputeState> _changes = new();
    private ImmutableDictionary<string, BilateralScore> _relations;

    internal CooperationClimate(SecurityDefinition? rules, SecurityState? security, DateOnly date)
    {
        _relations = security?.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        _pairs = BilateralDiplomacy.IndexDisputes(security?.Disputes ?? [],
            (rules?.Disputes ?? []).Where(d => d.Modeled).Select(d => d.Id).ToHashSet());
        _blocked.UnionWith(WarCoalition.HostilePairs(security));
        foreach (var d in security?.Disputes ?? [])
        {
            if (d.SideA == d.SideB || d.DomesticOpposition != null || d.PeaceOn != null) continue;
            if (d.WarSince <= date || d.Politics?.Pressure >= 40)
                _blocked.Add(BilateralDiplomacy.Key(d.SideA, d.SideB));
        }
        foreach (var c in security?.OpinionCrises ?? []) _blocked.Add(BilateralDiplomacy.Key(c.Country, c.Partner));
        var active = (security?.Sanctions ?? []).Where(s => s.ImplementedOn <= date &&
            (s.EndedOn == null || s.EndedOn > date)).Select(s => s.Id).ToHashSet();
        foreach (var rule in (rules?.Sanctions ?? []).Concat((security?.Measures ?? []).Select(m => m.Restriction)))
            if (active.Contains(rule.Id) && date < rule.EndsOn && rule.RestrictedShare > 0)
                _blocked.Add(BilateralDiplomacy.Key(rule.Issuer, rule.Target));
    }

    internal bool Contains(string key) => _blocked.Contains(key);

    internal BilateralScore Score(string a, string b, BilateralRelationship? opening) =>
        BilateralDiplomacy.Score(a, b, opening, _pairs.GetValueOrDefault(BilateralDiplomacy.Key(a, b)), _relations);

    internal void Update(string a, string b, BilateralScore score)
    {
        var key = BilateralDiplomacy.Key(a, b);
        _relations = _relations.SetItem(key, string.CompareOrdinal(a, b) < 0 ? score : new(score.FromSecond, score.FromFirst));
        if (!_pairs.TryGetValue(key, out var d)) return;
        var updated = d.SideA == a ? d with { AttitudeA = score.FromFirst, AttitudeB = score.FromSecond }
            : d with { AttitudeA = score.FromSecond, AttitudeB = score.FromFirst };
        _pairs[key] = _changes[d.Id] = updated;
    }

    internal SecurityState? Apply(SecurityState? security) => security == null ? null : security with
    {
        DiplomaticRelations = _relations.Count > 0 ? _relations : security.DiplomaticRelations,
        Disputes = _changes.Count == 0 ? security.Disputes : [.. security.Disputes.Select(d => _changes.GetValueOrDefault(d.Id, d))]
    };
}
