using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class AutonomousWorld
{
    // Keep catalogues intact for explicit historical experiments and isolated scenarios.
    internal static Scenario Open(Scenario input)
    {
        if (input.Id != "world-2000" || input.ReferenceExperiment) return input;
        var free = ScenarioCalibration.Apply(input, "free");
        return free with
        {
            Countries = [.. free.Countries.Select(c => PoliticalOpening.Prepare(c, input.Start))],
            Shock = input.Shock?.Start <= input.Start ? input.Shock : null,
            SeasonalHarvestShortfalls = input.SeasonalHarvestShortfalls?.Where(h => h.Month <= input.Start).ToImmutableArray(),
            HarvestWeather = input.HarvestWeather is { } weather ? weather with
            {
                ObservedHarvests = weather.ObservedHarvests?.Where(h => h.Month <= input.Start).ToImmutableArray()
            } : null,
            // A dated relief commitment made after the opening belongs to
            // the reference run. CrisisRelief still responds to actual needs.
            FoodMarket = free.FoodMarket is { } food ? food with
            {
                MaritimeGrants = [.. food.MaritimeGrants.Where(g => g.FirstMonth <= input.Start)]
            } : null,
            InstitutionalReforms = [],
            History = input.History is { } history ? history with { MonetaryCalendar = null } : null,
            Security = input.Security is { } security ? security with
            {
                VotingBodies = security.VotingBodies?.Select(b => OrganizationPolicy.OpeningSeats(input, b)).ToImmutableArray(),
                MembershipChanges = security.MembershipChanges?.Where(m => m.EffectiveOn <= input.Start ||
                    m.BodyId is not ("WTO" or "IMF" or "IBRD")).ToImmutableArray(),
                Disputes = [.. security.Disputes.Select(d => d with { OpeningPeaceReviewOn = null })],
                EquipmentInventories = security.EquipmentInventories?.Where(e => e.EffectiveOn <= input.Start).ToImmutableArray(),
                EquipmentModelInventories = security.EquipmentModelInventories?.Where(e => e.EffectiveOn <= input.Start).ToImmutableArray(),
                NavalInventories = security.NavalInventories?.Where(e => e.EffectiveOn <= input.Start).ToImmutableArray(),
                PeriodEvidence = security.PeriodEvidence?.Where(e => e.On <= input.Start).ToImmutableArray(),
                TradeCases = security.TradeCases?.Where(c => c.AvailableOn <= input.Start).ToImmutableArray()
            } : null
        };
    }

    // Shared upstream outage across all destinations. Damaged facilities take longer to restore.
    internal static double Availability(int seed, DateOnly month, RegionState source)
    {
        var damage = Math.Clamp(source.Infrastructure?.Power ?? 0, 0, 1);
        var probability = .002 + .035 * damage + .008 * Math.Clamp(1 - source.EnergyCoverage, 0, 1);
        var draw = RandomEventCalendar.Sample(seed, month, "supplier-outage", source.Id);
        if (draw < probability) return .6 + .3 * draw / probability;
        if (damage > .05 && RandomEventCalendar.Sample(seed, month.AddMonths(-1), "supplier-outage", source.Id) < .002)
            return 1 - .2 * damage;
        return 1;
    }
}
