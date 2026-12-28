using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

public sealed record LogisticsDepot(string Owner, string RegionId, string Role, string Status, AmmunitionLoad Stock,
    double Capacity, double Condition, double Coverage, int ShortageDays, double Incoming, double Pending,
    double Abandoned, bool Building, double Carried = 0);

public sealed record LogisticsTransfer(string Id, string Owner, string From, string To, DateOnly Departed,
    double Progress, AmmunitionLoad Rounds, int Warheads, string Kind, string Status);

public sealed record LogisticsSituation(IReadOnlyList<LogisticsDepot> Depots, IReadOnlyList<LogisticsTransfer> Transfers)
{
    // One projection per shared world frame. A national account is an aggregate,
    // never a point assigned to the capital. No positions or arrival forecasts.
    internal static LogisticsSituation? Read(SecurityState state, DateOnly on, SecurityDefinition? rules)
    {
        List<LogisticsDepot> depots = [];
        List<LogisticsTransfer> transfers = [];
        var areas = new Dictionary<(string Owner, string Region), int>();
        var danger = new Dictionary<(string Owner, string Region), string>();
        foreach (var war in state.Disputes)
        {
            if (!(war.WarSince <= on) || war.PeaceOn <= on) continue;
            foreach (var battle in war.Battles)
            {
                if (battle.ClosedOn <= on || battle.Line is not { LimitedTheatre: false, Sectors.Length: > 0 } line ||
                    line.On > on || on.DayNumber - line.On.DayNumber > 1) continue;
                var owner = battle.Administrator;
                var left = owner == (battle.LocalParties?.SideA ?? war.SideA);
                var pressure = left ? line.ControlB : line.ControlA;
                var key = (owner, battle.RegionId);
                if (pressure >= .8 || (left ? line.Left : line.Right).Isolation > 0) danger[key] = "CutOff";
                else if (pressure >= .30) danger.TryAdd(key, "Threatened");
            }
        }
        foreach (var held in state.Occupations ?? [])
            if (held.Since <= on && !(held.WithdrawalOn <= on))
                danger[(held.Sovereign, held.RegionId)] = "Occupied";
        foreach (var force in state.Defense)
        {
            var owner = force.CountryId;
            if (state.NuclearAffairs?.Countries.GetValueOrDefault(owner)?.Doctrine?.Inventory is { } inventory &&
                inventory.AsOf <= on && inventory.Transfers is { } trips)
                foreach (var t in trips)
                {
                    if (t.Updated > on || t.Departed > on) continue;
                    transfers.Add(new(t.EventId, owner, t.Origin, t.Destination, t.Departed,
                        Progress(t.RemainingDays, t.DurationDays), default, t.Count, "Evacuation",
                        t.Paused ? "Waiting" : t.Returning ? "Returning" : t.Diverted ? "Diverted" : "Moving"));
                }
            var supply = force.DeploymentSupply;
            if (force.Sustainment == null || force.Sustainment.On > on || supply?.IssuedOn > on) continue;
            if (AmmunitionBalance.Read(rules, force, on) is { } balance && balance.Target.Tons > 0)
            {
                var ratio = Math.Min(1, balance.Stock.Tons / balance.Target.Tons);
                depots.Add(new(owner, "", "National", ratio < .2 ? "Shortage" : "Operational",
                    balance.Free, balance.Target.Tons, 1, ratio, 0, 0, 0, 0, false));
            }
            if (supply == null) continue;
            Dictionary<string, double>? inbound = null;
            foreach (var transfer in supply.Transfers ?? [])
            {
                if (transfer.Updated > on || transfer.Departed > on) continue;
                inbound ??= new(StringComparer.Ordinal);
                inbound[transfer.To] = inbound.GetValueOrDefault(transfer.To) + transfer.Rounds.Tons;
                transfers.Add(new(transfer.Id, owner, transfer.From, transfer.To, transfer.Departed,
                    Progress(transfer.RemainingDays, transfer.DurationDays), transfer.Rounds, 0,
                    transfer.Evacuation ? "Evacuation" : "Supply", transfer.Status));
                var source = (owner, transfer.From);
                if (transfer.Evacuation && danger.GetValueOrDefault(source) is not ("CutOff" or "Occupied"))
                    danger[source] = "Evacuating";
            }
            foreach (var row in supply.Regions)
            {
                if (row.Warehouse is not { } stock || row.Facility?.On > on) continue;
                var region = row.RegionId;
                var site = row.Facility;
                var condition = site?.Condition ?? 1;
                var shortage = site?.ShortageDays ?? row.ConsecutiveShortfallDays;
                var incoming = inbound?.GetValueOrDefault(region) ?? 0;
                foreach (var batch in stock.OnRoute) incoming += batch.Cargo.Rounds.Tons;
                var status = danger.GetValueOrDefault((owner, region));
                if (state.ContestedControl?.Any(c => c.RegionId == region && c.Since <= on) == true) status = "CutOff";
                if (status != "Occupied" && condition < .1) status = "Ruined";
                status ??= row.WithdrawUntil > on ? "CutOff" : shortage > 0 ||
                    row.Personnel > 0 && row.Coverage < .7 ? "Shortage" : "Operational";
                areas[(owner, region)] = depots.Count;
                depots.Add(new(owner, region, site?.Role ?? "Field", status, stock.OnLand,
                    site?.CapacityTons ?? stock.OnLand.Tons, condition, Math.Clamp(row.Coverage, 0, 1),
                    shortage, incoming, 0, 0, site?.Investment > 0, stock.Embarked.Tons));
            }
        }
        // A defeated formation may already have left. Its abandoned material
        // still belongs in the region until it is recovered or written off.
        foreach (var lot in state.Salvage ?? [])
        {
            if (lot.On > on || lot.CheckedOn > on) continue;
            var key = (lot.Owner, lot.RegionId);
            if (!areas.TryGetValue(key, out var index))
            {
                areas[key] = index = depots.Count;
                depots.Add(new(lot.Owner, lot.RegionId, "Field", danger.GetValueOrDefault(key, "CutOff"),
                    default, 0, 0, 0, 0, 0, 0, 0, false));
            }
            var depot = depots[index];
            depots[index] = depot with { Pending = depot.Pending + lot.Pending.Tons, Abandoned = depot.Abandoned + lot.Abandoned.Tons };
        }
        return depots.Count == 0 && transfers.Count == 0 ? null : new(depots, transfers);
    }

    private static double Progress(int remaining, int duration) =>
        Math.Clamp(1 - remaining / (double)Math.Max(1, duration), 0, 1);
}
