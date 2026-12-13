using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TradeImpactAccounting(Scenario scenario, SecurityDefinition definition)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly TradeCaseDefinition[] _cases = [.. (definition.TradeCases ?? [])
        .Where(item => item.Panel?.RestrictionId is not null)];

    public SecurityState Close(SecurityState security, WorldState opening, DateOnly month, bool harvestShortfallEnabled,
        FoodMarket market, FoodMarketState actual, EnergySanctions sanctions,
        CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? aid,
        IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments,
        IReadOnlyDictionary<string, long>? presence = null)
    {
        if (security.Sanctions is not { IsEmpty: false } records) return security;
        var definition = scenario.FoodMarket!;
        var impacts = new List<TradeImpact>();
        foreach (var item in _cases)
        {
            var id = item.Panel!.RestrictionId!;
            var restriction = records.FirstOrDefault(row => row.Id == id && row.ImplementedOn is not null);
            if (restriction is null) continue;
            var baseline = actual;
            if (restriction.LastSettledMonth == month && restriction.LastContractUnitsRestricted > 0)
            {
                var capacities = definition.Links.Select(link => link.MonthlyCapacity).ToArray();
                sanctions.Settle(security, month, capacities, out _, SanctionInstrument.Staples, excluding: id);
                baseline = market.Close(opening, month, harvestShortfallEnabled, terminals, aid, capacities,
                    recordTerminals: false, harvestAdjustments: harvestAdjustments, populationChanges: presence).Market;
            }

            var actualFlows = actual.Flows.Where(MatchesBilateralRoute).ToArray();
            var baselineFlows = baseline.Flows.Where(MatchesBilateralRoute).ToArray();
            var delivered = actualFlows.Sum(flow => flow.Delivered);
            var baselineDelivered = baselineFlows.Sum(flow => flow.Delivered);
            var shortfall = Math.Max(0, baselineDelivered - delivered);
            var foregoneValue = shortfall * definition.ReferencePriceUsd;
            impacts.Add(new(item.Id, month, actualFlows.Sum(flow => flow.Capacity), delivered,
                baselineFlows.Sum(flow => flow.Capacity), baselineDelivered, foregoneValue,
                foregoneValue * item.Panel.ReplacementPremium!.Value));

            bool MatchesBilateralRoute(FoodTradeFlow flow) => _owners[flow.FromRegionId] == item.Respondent &&
                _owners[flow.ToRegionId] == item.Complainant;
        }
        return security with { TradeImpacts = [.. impacts] };
    }
}
