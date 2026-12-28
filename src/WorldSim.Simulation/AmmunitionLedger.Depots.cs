using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class AmmunitionLedger
{
    // Resolve only settled stocks. Combat has spent its issues, the unused
    // balance is back in each depot and confirmed strike losses are posted.
    internal static SecurityState EvacuateStores(Scenario scenario, SecurityState state,
        ImmutableArray<DepotThreat> threats, DateOnly date, ImmutableArray<DepotReport>.Builder reports,
        MovementDay? day = null)
    {
        if (threats.IsDefaultOrEmpty || scenario.Security is not { } rules) return state;
        ImmutableArray<DefenseState>.Builder? changes = null;
        ImmutableArray<DepotSalvage>.Builder? salvage = null;
        foreach (var threat in threats)
        {
            var i = Index(state, threat.Owner);
            if (i < 0) continue;
            var force = changes?[i] ?? state.Defense[i];
            if (force.Sustainment is not { } book || force.DeploymentSupply is not { } supply ||
                supply.At(threat.RegionId) is not { Warehouse.Stock.Rounds.Tons: > 0 } source) continue;
            if (!threat.Overrun)
            {
                if (Withdraw(scenario, day, supply, source, threat, date, reports) is not { } moved) continue;
                changes ??= state.Defense.ToBuilder();
                changes[i] = force with { DeploymentSupply = moved };
                continue;
            }

            var donor = rules.EquipmentEstimates?.GetValueOrDefault(threat.Owner);
            var depot = source.Warehouse;
            var debited = Debit(book, depot.OnLand, CampaignCapacityModel.Requirements(donor));
            var loss = debited.LostToday;
            if (loss.Tons <= 0) continue;
            var empty = source with
            {
                Warehouse = depot with { Stock = depot.Stock.WithRounds(depot.Embarked), Aboard = depot.Aboard > 0 ? 1 : 0 }
            };
            changes ??= state.Defense.ToBuilder();
            changes[i] = force with
            {
                DeploymentSupply = supply with { Regions = supply.Regions.Replace(source, empty) },
                Sustainment = debited with { LostToday = book.LostToday.Add(loss) }
            };
            var destroyed = loss.Scale(WarProduction.Unit(threat.Readiness));
            var left = loss.Minus(destroyed);
            var recipient = rules.EquipmentEstimates?.GetValueOrDefault(threat.Enemy);
            var compatible = WartimeDiplomacy.Compatibility(donor, recipient, allied: false);
            var pending = left.Scale(compatible);
            var report = threat.Report(date, nuclear: false) with
            { Stage = "Overrun", Destroyed = destroyed, Pending = pending, Abandoned = left.Minus(pending) };
            reports.Add(report);
            if (left.Tons <= 0) continue;
            salvage ??= (state.Salvage ?? []).ToBuilder();
            var inspect = 1 + (int)Math.Ceiling(3 * (1 - compatible) + 2 * (1 - (source.Facility?.Condition ?? 1)));
            salvage.Add(new(report.EventId, date, threat.Owner, threat.RegionId, threat.Enemy,
                pending, report.Abandoned, inspect, threat.Surrendered));
        }

        return changes == null ? state : state with
        { Defense = changes.MoveToImmutable(), Salvage = salvage?.ToImmutable() ?? state.Salvage };
    }

    private static int Index(SecurityState state, string owner)
    {
        for (var i = 0; i < state.Defense.Length; i++)
            if (state.Defense[i].CountryId == owner) return i;
        return -1;
    }

    // Only uninterrupted control counts towards inspection. A liberation
    // before clearance can recover the intact stock, never rounds already issued.
    internal static SecurityState Inspect(Scenario scenario, SecurityState state, DateOnly date,
        ImmutableArray<DepotReport>.Builder reports)
    {
        if (state.Salvage is not { Length: > 0 } old) return state;
        var keep = ImmutableArray.CreateBuilder<DepotSalvage>(old.Length);
        ImmutableArray<DefenseState>.Builder? changes = null;
        foreach (var lot in old)
        {
            var age = date.DayNumber - lot.On.DayNumber;
            // After a month only the permanent loss remains in the history.
            if (age > 30) continue;
            if (age <= 0 || lot.CheckedOn >= date)
            {
                keep.Add(lot);
                continue;
            }
            var control = state.Occupations?.FirstOrDefault(o => o.RegionId == lot.RegionId && o.Since <= date &&
                !(o.WithdrawalOn <= date));
            var administration = state.Administration?.FirstOrDefault(a => a.RegionId == lot.RegionId && a.EffectiveOn <= date);
            // The handover concerns this consignment, not civilian government.
            // A later occupation, transfer of power or liberation takes priority.
            var handover = lot.Surrendered && !(administration?.EffectiveOn > lot.On);
            var holder = control?.Controller ?? (handover ? lot.Enemy : administration?.Administrator ??
                scenario.Successions.FirstOrDefault(x => x.Since <= date && x.Regions.Contains(lot.RegionId))?.Id ??
                state.SovereignAt(lot.RegionId, date) ?? ScenarioIndex.For(scenario).Owners.GetValueOrDefault(lot.RegionId) ?? lot.Owner);
            var reclaim = holder == lot.Owner;
            var i = Index(state, holder);
            var next = lot with { CheckedOn = date };
            if (i < 0 || !reclaim && holder != lot.Enemy || control?.Disrupted == true || state.BufferRegions?.Contains(lot.RegionId) == true ||
                state.ContestedControl?.Any(c => c.RegionId == lot.RegionId && c.Since <= date) == true ||
                state.Defense[i].Governance?.CanAuthorize == false)
            {
                keep.Add(next with { HeldDays = 0 });
                continue;
            }
            next = next with { HeldDays = next.HeldDays + 1 };
            if (!reclaim && next.HeldDays < lot.InspectionDays)
            {
                keep.Add(next);
                continue;
            }
            var offered = reclaim ? lot.Pending.Add(lot.Abandoned) : lot.Pending;
            var force = changes?[i] ?? state.Defense[i];
            if (offered.Tons <= 1e-9 || force.Sustainment is not { } book)
            {
                keep.Add(next);
                continue;
            }
            var plan = CampaignCapacityModel.Requirements(scenario.Security?.EquipmentEstimates?.GetValueOrDefault(holder));
            var cargo = new WarStocks(offered.Heavy.Total, offered.SmallArms, offered.Aviation, 0, 0);
            var credit = Receive(book, plan, cargo, offered.Heavy);
            var accepted = National(credit, plan).Minus(National(book, plan)).Limit(offered);
            if (accepted.Tons > 1e-9)
            {
                changes ??= state.Defense.ToBuilder();
                changes[i] = force with { Sustainment = credit };
                var id = FormattableString.Invariant($"{date:yyyyMMdd}/inspection/{lot.Id}");
                reports.Add(new DepotReport(id, date, lot.Owner, lot.RegionId, lot.Enemy)
                {
                    Stage = reclaim ? "Recovered" : "Released",
                    Captured = reclaim ? default : accepted,
                    Recovered = reclaim ? accepted : default
                });
            }
            // Incompatible stock and overflow remain recoverable for a limited
            // period. No extra production or double credit on recapture.
            var stock = offered.Minus(accepted);
            if (reclaim) next = next with { Pending = default, Abandoned = stock };
            else next = next with { Pending = stock };
            if (next.Pending.Tons + next.Abandoned.Tons > 1e-9) keep.Add(next);
        }
        return state with
        {
            Defense = changes?.MoveToImmutable() ?? state.Defense,
            Salvage = keep.Count == 0 ? null : keep.DrainToImmutable()
        };
    }

    internal static SecurityState Retire(Scenario scenario, SecurityState state, DateOnly date,
        ImmutableArray<DepotReport>.Builder reports)
    {
        var next = DepotFacilities.Retire(state, date);
        if (ReferenceEquals(state, next)) return state;
        var forces = next.Defense.ToBuilder();
        foreach (var (index, force) in next.Defense.Index())
        {
            if (ReferenceEquals(force, state.Defense[index]) || force.Sustainment is not { } book) continue;
            var expired = default(AmmunitionLoad);
            foreach (var row in force.DeploymentSupply?.Regions ?? [])
                if (row.Facility is { ExpiredToday.Tons: > 0 } facility && facility.On == date)
                {
                    expired = expired.Add(facility.ExpiredToday);
                    var id = FormattableString.Invariant($"{date:yyyyMMdd}/retired/{force.CountryId}/{row.RegionId}");
                    reports.Add(new DepotReport(id, date, force.CountryId, row.RegionId, "", Destroyed: facility.ExpiredToday)
                    { Stage = "Expired" });
                }
            if (expired.Tons <= 0) continue;
            var plan = CampaignCapacityModel.Requirements(scenario.Security?.EquipmentEstimates?.GetValueOrDefault(force.CountryId));
            var reduced = Debit(book, expired, plan);
            forces[index] = force with { Sustainment = reduced with { LostToday = book.LostToday.Add(reduced.LostToday) } };
        }
        return next with { Defense = forces.MoveToImmutable() };
    }

    private static DeploymentSupply? Withdraw(Scenario scenario, MovementDay? day, DeploymentSupply supply,
        RegionalDeploymentSupply source, DepotThreat threat, DateOnly date, ImmutableArray<DepotReport>.Builder reports)
    {
        if (supply.IssuedOn != date || supply.SpareFreightTons <= 0 || threat.Destinations.IsDefaultOrEmpty ||
            threat.Readiness <= 0 || source.WithdrawUntil > date ||
            supply.Transfers?.Any(t => t.Evacuation && t.From == source.RegionId && t.Departed == date) == true) return null;
        var depot = source.Warehouse!;
        // Retain a day at the current firing rate and never relay today's receipts.
        var opening = depot.Stock.Rounds.Add(depot.Used.Rounds).Minus(depot.Received.Rounds).Minus(depot.Incoming.Rounds);
        var excess = depot.OnLand.Minus(depot.Used.Rounds).Limit(opening);
        if (excess.Tons <= 0) return null;
        var share = Math.Min(threat.Readiness * (1 - threat.Pressure), supply.SpareFreightTons / excess.Tons);
        if (share * excess.Tons < .001 ||
            scenario.Security!.Defense.FirstOrDefault(d => d.CountryId == threat.Owner)?.Logistics is not { } policy)
            return null;
        foreach (var region in threat.Destinations)
        {
            if (source.RegionId == region || supply.At(region) is not { Warehouse: not null } target ||
                target.WithdrawUntil > date || target.Warehouse.Aboard >= 1 || target.Personnel == 0 && target.Depot <= 0) continue;
            var room = DepotTransport.Space(target, supply.Incoming(region));
            var moved = excess.Scale(Math.Min(share, room / excess.Tons));
            if (moved.Tons < .001) continue;
            var sent = depot with
            {
                Stock = depot.Stock.WithRounds(depot.Stock.Rounds.Minus(moved)),
                Aboard = Math.Min(1, depot.Embarked.Tons / Math.Max(1e-12, depot.Stock.Ammunition - moved.Tons)),
                Forwarded = depot.Forwarded.Plus(default(FieldCargo).WithRounds(moved))
            };
            var transfer = DepotTransport.Dispatch(scenario, day, date, threat.Owner, source.RegionId, region, moved, true)
                with
            { AgeDays = source.Facility?.AgeDays ?? 0 };
            reports.Add(threat.Report(date, nuclear: false) with { Stage = "Evacuation", Destination = region, Evacuated = moved });
            return supply with
            {
                Regions = supply.Regions.Replace(source, source with { Warehouse = sent }),
                Transfers = (supply.Transfers ?? []).Add(transfer),
                SpareFreightTons = Math.Max(0, supply.SpareFreightTons - moved.Tons),
                AccruedCost = supply.AccruedCost + moved.Tons / CampaignFreight.StandardLoad *
                    policy.DailyCostMillionsPerThousand / 1_000
            };
        }
        return null;
    }
}
