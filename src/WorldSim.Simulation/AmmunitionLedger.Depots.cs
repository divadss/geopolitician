using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class AmmunitionLedger
{
    // Resolve only settled stocks. Combat has spent its issues, the unused
    // balance is back in each depot and confirmed strike losses are posted.
    internal static SecurityState EvacuateStores(Scenario scenario, SecurityState state,
        ImmutableArray<DepotThreat> threats, DateOnly date, ImmutableArray<DepotReport>.Builder reports)
    {
        if (threats.IsDefaultOrEmpty || scenario.Security is not { } rules) return state;
        var index = state.Defense.Index().ToDictionary(pair => pair.Item.CountryId, pair => pair.Index, StringComparer.Ordinal);
        ImmutableArray<DefenseState>.Builder? changes = null;
        var start = reports.Count;
        foreach (var threat in threats)
        {
            if (!index.TryGetValue(threat.Owner, out var i)) continue;
            var force = changes?[i] ?? state.Defense[i];
            if (force.Sustainment is not { } book || force.DeploymentSupply is not { } supply ||
                supply.At(threat.RegionId) is not { Warehouse.Stock.Rounds.Tons: > 0 } source) continue;
            if (!threat.Overrun)
            {
                if (Withdraw(rules, supply, source, threat, date, reports) is not { } moved) continue;
                changes ??= state.Defense.ToBuilder();
                changes[i] = force with { DeploymentSupply = moved };
                continue;
            }

            var plan = CampaignCapacityModel.Requirements(rules.EquipmentEstimates?.GetValueOrDefault(threat.Owner));
            var depot = source.Warehouse;
            var debited = Debit(book, depot.Stock.Rounds, plan);
            var loss = debited.LostToday;
            if (loss.Tons <= 0) continue;
            var empty = source with { Warehouse = depot with { Stock = depot.Stock.WithRounds(default) } };
            changes ??= state.Defense.ToBuilder();
            changes[i] = force with
            {
                DeploymentSupply = supply with { Regions = supply.Regions.Replace(source, empty) },
                Sustainment = debited with { LostToday = book.LostToday.Add(loss) }
            };
            var destroyed = loss.Scale(WarProduction.Unit(threat.Readiness));
            reports.Add(threat.Report(date, nuclear: false) with { Destroyed = destroyed, Abandoned = loss.Minus(destroyed) });
        }

        if (changes == null) return state;
        // All losses precede all recoveries, including reciprocal advances on
        // the same day. Only usable rounds fitting the winner's magazine count.
        for (var j = start; j < reports.Count; j++)
        {
            var report = reports[j];
            if (report.Abandoned.Tons <= 0 || !index.TryGetValue(report.Enemy, out var i) ||
                changes[i].Sustainment is not { } book) continue;
            var recipient = rules.EquipmentEstimates?.GetValueOrDefault(report.Enemy);
            var plan = CampaignCapacityModel.Requirements(recipient);
            var donor = rules.EquipmentEstimates?.GetValueOrDefault(report.Owner);
            var usable = report.Abandoned.Scale(WartimeDiplomacy.Compatibility(donor, recipient, allied: false));
            var cargo = new WarStocks(usable.Heavy.Total, usable.SmallArms, usable.Aviation, 0, 0);
            var next = Receive(book, plan, cargo, usable.Heavy);
            var accepted = National(next, plan).Minus(National(book, plan)).Limit(usable);
            if (accepted.Tons <= 0) continue;
            changes[i] = changes[i] with { Sustainment = next };
            reports[j] = report with { Captured = accepted, Abandoned = report.Abandoned.Minus(accepted) };
        }
        return state with { Defense = changes.MoveToImmutable() };
    }

    private static DeploymentSupply? Withdraw(SecurityDefinition rules, DeploymentSupply supply,
        RegionalDeploymentSupply source, DepotThreat threat, DateOnly date, ImmutableArray<DepotReport>.Builder reports)
    {
        if (supply.IssuedOn != date || supply.SpareFreightTons <= 0 || threat.Destinations.IsDefaultOrEmpty ||
            threat.Readiness <= 0 || source.WithdrawUntil > date) return null;
        var depot = source.Warehouse!;
        // Retain a day at the current firing rate and never relay today's receipts.
        var opening = depot.Stock.Rounds.Add(depot.Used.Rounds).Minus(depot.Received.Rounds).Minus(depot.Incoming.Rounds);
        var excess = depot.Stock.Rounds.Minus(depot.Used.Rounds).Limit(opening);
        if (excess.Tons <= 0) return null;
        var share = Math.Min(threat.Readiness * (1 - threat.Pressure), supply.SpareFreightTons / excess.Tons);
        var moved = excess.Scale(share);
        if (moved.Tons < .001 || rules.Defense.FirstOrDefault(d => d.CountryId == threat.Owner)?.Logistics is not { } policy)
            return null;
        foreach (var region in threat.Destinations)
        {
            if (source.RegionId == region || supply.At(region) is not { Warehouse: { } rear } target ||
                target.WithdrawUntil > date || target.Personnel == 0 && target.Depot <= 0) continue;
            var cargo = default(FieldCargo).WithRounds(moved);
            var sent = depot with
            {
                Stock = depot.Stock.WithRounds(depot.Stock.Rounds.Minus(moved)),
                Forwarded = depot.Forwarded.Plus(cargo)
            };
            var received = rear with { Stock = rear.Stock.Plus(cargo), Received = rear.Received.Plus(cargo) };
            reports.Add(threat.Report(date, nuclear: false) with { Destination = region, Evacuated = moved });
            return supply with
            {
                Regions = supply.Regions.Replace(source, source with { Warehouse = sent })
                    .Replace(target, target with { Warehouse = received }),
                SpareFreightTons = Math.Max(0, supply.SpareFreightTons - moved.Tons),
                AccruedCost = supply.AccruedCost + moved.Tons / CampaignFreight.StandardLoad *
                    policy.DailyCostMillionsPerThousand / 1_000
            };
        }
        return null;
    }
}
