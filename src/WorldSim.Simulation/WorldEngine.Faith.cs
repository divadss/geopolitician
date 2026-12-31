using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static double PointsOfFaith(double x) => Math.Clamp(x, 0, 100);

    private static FaithLaw OpeningLaw(CountryState c, FaithDistrict local)
    {
        var axes = c.Institutions?.Practice.Axes;
        var freedom = axes?.CivilLiberties ?? 50;
        var secular = axes?.Secularity ?? 50;
        var group = Beliefs.Largest(local.Shares, true);
        var established = FaithPopulation.Established(c.Id) ?? (c.Institutions?.Government?.Authority == "Theocracy" &&
            group < Beliefs.None ? Beliefs.Names[group] : null);
        return new(established,
            (int)Math.Round(freedom), (int)Math.Round(.65 * freedom + .35 * secular),
            (int)Math.Clamp(Math.Round(.6 * (100 - secular) + .4 * local.Practice + (established == null ? -10 : 10)), 0, 100),
            (int)Math.Round((100 - secular) * .3 + (established == null ? 0 : 12)));
    }

    private WorldState RestoreFaith(WorldState world)
    {
        if (_scenario.Id != "world-2000" || world.Regions[0].Faith != null && world.Countries.All(c => c.Faith != null)) return world;
        var districts = world.Regions.ToBuilder();
        for (var i = 0; i < world.Countries.Length; i++)
        {
            var id = world.Countries[i].Id;
            while (world.Constitution?.States.FirstOrDefault(x => x.Id == id) is { } split) id = split.Parent;
            FaithPopulation.Seed(_scenario.Countries[i], districts, _regionIndex, world.Countries[i].Institutions?.Practice.Axes, id);
        }
        return CloseFaith(world with { Regions = districts.MoveToImmutable() }, false);
    }

    private WorldState CloseFaith(WorldState world, bool advance)
    {
        var date = world.Date;
        var districts = world.Regions.ToBuilder();
        var countries = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var local = districts.Select(r => r.Faith!).ToArray();
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var population = Array.ConvertAll(_regions, r => Math.Max(0, r.Population + presence.GetValueOrDefault(r.Id)));
        var assigned = AccountingRegions(world.Security);
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, assigned);
        var laws = new FaithLaw[countries.Count];
        var refugees = new long[countries.Count];
        for (var i = 0; i < countries.Count; i++)
        {
            var indices = assigned?[i] ?? _countryRegions[i].RegionIndexes;
            laws[i] = countries[i].Faith?.Law ??
                OpeningLaw(countries[i], local[indices.Length == 0 ? 0 : indices.MaxBy(j => population[j])]);
        }
        if (advance) FaithPopulation.Transfer(_regionIndex, local, population, laws, owners, world, refugees);
        for (var i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            var prior = c.Faith;
            var axes = c.Institutions?.Practice.Axes;
            var indices = assigned?[i] ?? _countryRegions[i].RegionIndexes;
            var total = indices.Sum(j => population[j]);
            if (indices.Length == 0 || total == 0) continue;
            var law = laws[i];
            var civil = axes?.CivilLiberties ?? 50;
            // Law survives elections. New constitutions and actual clerical takeovers
            // can change the settlement even without an executive order.
            if (advance && c.Institutions?.Government?.Authority == "Theocracy" && law.Established == null)
            {
                var group = Beliefs.Largest(prior?.Shares ?? local[indices[0]].Shares, true);
                if (group < Beliefs.None) law = law with { Established = Beliefs.Names[group], Reformed = date, Reaction = 12 };
            }
            var established = Beliefs.Official(law.Established);
            var freedom = PointsOfFaith(.46 * law.Freedom + .42 * civil + .12 * law.Protection);
            var openness = .55 * freedom + .25 * law.Protection + .2 * (axes?.SocialProgress ?? 50);
            var tolerance = prior == null ? openness : prior.Tolerance + (advance ? .025 * (openness - prior.Tolerance) : 0);
            var practice = prior?.Practice ?? local[indices[0]].Practice;
            var alignment = law.Established == null ? .4 : Beliefs.Adherents(prior?.Shares ?? local[indices[0]].Shares, law.Established);
            var polarization = PointsOfFaith(.52 * Math.Abs(law.Schools - practice) +
                (established >= 0 ? 40 * (1 - alignment) : 0) + law.Reaction);
            var trust = PointsOfFaith(.34 * tolerance + .3 * practice + .36 * (100 - polarization));
            var relations = prior == null ? trust : prior.Relations + (advance ? .09 * (trust - prior.Relations) : 0);
            // Ring-fenced share of already settled public consumption. No new money or second debit.
            var spend = c.PublicAccounts?.Law.Status == "Shutdown" || c.Institutions?.HasState != true ? 0 :
                Math.Max(0, c.Budget?.PublicConsumption ?? 0);
            var grants = spend * law.Funding * .0002;
            var capacity = Math.Min(1, grants / Math.Max(.000001, OutputOf(c) * .002));
            var services = PointsOfFaith((.44 * practice + 38 * capacity) * (.5 + relations / 200));
            var school = law.Schools * (.5 + .003 * practice + .2 * capacity);
            var youth = (c.Development?.Ages.Children ?? total / 4) / (double)total;
            var shares = new double[Beliefs.Names.Length];
            double exclusion = 0, tension = 0, participation = 0;
            foreach (var j in indices)
            {
                var r = districts[j];
                var d = local[j];
                if (advance && date.Month == 1)
                    d = FaithPopulation.Generation(d, r, axes, school, youth, freedom,
                        .6 * (RandomEventCalendar.Sample(_scenario.EventSeed, date, "faith-cohort", r.Id) - .5));
                var weight = population[j] / (double)total;
                double excluded = 0;
                for (var k = 0; k < shares.Length; k++)
                {
                    shares[k] += d.Shares[k] * weight;
                    excluded += d.Shares[k] * FaithPopulation.Discrimination(k, established, freedom, law.Protection);
                }
                var friction = PointsOfFaith(75 * excluded + .22 * polarization + .12 * (100 - tolerance)
                    + .18 * Math.Max(0, 50 - r.Satisfaction) + law.Reaction);
                var stress = prior == null ? friction : d.Tension + (advance ? .16 * (friction - d.Tension) : 0);
                // A mid-month change of jurisdiction only regroups the inhabitants.
                // Leave district outcomes intact until the next monthly settlement.
                if (advance || prior == null)
                    d = d with { Tension = stress, Exclusion = 100 * excluded, Outreach = services * (.6 + .004 * d.Practice) };
                participation += d.Practice * weight;
                exclusion += d.Exclusion * weight;
                tension += stress * weight;
                var satisfaction = advance ? PointsOfFaith(r.Satisfaction - .006 * Math.Max(0, stress - 35)
                    + .002 * d.Outreach * Math.Clamp(1 - r.HealthCoverage, 0, 1)) : r.Satisfaction;
                districts[j] = r with { Faith = d, Satisfaction = satisfaction };
            }
            var mix = FaithPopulation.Normalize(shares);
            var protest = prior?.Protest;
            var support = c.GovernmentSupport;
            if (advance && c.Institutions?.HasState == true)
            {
                support = PointsOfFaith(support - .012 * law.Reaction);
                if (tension > 36 && (protest == null || date >= protest.Value.AddMonths(6)) &&
                    RandomEventCalendar.Sample(_scenario.EventSeed, date, "religious-rights", c.Id) <
                        (tension - 36) * (.001 + civil * .000036))
                {
                    protest = date;
                    support = PointsOfFaith(support - Math.Min(2, tension / 55));
                    var region = districts[indices.MaxBy(j => districts[j].Faith!.Tension)];
                    events.Add(new($"{date:yyyyMM}/freedom/{c.Id}", "faith_protest", date, c.Id, region.Id,
                        "Protest za svobodu vyznání", "Občané žádají rovné zacházení a ochranu náboženských komunit.", null));
                }
                if (law.Reaction > 0) law = law with { Reaction = law.Reaction < .05 ? 0 : .82 * law.Reaction };
            }
            var history = prior?.History ?? [];
            if (history.Length == 0 || advance && date.Month == 1 && history[^1].Date.Year < date.Year)
                history = history.Add(new(date, mix, participation));
            if (history.Length > 101) history = history.RemoveAt(1);
            countries[i] = c with
            {
                GovernmentSupport = support,
                Faith = new(mix, participation, law, freedom, tolerance, tension, exclusion, polarization,
                    relations, services, school, grants, advance ? refugees[i] : prior?.Refugees ?? 0, history, protest)
            };
        }
        return world with { Countries = countries.MoveToImmutable(), Regions = districts.MoveToImmutable(), Events = events.ToImmutable() };
    }
}
