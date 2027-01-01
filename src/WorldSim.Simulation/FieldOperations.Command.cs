using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Equipment, trained reserves and the service system change gradually. A
    // doctrine is chosen for the campaign and survives individual rotations.
    internal static string Doctrine(DefenseState? force, int vehicles, int guns, int aircraft, int troops)
    {
        if (force == null) return "Irregular defence";
        if (aircraft >= 4 && vehicles * 60L >= troops && force.Readiness >= 55) return "Combined arms";
        if (guns >= 3 && guns * 160L >= troops) return "Artillery support";
        if (vehicles >= 8 && vehicles * 40L >= troops) return "Mobile warfare";
        if (force.Reserves > force.ActivePersonnel || force.MobilizedPersonnel > 0) return "Defence in depth";
        return "Light infantry";
    }

    internal static double DoctrineEffect(FieldForce force, double rough, double urban, bool home) =>
        force.Doctrine switch
        {
            "Combined arms" => 4 * Math.Sqrt(force.Air * force.Equipment) * force.Recon,
            "Artillery support" => 3 * force.Ammunition * (1 - .5 * urban),
            "Mobile warfare" => 3 * force.Fuel * (1 - rough) * (1 - urban),
            "Defence in depth" when home => 3 * Unit(1 - force.Engaged / Math.Max(1d, force.Committed)),
            "Light infantry" or "Irregular defence" => 2 * Math.Max(rough, urban) * (1 - force.Fatigue),
            _ => 0
        };

    // Mobile detachments represent a capability within the deployed force.
    // They add no guns, crews or permanent installations to the inventory.
    internal static int MobileDefence(int personnel, int vehicles, int guns, double readiness) =>
        readiness < 30 ? 0 : Math.Min(4, Math.Min(personnel / 1800, (vehicles + 2 * guns) / 75));

    internal static double Electronics(int planes, double readiness, int milestones) =>
        Unit(milestones / 8d + .25 * Unit(planes / 12d) * Unit(readiness / 100));

    internal static (FieldForce A, FieldForce B) Coordinate(FieldForce a, FieldForce b)
    {
        FieldForce Adjust(FieldForce self, FieldForce enemy)
        {
            return self with
            {
                Jamming = self.Jamming * (1 - .2 * enemy.Jamming),
                Recon = Unit(self.Recon * (1 - .35 * enemy.Jamming)),
                Air = Unit(self.Air * (1 - .45 * enemy.AirDefence * Unit(enemy.AirDefenceSystems / 3d) * (1 - self.Jamming)))
            };
        }
        return (Adjust(a, b), Adjust(b, a));
    }

    // Occupation and the capacity to keep fighting are separate tests. A
    // government abroad can continue the war while a willing ally supports it.
    internal static string? Capitulation(double territory, double population, double readiness,
        double support, double exhaustion, bool commandLost, bool abroad, bool backed)
    {
        if (territory < .5 || population < .55 || abroad && backed) return null;
        if (territory >= .95 && population >= .9 && (commandLost || readiness < 15 || exhaustion >= 85))
            return "Unconditional surrender";
        if ((commandLost || readiness < 30) && (support < 25 || exhaustion >= 75))
            return "Negotiated surrender";
        return null;
    }

    internal DisputeState ReviewCommand(DisputeState war, SecurityState state, ConstitutionalState? constitution,
        IReadOnlyDictionary<string, CountryState> countries, IReadOnlyDictionary<string, DefenseState> forces,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (war.PeaceOn != null || war.WarSince == null || war.DomesticOpposition != null ||
            date.DayNumber - war.WarSince.Value.DayNumber < 7) return war;
        var held = (state.Occupations ?? []).Where(o => o.DisputeId == war.Id &&
            o.WarId == (war.ActiveWarId ?? war.Id) && o.CessionOn == null && o.WithdrawalOn == null && o.Controller != o.Sovereign &&
            date.DayNumber - o.Since.DayNumber >= (microstates.Contains(o.Sovereign) ? 7 : 14)).ToLookup(o => o.Sovereign);
        foreach (var id in new[] { war.SideA, war.SideB })
        {
            var limited = microstates.Contains(id);
            if (!limited && date.DayNumber - war.WarSince.Value.DayNumber < 28) continue;
            if (!held.Contains(id) || !forces.TryGetValue(id, out var force) || !countries.TryGetValue(id, out var government))
                continue;
            var occupied = held[id].Select(x => x.RegionId).ToHashSet(StringComparer.Ordinal);
            var landArea = scenario.Countries.Single(c => c.Id == id).Regions;
            if (state.Administration is { Length: > 0 } titles)
            {
                var map = ScenarioIndex.For(scenario);
                var legal = titles.Where(a => a.EffectiveOn <= date && a.Sovereign != null)
                    .ToDictionary(a => a.RegionId, a => a.Sovereign!);
                landArea = [.. landArea.Where(r => legal.GetValueOrDefault(r.Id, id) == id),
                    .. legal.Where(pair => pair.Value == id && map.Owners.GetValueOrDefault(pair.Key) != id &&
                        map.Regions.ContainsKey(pair.Key)).Select(pair => map.Regions[pair.Key])];
            }
            var lost = landArea.Where(r => occupied.Contains(r.Id)).ToArray();
            var area = landArea.Sum(r => (double)r.AreaKm2);
            var territory = area > 0 ? lost.Sum(r => (double)r.AreaKm2) / area : 0;
            var population = lost.Sum(r => (double)r.Population) / Math.Max(1, landArea.Sum(r => (double)r.Population));
            var exile = constitution?.Order?.Governments.FirstOrDefault(g => g.Id == id && g.Status == "In exile")?.Host
                ?? government.Institutions?.Government?.ExileHost;
            var backed = war.Members().Any(p => p.Ally == id &&
                forces.GetValueOrDefault(p.CountryId) is { Readiness: >= 35, ActivePersonnel: > 0 } &&
                countries.GetValueOrDefault(p.CountryId)?.GovernmentSupport >= 30);
            var exhaustion = war.Battles.Where(b => b.LocalParties == null)
                .Select(b => id == war.SideA ? b.ExhaustionA : b.ExhaustionB).DefaultIfEmpty().Max();
            var noRear = (limited || war.Initiator != id && CampaignAims.Active(war)?.Targets != null) &&
                !backed && landArea.Length > 0 && lost.Length == landArea.Length &&
                held[id].All(o => !o.Disrupted) && war.Battles.All(b => b.ClosedOn != null);
            var kind = Capitulation(territory, population, force.Readiness, government.GovernmentSupport, exhaustion,
                noRear || force.Governance?.CanContinue == false || force.ActivePersonnel == 0 ||
                government.Institutions?.HasState == false, exile != null, backed);
            if (kind == null) continue;
            var since = war.Surrender is { } old && old.Country == id && old.Kind == kind ? old.Since : date;
            var accepted = date.DayNumber - since.DayNumber >= (kind == "Negotiated surrender" ? 14 : 7);
            if (since == date || accepted)
                events.Add(new($"{date:yyyyMMdd}/surrender/{war.Id}/{id}", accepted ? "capitulation" : "surrender_talks",
                    date, id, null, accepted ? kind : "Surrender talks", war.Name, null,
                    PartnerCountryId: id == war.SideA ? war.SideB : war.SideA));
            return war with { Surrender = new(id, kind, since, accepted ? date : null, territory, population) };
        }
        return war.Surrender == null ? war : war with { Surrender = null };
    }
}
