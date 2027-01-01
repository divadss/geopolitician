using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// All quantities are normalized game pressures. No physical dose, blast radius,
// coordinates, trajectories or individual facilities are inferred.
internal static class NuclearAftermath
{
    internal static NuclearAffairs Register(NuclearAffairs affairs, string region, string country,
        string cause, DateOnly on, double burden)
    {
        var old = affairs.Emergencies.FirstOrDefault(e => e.RegionId == region);
        if (old?.CauseId == cause) return affairs;
        static double Combine(double first, double second) => 1 - (1 - first) * (1 - second);
        var previous = old?.Aftermath;
        var sameSpill = old?.Plant?.On == on;
        var health = sameSpill ? Math.Max(old!.Burden, burden) : Combine(old?.Burden ?? 0, burden);
        var contamination = sameSpill ? Math.Max(previous?.Contamination ?? 0, .8 * burden) :
            Combine(previous?.Contamination ?? 0, .8 * burden);
        var damage = Combine(previous?.Damage ?? 0, burden);
        // The outstanding need for care is a stock. Deaths, evacuation and
        // capital loss are new flows. A second event must not charge the first
        // event's unresolved cases again or carry last month's loss forward.
        var acute = Combine(old?.On == on ? previous?.AcuteBurden ?? 0 : 0, burden);
        var sameMonth = old?.On.Year == on.Year && old.On.Month == on.Month;
        var capital = Combine(sameMonth ? previous?.CapitalLossThisMonth ?? 0 : 0, .20 * burden);
        var peak = Math.Max(health, Math.Max(damage, contamination));
        var local = new RegionalAftermath(contamination, damage, peak, on,
            AcuteBurden: acute, CapitalLossThisMonth: capital);
        var entry = new CivilEmergency(region, country, cause, on, health) { Aftermath = local, Plant = old?.Plant };
        return affairs with
        {
            Emergencies = old == null ? affairs.Emergencies.Add(entry) : affairs.Emergencies.Replace(old, entry)
        };
    }

    // A spill raises outstanding regional needs. It never creates a second
    // blast, a second capital write-off, or a new date for old acute losses.
    internal static NuclearAffairs Spill(NuclearAffairs affairs, string region, string country,
        string cause, DateOnly on, PlantExposure exposure)
    {
        var old = affairs.Emergencies.FirstOrDefault(e => e.RegionId == region);
        var area = old?.Aftermath ?? new RegionalAftermath(0, 0, 0, on);
        if (old?.Plant is { } prior)
            exposure = exposure with
            {
                OriginRegion = prior.Land > exposure.Land ? prior.OriginRegion : exposure.OriginRegion,
                Land = Math.Max(prior.Land, exposure.Land),
                Water = Math.Max(prior.Water, exposure.Water),
                Shelter = Math.Max(prior.Shelter, exposure.Shelter),
                Exclusion = Math.Max(prior.Exclusion, exposure.Exclusion)
            };
        var burden = Math.Max(old?.Burden ?? 0, Math.Max(.01, .4 * exposure.Land));
        var peak = Math.Max(area.InitialBurden, Math.Max(burden, exposure.Land));
        var entry = (old ?? new CivilEmergency(region, country, cause, on, burden)) with
        {
            CountryId = country,
            Burden = burden,
            Plant = exposure,
            Aftermath = area with
            {
                Contamination = Math.Max(area.Contamination, exposure.Land),
                InitialBurden = peak,
                Recovery = 0,
                LastReview = on
            }
        };
        return affairs with
        {
            Emergencies = old == null ? affairs.Emergencies.Add(entry) : affairs.Emergencies.Replace(old, entry)
        };
    }

    internal static CivilEmergency Recover(CivilEmergency emergency, DateOnly month, CountryState? country,
        bool fighting, bool fixedPolicy = false)
    {
        if (emergency.On >= month) return emergency;
        if (emergency.Aftermath is not { } prior)
            return emergency with { Burden = emergency.Burden * .96, LastMonthReliefTreatments = 0 };
        if (prior.LastReview >= month) return emergency;
        var services = country?.Institutions?.HasState == false ? 0 :
            Math.Clamp((country?.Society?.Administration ?? 50) / 100, 0, 1);
        var care = Math.Clamp(emergency.LastMonthReliefTreatments / 40d, 0, 1);
        // Clearance, service repairs and clinical recovery run on different clocks.
        var support = (.4 + .6 * services) * (fighting ? .35 : 1);
        if (fixedPolicy)
        {
            // Fixed scenarios specify the original caseload and service losses.
            // Keep their common recovery path instead of applying a second shock.
            var remainingShare = emergency.Burden * .96;
            return emergency with
            {
                Burden = remainingShare < .01 ? 0 : remainingShare,
                LastMonthReliefTreatments = 0,
                Aftermath = prior with
                {
                    LastReview = month,
                    Recovery = 1 - remainingShare,
                    AcuteBurden = 0,
                    CapitalLossThisMonth = 0,
                    Contamination = prior.Contamination * .96,
                    Damage = prior.Damage * .96
                }
            };
        }
        var contamination = prior.Contamination * (1 - .01 - .018 * support);
        var plant = emergency.Plant;
        if (plant != null)
        {
            // A contained outage creates a temporary shelter need only. Never
            // turn it into months of radiological illness or clear a separate blast.
            if (plant.Land == 0 && plant.Water == 0 && prior.Damage == 0 && prior.Contamination == 0)
                return emergency with
                {
                    Burden = 0,
                    Plant = null,
                    LastMonthReliefTreatments = 0,
                    Aftermath = prior with { LastReview = month, Recovery = 1 }
                };
            var land = plant.Land * (1 - .008 - .012 * support);
            var exclusion = .12 * Math.Max(0, land - .35);
            plant = plant with
            {
                Land = land,
                Water = plant.Water * (1 - .035 - .04 * support),
                Exclusion = exclusion,
                Shelter = exclusion > 0 ?
                    (long)(plant.Shelter * exclusion / Math.Max(.000001, plant.Exclusion)) : 0
            };
            contamination = Math.Max(contamination, land);
        }
        var damage = prior.Damage * (1 - .064 * support);
        var burden = Math.Max(.28 * contamination, emergency.Burden * (1 - .08 * support - .025 * care));
        var remaining = Math.Max(burden, Math.Max(damage, contamination));
        return emergency with
        {
            Burden = remaining < .005 ? 0 : burden,
            Plant = plant,
            LastMonthReliefTreatments = 0,
            Aftermath = new(contamination, damage, prior.InitialBurden, month,
                Math.Clamp(1 - remaining / Math.Max(.001, prior.InitialBurden), 0, 1))
        };
    }

    internal static (double Climate, double Harvest) Climate(NuclearAffairs affairs)
    {
        // A cumulative international disruption takes time to affect the crop year.
        var climate = affairs.ClimateStress * .965;
        var harvest = .82 * affairs.HarvestLoss + .18 * .35 * climate;
        return (climate < .001 ? 0 : climate, harvest < .0005 ? 0 : harvest);
    }

    internal static Dictionary<int, HarvestAdjustment>? Harvest(NuclearAffairs? affairs, int regionCount,
        IReadOnlyDictionary<string, int> indexes, Dictionary<int, HarvestAdjustment>? existing)
    {
        if (affairs == null) return existing;
        var result = existing;
        void Reduce(int index, double loss, string cause)
        {
            if (loss <= 0) return;
            result ??= [];
            var old = result.GetValueOrDefault(index);
            result[index] = new(1 - (1 - old.LostShare) * (1 - loss), old.CauseId ?? cause);
        }
        if (affairs.HarvestLoss > 0)
        {
            var source = affairs.Reports?.LastOrDefault(r => r.Action?.Scope is "International" or "Global")?.EventId;
            if (source != null)
                for (var i = 0; i < regionCount; i++) Reduce(i, affairs.HarvestLoss, source);
        }
        foreach (var emergency in affairs.Emergencies)
            if (emergency.Aftermath is { } area && indexes.TryGetValue(emergency.RegionId, out var index))
                Reduce(index, Math.Min(.85, .65 * area.Contamination + .15 * (emergency.Plant?.Water ?? 0)), emergency.CauseId);
        return result;
    }

    // A disaster affects logistics and fatigue on both sides of a contested
    // area. It never directly grants ground, possession or a political victory.
    internal static SecurityState Disrupt(SecurityState state, string region, double intensity, DateOnly on)
    {
        FieldForce Interrupt(FieldForce side) => side with
        {
            Delivery = side.Delivery * (1 - intensity * .7),
            Fatigue = Math.Min(1, side.Fatigue + .18 * intensity),
            Stress = Math.Min(1, side.Stress + .28 * intensity)
        };
        var forces = state.Defense.ToBuilder();
        var wars = state.Disputes.ToBuilder();
        var affected = new HashSet<string>();
        foreach (var (i, war) in state.Disputes.Index())
        {
            if (war.PeaceOn != null || war.WarSince == null) continue;
            var updated = war.Battles;
            foreach (var battle in war.Battles)
            {
                if (battle.ClosedOn != null || battle.RegionId != region || battle.Line is not { } line) continue;
                affected.Add(war.SideA);
                affected.Add(war.SideB);
                updated = updated.Replace(battle, battle with
                {
                    Line = line with { Left = Interrupt(line.Left), Right = Interrupt(line.Right) }
                });
            }
            if (updated != war.Battles) wars[i] = war with { Battles = updated };
        }
        foreach (var (i, force) in state.Defense.Index())
            if (affected.Contains(force.CountryId) || force.DeploymentSupply?.At(region) != null ||
                force.Composition?.Presence.Any(p => p.RegionId == region) == true)
                forces[i] = StrikeOperations.Disrupt(force, region, on, false, intensity);
        return state with { Defense = forces.MoveToImmutable(), Disputes = wars.MoveToImmutable() };
    }
}
