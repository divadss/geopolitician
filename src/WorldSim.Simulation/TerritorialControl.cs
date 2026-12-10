using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class TerritorialControl(IReadOnlyDictionary<string, string> openingOwners,
    IReadOnlyDictionary<string, DisputeDefinition> definitions)
{
    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.BattleUpdates.IsDefaultOrEmpty && state.Occupations is not { IsEmpty: false }) return state;
        var newResults = state.Disputes.Where(dispute => dispute.DomesticOpposition is null)
            .SelectMany(dispute => dispute.Battles.Where(battle => battle.ClosedOn == date && Math.Abs(battle.Score) == 100)
                .Select(battle => (Dispute: dispute, Battle: battle))).ToArray();
        if (newResults.Length == 0 && state.Occupations is not { IsEmpty: false }) return state;

        var occupations = (state.Occupations ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var administration = (state.Administration ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        foreach (var (dispute, battle) in newResults)
        {
            var region = battle.RegionId;
            var sovereign = administration.GetValueOrDefault(region)?.Sovereign ?? openingOwners[region];
            var winner = battle.Score > 0 ? dispute.SideA : dispute.SideB;
            if (region == openingOwners[region] || occupations.ContainsKey(region) || winner == sovereign ||
                (sovereign != dispute.SideA && sovereign != dispute.SideB))
                continue;
            var occupation = new RegionalOccupation(region, sovereign, winner, dispute.Id, dispute.ActiveWarId ?? dispute.Id, battle.Id, date);
            occupations.Add(region, occupation);
            Publish(occupation, date, events, "region_occupied", "Region comes under military control",
                "The result changes control of the region. Sovereignty and fiscal authority continue under the previous settlement.");
        }

        var offers = state.TerritorialOffers?.ToBuilder();
        foreach (var occupation in occupations.Values.ToArray())
        {
            var region = occupation.RegionId;
            var current = state.Disputes.First(item => item.Id == occupation.DisputeId);
            var decision = occupation;
            if (decision.CessionOn is null && current.PeaceOn == date &&
                (current.ActiveWarId ?? current.Id) == occupation.WarId)
            {
                var terms = definitions[current.Id].Fronts.Single(front => front.RegionId == region);
                var battle = current.Battles.Single(item => item.Id == occupation.BattleId);
                var defenderIsA = occupation.Sovereign == current.SideA;
                var defenderExhaustion = defenderIsA ? battle.ExhaustionA : battle.ExhaustionB;
                var occupierExhaustion = defenderIsA ? battle.ExhaustionB : battle.ExhaustionA;
                var defenderAttitude = defenderIsA ? current.AttitudeA : current.AttitudeB;
                var negotiated = offers?.LastOrDefault(item => item.BattleId == occupation.BattleId && item.SettledOn is null &&
                    item.Accepted is not false);
                if (negotiated is not null)
                    offers![offers.IndexOf(negotiated)] = negotiated with { SettledOn = date };
                var agreed = negotiated is { Accepted: true } ? negotiated.Term == TerritorialTerm.Cede
                    : terms.AllowCessionInPeace ?? (defenderExhaustion >= 70 &&
                        (defenderAttitude >= -25 || defenderExhaustion - occupierExhaustion >= 20));
                var cause = negotiated is { Accepted: true } ? negotiated.ResponseEventId : null;
                if (!agreed)
                {
                    occupations.Remove(region);
                    Publish(occupation, date, events, "occupation_ended", "Peace restores regional control",
                        "The peace agreement returns control to the sovereign state.", cause);
                    continue;
                }
                var effective = date.Day == 1 || date.Year == 9999 && date.Month == 12 ? date :
                    new DateOnly(date.Year, date.Month, 1).AddMonths(1);
                decision = occupation with { CessionOn = effective };
                occupations[region] = decision;
                Publish(occupation, date, events, "territorial_cession_agreed", "Peace agreement cedes the region",
                    FormattableString.Invariant($"The territorial and fiscal transfer takes effect on {effective:yyyy-MM-dd}."), cause);
            }
            if (decision.CessionOn is not { } cession || cession > date) continue;
            occupations.Remove(region);
            administration[region] = new(region, openingOwners[region], occupation.Controller, occupation.Controller,
                occupation.WarId, date, "Ratified territorial clause of the peace agreement.", occupation.Controller);
            Publish(occupation, date, events, "territorial_cession_effective", "Region transferred under the peace agreement",
                "The new sovereignty and fiscal authority take effect.");
        }
        return state with
        {
            Occupations = [.. occupations.Values],
            Administration = [.. administration.Values],
            TerritorialOffers = offers?.ToImmutable()
        };
    }

    private static void Publish(RegionalOccupation item, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        string type, string title, string explanation, string? cause = null) =>
        events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.BattleId}"), type, date, item.Controller,
            item.RegionId, title, explanation, cause ?? FormattableString.Invariant($"{item.Since:yyyy-MM-dd}-battle_closed-{item.BattleId}")));
}
