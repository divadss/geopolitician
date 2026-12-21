using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal WorldState CloseRegionalIncidents(WorldState world)
    {
        if (world.Security?.Geopolitics is not { } geo || geo.ReviewedOn != world.Date) return world;
        var security = world.Security;
        var countries = world.Countries.ToBuilder();
        var actors = geo.Organizations.ToBuilder();
        for (int i = 0; i < actors.Count; i++)
        {
            var g = actors[i];
            if (g.FundingUsd > 0 || g.Patron is not { } patron || !_countryIndex.TryGetValue(patron, out var index) ||
                countries[index].Budget is not { Cash: > 0 } budget) continue;
            var quote = world.Currencies[_countryCurrencies[index]].UnitsPerDollar;
            var grant = Math.Min(.00005 * budget.GrantCapacity / quote, .002 * g.Strength + .1);
            countries[index] = countries[index] with { Budget = budget.PayGrant(grant * quote) };
            actors[i] = g with { FundingUsd = grant };
        }
        var crises = geo.Protection.ToBuilder();
        for (int i = 0; i < crises.Count; i++)
        {
            var p = crises[i];
            if (p.ReliefUsd > 0 || p.Intervening is not { } donor || !_countryIndex.TryGetValue(donor, out var index) ||
                countries[index].Budget is not { Cash: > 0 } budget) continue;
            var quote = world.Currencies[_countryCurrencies[index]].UnitsPerDollar;
            var grant = Math.Min(.0001 * budget.GrantCapacity / quote, Math.Min(2.5, .002 * p.CivilianDeaths));
            countries[index] = countries[index] with { Budget = budget.PayGrant(grant * quote) };
            crises[i] = p with { ReliefUsd = grant };
        }
        // An incident can put a previously peaceful, distant pair on the diplomatic
        // agenda. It goes through the same mandate and deterrence checks as a neighbour.
        foreach (var incident in geo.Incidents.Where(i => i.On == world.Date && i.First != i.Second))
        {
            var a = incident.First;
            var b = incident.Second;
            if (Pair(_scenario, security, a, b) != null) continue;
            var key = BilateralDiplomacy.Key(a, b);
            var baseline = _scenario.Security!.OpeningRelationships?.TryGetValue(a, out var rows) == true
                ? rows.FirstOrDefault(r => r.PartnerId == b) : null;
            var score = BilateralDiplomacy.Score(a, b, baseline, null, security.DiplomaticRelations);
            var input = new DisputeDefinition("incident-" + key, "Regional relations", a, b,
                "Diplomatic pressure", "Sovereignty", score.FromFirst, score.FromSecond, null, [], Modeled: true);
            var dispute = new DisputeState(input.Id, input.Name, a, b, input.ObjectiveA, input.ObjectiveB,
                score.FromFirst, score.FromSecond, null, null, null, incident.Cause, []);
            security = security with
            {
                AdditionalDisputes = (security.AdditionalDisputes ?? []).Add(input),
                Disputes = security.Disputes.Add(dispute)
            };
        }
        return world with
        {
            Countries = countries.ToImmutable(),
            Security = security with
            { Geopolitics = geo with { Organizations = actors.ToImmutable(), Protection = crises.ToImmutable() } }
        };
    }
}
