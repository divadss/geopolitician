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
            countries[index] = countries[index].PayGrant(grant * quote);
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
            countries[index] = countries[index].PayGrant(grant * quote);
            crises[i] = p with { ReliefUsd = grant };
        }
        // An incident can put a previously peaceful, distant pair on the diplomatic
        // agenda. It goes through the same mandate and deterrence checks as a neighbour.
        foreach (var incident in geo.Incidents.Where(i => i.On == world.Date && i.First != i.Second))
        {
            var a = incident.First;
            var b = incident.Second;
            if (incident.Cause is "Religious minority rights" or "Access to holy sites" &&
                !world.Events.Any(e => e.Type == "community_relief" && e.CountryId == a &&
                    e.PartnerCountryId == b && e.RegionId == incident.Region && e.Date == world.Date) &&
                _countryIndex.TryGetValue(a, out var sponsor) && countries[sponsor] is { Budget.GrantCapacity: > 0, Faith.Law.Protection: >= 50 } donor &&
                _regionIndex.TryGetValue(incident.Region, out var district) && world.Regions[district].Faith != null)
            {
                var aid = Math.Min(.0001 * donor.Budget.GrantCapacity, OutputOf(donor) * .00001);
                var quote = world.Currencies[_countryCurrencies[sponsor]].UnitsPerDollar;
                var scale = Math.Max(1, _regions[district].Population);
                if (aid > 0 && quote > 0)
                {
                    countries[sponsor] = donor.PayGrant(aid);
                    var r = world.Regions[district];
                    var relief = Math.Min(1, 100000 * aid / quote / scale);
                    world = world with
                    {
                        Regions = world.Regions.SetItem(district, r with
                        { Satisfaction = Math.Min(100, r.Satisfaction + relief) }),
                        Events = world.Events.Add(new($"{world.Date:yyyyMM}/community-aid/{a}/{b}/{incident.Region}",
                            "community_relief", world.Date, a, incident.Region, "Pomoc ohrožené komunitě",
                            "Pomoc financuje místní sociální služby.", null, PartnerCountryId: b))
                    };
                }
            }
            if (Pair(_scenario, security, a, b) != null) continue;
            var key = BilateralDiplomacy.Key(a, b);
            var baseline = BilateralDiplomacy.Opening(_scenario.Security, a, b);
            var score = BilateralDiplomacy.Score(a, b, baseline, null, security.DiplomaticRelations);
            var input = new DisputeDefinition("incident-" + key, "Regional relations", a, b,
                "Diplomatic pressure", "Sovereignty", score.FromFirst, score.FromSecond, null, BorderFronts(world, a, b), Modeled: true);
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
