using WorldSim.Core;

namespace WorldSim.Simulation;

// A settled national account. The same supplies cannot appear as free stock,
// a warehouse balance and a shipment at the same time.
public sealed record AmmunitionBalance(DateOnly On, AmmunitionLoad Stock, AmmunitionLoad Target,
    AmmunitionLoad Stocked, AmmunitionLoad InTransit, AmmunitionLoad Free, AmmunitionLoad Produced,
    AmmunitionLoad Used, AmmunitionLoad LostToday, AmmunitionLoad TotalLost, bool Estimated = false)
{
    public static AmmunitionBalance? Read(SecurityDefinition? rules, DefenseState? force, DateOnly on,
        bool includeEstimate = false)
    {
        if (force == null || force.Sustainment?.On > on) return null;
        // Before the first mobilisation there is no daily ledger. Use its exact
        // opening balance at today's readiness, without mutating the world or
        // starting a production, expenditure or loss series in peacetime.
        var book = force.Sustainment;
        var estimate = book == null;
        if (book == null)
        {
            if (!includeEstimate || rules == null) return null;
            book = WarProduction.Start(force, rules, on) with { On = on };
            if (book.Target.SmallArms + book.Target.Shells + book.Target.Aviation == 0) return null;
        }
        var plan = CampaignCapacityModel.Requirements(rules?.EquipmentEstimates?.GetValueOrDefault(force.CountryId));
        var stock = AmmunitionLedger.National(book, plan);
        var target = AmmunitionLedger.Load(book.Target, CampaignCapacityModel.Reconcile(default, plan, book.Target.Shells));
        var stocked = default(AmmunitionLoad);
        var transit = default(AmmunitionLoad);
        var supply = AmmunitionLedger.Restore(force.DeploymentSupply, stock);
        foreach (var transfer in supply?.Transfers ?? [])
            if (transfer.Departed <= on) transit = transit.Add(transfer.Rounds);
        foreach (var row in supply?.Regions ?? [])
        {
            if (row.Warehouse is not { } depot) continue;
            stocked = stocked.Add(depot.OnLand);
            transit = transit.Add(depot.Embarked);
            foreach (var shipment in depot.OnRoute) transit = transit.Add(shipment.Cargo.Rounds);
        }
        var production = CampaignCapacityModel.Reconcile(book.Capacity?.Produced ?? default, plan, book.Production.Shells);
        var used = CampaignCapacityModel.Reconcile(book.Capacity?.Expended ?? default, plan, book.Used.Shells);
        return new(book.On, stock, target, stocked, transit, stock.Minus(stocked.Add(transit)),
            AmmunitionLedger.Load(book.Production, production), AmmunitionLedger.Load(book.Used, used), book.LostToday,
            book.TotalLost, estimate);
    }
}
