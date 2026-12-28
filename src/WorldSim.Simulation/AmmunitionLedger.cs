using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// WarStocks includes everything still in a warehouse or in transit. Distribution
// reserves a subset. Only combat expenditure and confirmed losses reduce the total.
internal static partial class AmmunitionLedger
{
    internal static AmmunitionLoad Load(WarStocks stock, HeavyRounds heavy) =>
        new(stock.SmallArms, heavy.Tank, heavy.Tube, heavy.Rocket, stock.Aviation);

    internal static AmmunitionLoad National(WarReadiness book, HeavyRounds plan)
    {
        var heavy = CampaignCapacityModel.Reconcile(book.Capacity?.Magazine ?? default, plan, book.Stock.Shells);
        return Load(book.Stock, heavy);
    }

    internal static AmmunitionLoad Mix(WarReadiness book, HeavyRounds plan)
    {
        var heavy = CampaignCapacityModel.Reconcile(default, plan, book.Target.Shells);
        var target = Load(book.Target, heavy);
        return target.Tons > 0 ? target.Scale(1 / target.Tons) : new(1, 0, 0, 0, 0);
    }

    // The opening load uses the national ground mix. Once a field report is
    // available, pack for the owner's equipment at this front, not the entire
    // coalition. A land column does not carry air stores just because its
    // country has an air force. Only persisted reports may inform the next day.
    internal static AmmunitionLoad FieldMix(AmmunitionLoad pattern, string owner, ImmutableArray<FieldLot>? lots, bool wing)
    {
        var tanks = false;
        var guns = false;
        var rockets = false;
        var observed = false;
        foreach (var lot in lots ?? [])
        {
            if (lot.Country != owner || lot.Assigned <= 0) continue;
            observed = true;
            switch (lot.Role)
            {
                case "MainBattleTanks" or "LightTanks" or "InfantryFightingVehicles": tanks = true; break;
                case "SelfPropelledArtillery" or "TowedArtillery": guns = true; break;
                case "RocketArtillery": rockets = true; break;
                case "AttackHelicopters" or "Bombers" or "Fighters": wing = true; break;
            }
        }
        var local = new AmmunitionLoad(pattern.SmallArms, !observed || tanks ? pattern.Tank : 0,
            !observed || guns ? pattern.Tube : 0, !observed || rockets ? pattern.Rocket : 0, wing ? pattern.Aviation : 0);
        return local.Tons > 0 ? local.Scale(1 / local.Tons) : new(1, 0, 0, 0, 0);
    }

    internal static AmmunitionLoad Reserved(DeploymentSupply? supply)
    {
        var held = default(AmmunitionLoad);
        foreach (var transfer in supply?.Transfers ?? []) held = held.Add(transfer.Rounds);
        foreach (var row in supply?.Regions ?? [])
        {
            if (row.Warehouse is not { } depot) continue;
            held = held.Add(depot.Stock.Rounds);
            foreach (var batch in depot.OnRoute) held = held.Add(batch.Cargo.Rounds);
        }
        return held;
    }

    // At morning distribution, Used is what units could draw. Reconcile
    // against this owner's combat in this region at close. An unused issue
    // stays in the same warehouse. It cannot cover another front or be
    // counted as national production. Fuel, food and parts remain consumed.
    internal static DeploymentSupply? Settle(DeploymentSupply? supply, DateOnly date,
        IReadOnlyDictionary<string, AmmunitionLoad>? expenditure)
    {
        if (supply == null || supply.IssuedOn != date) return supply;
        ImmutableArray<RegionalDeploymentSupply>.Builder? updated = null;
        for (var i = 0; i < supply.Regions.Length; i++)
        {
            var row = supply.Regions[i];
            if (row.Warehouse is not { Used.Rounds.Tons: > 0 } depot) continue;
            var issued = depot.Used.Rounds;
            var spent = issued.Limit(expenditure?.GetValueOrDefault(row.RegionId) ?? default);
            if (spent == issued) continue;
            var retained = depot.Stock.Rounds.Add(issued.Minus(spent));
            updated ??= supply.Regions.ToBuilder();
            updated[i] = row with
            {
                Warehouse = depot with { Stock = depot.Stock.WithRounds(retained), Used = depot.Used.WithRounds(spent) }
            };
        }
        return updated == null ? supply : supply with { Regions = updated.MoveToImmutable() };
    }

    // One proportional ration per category for all depots. Iteration order must
    // not decide which front receives the last day of a scarce kind of ammunition.
    internal static AmmunitionLoad Shares(AmmunitionLoad available, AmmunitionLoad requested)
    {
        static double Ratio(double have, double need) => need > have ? have / need : 1;
        return new(Ratio(available.SmallArms, requested.SmallArms), Ratio(available.Tank, requested.Tank),
            Ratio(available.Tube, requested.Tube), Ratio(available.Rocket, requested.Rocket),
            Ratio(available.Aviation, requested.Aviation));
    }

    // Split legacy combined balances once, at the first supply step. A dispatched
    // cargo then keeps its original mix even if the country's inventory changes.
    internal static DeploymentSupply? Restore(DeploymentSupply? supply, AmmunitionLoad stock)
    {
        if (supply is not { Regions.Length: > 0 }) return supply;
        var typed = default(AmmunitionLoad);
        double untyped = 0;
        void Count(FieldCargo cargo)
        {
            if (cargo.Rounds.Tons > 0) typed = typed.Add(cargo.Rounds);
            else untyped += cargo.Ammunition;
        }
        foreach (var row in supply.Regions)
        {
            if (row.Warehouse is not { } depot) continue;
            Count(depot.Stock);
            foreach (var batch in depot.OnRoute) Count(batch.Cargo);
        }
        foreach (var transfer in supply.Transfers ?? []) stock = stock.Minus(transfer.Rounds);
        var scale = Shares(stock, typed);
        if (untyped == 0 && scale is { SmallArms: 1, Tank: 1, Tube: 1, Rocket: 1, Aviation: 1 }) return supply;
        var spare = stock.Minus(typed);
        var mix = spare.Tons > 0 ? spare.Scale(1 / Math.Max(untyped, spare.Tons)) : default;
        FieldCargo Fit(FieldCargo cargo) => cargo.Ammunition <= 0 ? cargo :
            cargo.WithRounds(cargo.Rounds.Tons > 0 ? cargo.Rounds.Share(scale) : mix.Scale(cargo.Ammunition));
        return supply with
        {
            Regions = [.. supply.Regions.Select(r => r.Warehouse is not { } w ? r : r with
            {
                Warehouse = w with
                {
                    Stock = Fit(w.Stock),
                    OnRoute = [.. w.OnRoute.Select(batch => batch with { Cargo = Fit(batch.Cargo) })]
                }
            })]
        };
    }

    internal static WarReadiness Debit(WarReadiness book, AmmunitionLoad damage, HeavyRounds plan)
    {
        if (damage.Tons == 0) return book.LostToday == default ? book : book with { LostToday = default };
        var total = National(book, plan);
        var loss = damage.Limit(total);
        var balance = total.Minus(loss);
        return book with
        {
            Capacity = (book.Capacity ?? new()) with { Magazine = balance.Heavy },
            Stock = book.Stock with
            {
                Shells = balance.Heavy.Total,
                SmallArms = balance.SmallArms,
                Aviation = balance.Aviation
            },
            LostToday = loss,
            TotalLost = book.TotalLost.Add(loss)
        };
    }

    // The donor can promise only unassigned stocks. The shipment retains
    // its original types until delivery, cancellation or loss.
    internal static (WarReadiness Balance, WarStocks Cargo, HeavyRounds Shells) Pledge(
        WarReadiness book, AmmunitionLoad reserved, HeavyRounds plan, WarStocks wanted)
    {
        var stock = National(book, plan);
        var free = stock.Minus(reserved);
        var shells = free.Heavy.Total <= 0 ? default : free.Heavy.Scale(Math.Min(1, wanted.Shells / free.Heavy.Total));
        var cargo = wanted.Limit(book.Stock) with
        {
            SmallArms = Math.Min(wanted.SmallArms, free.SmallArms),
            Aviation = Math.Min(wanted.Aviation, free.Aviation),
            Shells = shells.Total
        };
        var magazine = stock.Heavy.Add(shells.Scale(-1));
        return (book with
        {
            Stock = book.Stock.Add(cargo.Scale(-1)) with { Shells = magazine.Total },
            Capacity = (book.Capacity ?? new()) with { Magazine = magazine }
        }, cargo, shells);
    }

    internal static WarReadiness Receive(WarReadiness book, HeavyRounds plan, WarStocks cargo, HeavyRounds shells)
    {
        var balance = book.Stock.Add(cargo).Limit(book.Target);
        // Pre-classification missions retain their original aggregate settlement.
        if (shells.Total <= 0) return book with { Stock = balance };
        var prior = National(book, plan).Heavy;
        var space = CampaignCapacityModel.Reconcile(default, plan, book.Target.Shells);
        var accepted = shells.Limit(space.Add(prior.Limit(space).Scale(-1)));
        var magazine = prior.Add(accepted);
        return book with
        {
            Stock = balance with { Shells = magazine.Total },
            Capacity = (book.Capacity ?? new()) with { Magazine = magazine }
        };
    }
}
