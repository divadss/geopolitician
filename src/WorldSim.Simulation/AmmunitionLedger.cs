using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// WarStocks includes everything still in a warehouse or in transit. Distribution
// reserves a subset. Only combat expenditure and confirmed losses reduce the total.
internal static class AmmunitionLedger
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

    internal static AmmunitionLoad Reserved(DeploymentSupply? supply) => Distribution(supply, default).Held;

    internal static (AmmunitionLoad Held, AmmunitionLoad Issued) Distribution(DeploymentSupply? supply, DateOnly date)
    {
        var held = default(AmmunitionLoad);
        var issued = default(AmmunitionLoad);
        var today = supply?.IssuedOn == date;
        foreach (var row in supply?.Regions ?? [])
        {
            if (row.Warehouse is not { } depot) continue;
            held = held.Add(depot.Stock.Rounds);
            if (today) issued = issued.Add(depot.Used.Rounds);
            foreach (var batch in depot.OnRoute) held = held.Add(batch.Cargo.Rounds);
        }
        return (held, issued);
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
