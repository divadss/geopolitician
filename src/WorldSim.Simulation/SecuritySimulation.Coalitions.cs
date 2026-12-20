using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class SecuritySimulation
{
    // A linked local dispute shares the episode and ledger, never the principals' territorial claims.
    private ImmutableArray<DisputeState> RegionalConflicts(ImmutableArray<DisputeState> disputes,
        Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (date.Day != 1 || scenario.Id != "world-2000") return disputes;
        var used = disputes.Where(d => d.WarSince != null && d.PeaceOn == null)
            .SelectMany(d => d.Battles).Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
        var result = disputes.ToBuilder();
        foreach (var (index, war) in disputes.Index())
        {
            if (war.PeaceOn != null || war.DomesticOpposition != null || war.WarSince == null ||
                war.Chronicle is not { Days: >= 3, QuietDays: < 30 } || !war.Members().Any() ||
                OverseasCalendar.IsMaritime(war) || ConflictEvolution.Approved(war.Chronicle)) continue;
            var members = war.Members().ToDictionary(p => p.CountryId, p => p.Ally);
            members[war.SideA] = war.SideA;
            members[war.SideB] = war.SideB;
            var planned = _disputes[war.Id].Fronts.Select(f => f.RegionId).ToHashSet(StringComparer.Ordinal);
            var prior = war.Battles.Where(b => b.LocalParties != null)
                .Select(b => BilateralDiplomacy.Key(b.LocalParties!.SideA, b.LocalParties.SideB)).ToHashSet();
            var episode = war.ActiveWarId ?? war.Id;
            var additions = war.Battles.ToBuilder();
            foreach (var pair in disputes)
            {
                if (pair.Id == war.Id || pair.DomesticOpposition != null || pair.WarSince != null ||
                    !members.TryGetValue(pair.SideA, out var a) || !members.TryGetValue(pair.SideB, out var b) || a == b ||
                    prior.Contains(BilateralDiplomacy.Key(pair.SideA, pair.SideB))) continue;
                var source = _disputes[pair.Id];
                if (!source.Modeled || OverseasCalendar.IsMaritime(pair) || source.Fronts.IsEmpty || !Authorized(pair.SideA) || !Authorized(pair.SideB)) continue;
                var region = source.Fronts[0].RegionId;
                if (used.Contains(region) || planned.Contains(region)) continue;
                var tension = Math.Max(0, -Math.Min(pair.AttitudeA, pair.AttitudeB));
                var chance = Math.Clamp(.06 + tension / 250 + (pair.Politics?.Pressure ?? 0) / 300, .06, .6);
                if (RandomEventCalendar.Sample(scenario.EventSeed, date, "coalition-region", episode + "/" + pair.Id) >= chance) continue;
                var local = a == war.SideA ? new RegionalParties(pair.SideA, pair.SideB) : new(pair.SideB, pair.SideA);
                used.Add(region);
                var id = episode + "-region-" + region;
                additions.Add(new(id, region, _administrators[region], date, 0, 0, 0, 0, [0],
                    MandatedIntensity: BattleIntensity.Low, LocalParties: local));
                events.Add(new(id + "/opening", "crisis_spreads", date, local.SideA, region,
                    "Regional conflict joins the war", war.Name, null, PartnerCountryId: local.SideB));
            }
            if (additions.Count != war.Battles.Length) result[index] = war with { Battles = additions.ToImmutable() };
        }
        return result.ToImmutable();

        bool Authorized(string id) => countries[id].Institutions?.HasState != false && countries[id].GovernmentSupport >= 45 &&
            forces.GetValueOrDefault(id) is { ActivePersonnel: > 0 } force && force.Governance?.CanAuthorize != false;
    }
}
