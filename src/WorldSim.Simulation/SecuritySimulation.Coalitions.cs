using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class SecuritySimulation
{
    private readonly (string Left, string Right, string From, string To)[] borders = LandBorders(scenario);
    private static (string, string, string, string)[] LandBorders(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing && !l.FleetOnly &&
            owners.ContainsKey(l.From) && owners.ContainsKey(l.To) && owners[l.From] != owners[l.To])
            .SelectMany(l => new[] { (owners[l.From], owners[l.To], l.From, l.To), (owners[l.To], owners[l.From], l.To, l.From) })
            .OrderBy(x => x.Item3, StringComparer.Ordinal).ThenBy(x => x.Item4, StringComparer.Ordinal).ToArray();
    }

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
            if (war.PeaceOn != null || war.Surrender != null || WarStrategyCalendar.Secured(war) ||
                war.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil != null) || WarStrategyCalendar.Paused(war) || war.DomesticOpposition != null || war.WarSince == null ||
                war.Chronicle is not { Days: >= 3, QuietDays: < 30 } || !war.Members().Any() ||
                OverseasCalendar.IsMaritime(war) || ConflictEvolution.Approved(war.Chronicle)) continue;
            var members = war.Members().ToDictionary(p => p.CountryId, p => p.Ally);
            members[war.SideA] = war.SideA;
            members[war.SideB] = war.SideB;
            var planned = _disputes[war.Id].Fronts.Select(f => f.RegionId).ToHashSet(StringComparer.Ordinal);
            var effort = WarEffort.Pressure(war);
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
            // An ally can share a land border with the adversary without an authored territorial dispute.
            if (war.Campaign?.Theatre != null && additions.Count == war.Battles.Length)
            {
                foreach (var (left, right) in borders.Where(x => members.GetValueOrDefault(x.Left) == war.SideA &&
                    members.GetValueOrDefault(x.Right) == war.SideB).Select(x => (x.Left, x.Right)).Distinct())
                {
                    var existing = additions.Count(b => b.LocalParties is { } p && p.SideA == left && p.SideB == right);
                    // A second border segment needs an established, supplied first front.
                    if (existing >= 1 && (existing >= 2 || effort < .6 ||
                        !war.Battles.Any(b => b.LocalParties == new RegionalParties(left, right) &&
                            b.ClosedOn == null && b.CeasefireUntil == null && b.ActiveDays >= 35 &&
                            b.Line is { LimitedTheatre: false, Left.Delivery: >= .5, Right.Delivery: >= .5 })) ||
                        !CanFight(left) || !CanFight(right) || disputes.Any(d => d.Id != war.Id && d.Opposes(left, right))) continue;
                    var host = war.Initiator == war.SideA ? right : left;
                    var region = borders.Where(x => x.Left == left && x.Right == right)
                        .Select(x => host == left ? x.From : x.To)
                        .FirstOrDefault(r => !used.Contains(r) && !planned.Contains(r));
                    if (region == null) continue;
                    var support = Math.Min(countries[left].GovernmentSupport, countries[right].GovernmentSupport);
                    var chance = Math.Clamp(.04 + support / 500 + war.Chronicle.Days / 600d, .06, .38);
                    if (RandomEventCalendar.Sample(scenario.EventSeed, date, "border-spillover", episode + "/" + region) >= chance) continue;
                    var id = episode + "-region-" + region;
                    additions.Add(new(id, region, host, date, 0, 0, 0, 0, [0],
                        MandatedIntensity: BattleIntensity.Low, LocalParties: new(left, right)));
                    events.Add(new(id + "/opening", "crisis_spreads", date, left, region,
                        "Regional conflict joins the war", war.Name, null, PartnerCountryId: right));
                    used.Add(region);
                    if (additions.Count - war.Battles.Length >= (effort >= .6 ? 2 : 1)) break;
                }
            }
            if (additions.Count != war.Battles.Length) result[index] = war with { Battles = additions.ToImmutable() };
        }
        return result.ToImmutable();

        bool Authorized(string id) => countries[id].GovernmentSupport >= 45 && CanFight(id);
        bool CanFight(string id) => countries[id].Institutions?.HasState != false &&
            forces.GetValueOrDefault(id) is { ActivePersonnel: > 0 } force && force.Governance?.CanAuthorize != false;
    }
}
