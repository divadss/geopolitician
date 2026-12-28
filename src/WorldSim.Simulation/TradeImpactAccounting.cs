using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TradeImpactAccounting(Scenario scenario, SecurityDefinition definition)
{
    private readonly TradeCaseDefinition[] _cases = [.. (definition.TradeCases ?? [])
        .Where(item => item.Panel?.RestrictionId is not null)];

    public SecurityState Close(SecurityState security, WorldState opening, DateOnly month, bool harvestShortfallEnabled,
        FoodMarket market, FoodMarketState actual, EnergySanctions sanctions,
        CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? aid,
        IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments,
        IReadOnlyDictionary<string, long>? presence = null, int[]? owners = null)
    {
        if (security.Sanctions is not { IsEmpty: false } records) return security;
        var definition = scenario.FoodMarket!;
        var impacts = new List<TradeImpact>();
        foreach (var item in _cases)
        {
            var id = item.Panel!.RestrictionId!;
            var restriction = records.FirstOrDefault(row => row.Id == id && row.ImplementedOn is not null);
            if (restriction is null) continue;
            var selected = sanctions.StapleRoutes(item.Respondent, item.Complainant);
            double capacity = 0, delivered = 0;
            foreach (var index in selected)
            {
                var flow = actual.Flows[index];
                capacity += flow.Capacity;
                delivered += flow.Delivered;
            }
            var baseline = (Capacity: capacity, Delivered: delivered);
            if (restriction.LastSettledMonth == month && restriction.LastContractUnitsRestricted > 0)
            {
                var capacities = definition.Links.Select(link => link.MonthlyCapacity).ToArray();
                sanctions.Settle(security, month, capacities, out _, SanctionInstrument.Staples, excluding: id);
                baseline = market.CompareTrade(opening, month, harvestShortfallEnabled, terminals, aid, capacities,
                    harvestAdjustments, presence, selected, owners);
            }

            var shortfall = Math.Max(0, baseline.Delivered - delivered);
            var foregoneValue = shortfall * definition.ReferencePriceUsd;
            impacts.Add(new(item.Id, month, capacity, delivered,
                baseline.Capacity, baseline.Delivered, foregoneValue,
                foregoneValue * item.Panel.ReplacementPremium!.Value));
        }
        return security with { TradeImpacts = [.. impacts] };
    }
}
