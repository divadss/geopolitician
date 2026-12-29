using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FoodAidAllocation(double Received, double Sent, double ReceivedValueUsd, double SentValueUsd,
    double TransitChangeUsd = 0);

internal sealed class HumanitarianAid(Scenario scenario, SecurityDefinition definition)
{
    private const double DefaultUnitValueUsd = 0.02;
    private readonly Dictionary<string, int> _regions = scenario.Countries.SelectMany(item => item.Regions)
        .Select((item, index) => (item.Id, index)).ToDictionary(item => item.Id, item => item.index, StringComparer.Ordinal);
    private readonly ILookup<string, StapleRegion> _staples = (scenario.FoodMarket?.Regions ?? []).ToLookup(item => item.RegionId);
    private readonly Dictionary<string, string> _countries = scenario.Countries.SelectMany(country => country.Regions
        .Select(region => (region.Id, country.Id))).ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);
    private readonly Dictionary<string, FoodAidOffer> _offers = (definition.FoodAid ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);

    public SecurityState Pledge(SecurityState security, DateOnly date, ImmutableArray<WorldEvent>.Builder? events = null)
    {
        var offers = security.FoodAid ?? [];
        var active = security.Disputes.Where(item => item.WarSince <= date && item.PeaceOn is null &&
            item.Battles.Any(battle => battle.ClosedOn is null && battle.CeasefireUntil is null && !battle.Suspended))
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var recorded = offers.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var offer in _offers.Values.Where(item => item.ActiveDisputeId is { } dispute
            ? active.Contains(dispute) && item.PledgedOn <= date && date <= item.FinalDeliveryMonth && !recorded.Contains(item.Id)
            : item.PledgedOn == date).OrderBy(item => item.Id, StringComparer.Ordinal))
        {
            if (offer.ProposalId is { } requirement &&
                security.InternationalDecisions?.Any(item => item.ProposalId == requirement && item.Adopted) != true) continue;
            offers = offers.Add(new(offer.Id, date, []));
            if (events is not null)
                Publish(offer, date, "aid_pledged", "Food aid pledged", FormattableString.Invariant($"{offer.PledgedUnits:N2} food units pledged; {offer.Purpose}"), events);
        }
        return security with { FoodAid = offers };
    }

    public double RecipientTrust(SecurityState security, DateOnly date, string recipient, string donor) =>
        (security.FoodAid ?? []).Where(program => _countries[_offers[program.Id].FromRegion] == donor &&
            _countries[_offers[program.Id].ToRegion] == recipient)
            .Sum(program => program.RecipientTrustOn(date, _offers[program.Id].PledgedUnits));

    public (SecurityState State, FoodAidAllocation[]? Regions) Deliver(WorldState world, SecurityState security, DateOnly month,
        DateOnly reportDate, ImmutableArray<WorldEvent>.Builder events)
    {
        if (security.FoodAid is not { IsEmpty: false } programs) return (security, null);
        var allocations = new FoodAidAllocation[world.Regions.Length];
        var governments = world.Countries.Where(country => country.Institutions?.HasState != false)
            .Select(country => country.Id).ToHashSet(StringComparer.Ordinal);
        var updated = programs.Select(program =>
        {
            var offer = _offers[program.Id];
            if (month < offer.FirstDeliveryMonth || month > offer.FinalDeliveryMonth || !offer.RecipientConsent ||
                !governments.Contains(_countries[offer.FromRegion]) || !governments.Contains(_countries[offer.ToRegion]))
                return program;
            var from = _regions[offer.FromRegion];
            var to = _regions[offer.ToRegion];
            var donorDemand = _staples[offer.FromRegion].FirstOrDefault()?.MonthlyDemand ?? 1;
            var available = Math.Max(0, world.Regions[from].FoodStock - donorDemand - allocations[from].Sent);
            var amount = Math.Min(offer.PledgedUnits - program.Delivered, Math.Min(available, offer.MonthlyCapacity));
            if (amount <= CapacityAllocator.QuantityTolerance) return program;
            var value = amount * (offer.UnitValueUsd ?? scenario.FoodMarket?.ReferencePriceUsd ?? DefaultUnitValueUsd);
            allocations[from] = allocations[from] with
            {
                Sent = allocations[from].Sent + amount,
                SentValueUsd = allocations[from].SentValueUsd + value
            };
            allocations[to] = allocations[to] with
            {
                Received = allocations[to].Received + amount,
                ReceivedValueUsd = allocations[to].ReceivedValueUsd + value
            };
            Publish(offer, reportDate, "aid_delivered", "Food aid delivered", FormattableString.Invariant($"{amount:N2} food units received; {offer.Purpose}"),
                events, program.PledgedOn);
            return program with { Deliveries = program.Deliveries.Add(new(month, reportDate, amount)) };
        }).ToImmutableArray();
        return (security with { FoodAid = updated }, allocations);
    }

    private void Publish(FoodAidOffer offer, DateOnly date, string type, string title, string reason,
        ImmutableArray<WorldEvent>.Builder events, DateOnly? pledgedOn = null) => events.Add(new(
        FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{offer.Id}"), type, date, _countries[offer.ToRegion], offer.ToRegion, title, reason,
        pledgedOn is { } pledged && pledged != scenario.Start
            ? FormattableString.Invariant($"{pledged:yyyy-MM-dd}-aid_pledged-{offer.Id}") : null));
}
