using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Review completed observations, then publish one common snapshot. No future event schedule.
internal sealed partial class InternationalReview
{
    private readonly Scenario scenario;
    private readonly CalibrationParameters tuning;
    private readonly WorldState world;
    private readonly DateOnly date;
    private readonly InternationalMonth? old;
    private readonly SecurityState security;
    private readonly GeopoliticalState geo;
    private readonly Dictionary<string, ForeignPolicy> policies;
    private readonly Dictionary<string, CountryState> countries;
    private readonly Dictionary<string, DefenseState> forces;
    private readonly Dictionary<string, CrisisExposure> effects = [];
    private readonly Dictionary<string, double> quotes;
    private readonly Dictionary<string, double> population;
    private readonly ImmutableArray<WorldEvent>.Builder events;
    private readonly List<RegionalIncident> incidents;
    private readonly List<Mission> missions = [];
    private readonly HashSet<string> reported = [];
    private readonly Dictionary<string, double> shifts = [];
    private readonly Dictionary<string, string> owners;
    private readonly Dictionary<string, string> hubs;
    private readonly ILookup<string, (string Country, string Region)> borders;
    private readonly IReadOnlySet<string> wars;

    private InternationalReview(Scenario input, WorldState snapshot, CalibrationParameters parameters)
    {
        scenario = input;
        tuning = parameters;
        world = snapshot;
        date = world.Date;
        old = world.International;
        security = world.Security!;
        geo = security.Geopolitics!;
        policies = geo.Policies.ToDictionary(p => p.Country);
        countries = world.Countries.ToDictionary(c => c.Id);
        forces = security.Defense.ToDictionary(f => f.CountryId);
        var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        quotes = scenario.Countries.ToDictionary(c => c.Id, c => rates[c.CurrencyId]);
        population = scenario.Countries.ToDictionary(c => c.Id, c => Math.Max(1, countries[c.Id].Development?.Observation.Population ?? c.Regions.Sum(r => (double)r.Population)));
        events = world.Events.ToBuilder();
        incidents = [.. geo.Incidents];
        owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.Id)))
            .ToDictionary(x => x.Item1, x => x.Item2);
        hubs = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.MaxBy(r => r.Population)!.Id);
        borders = (scenario.Security!.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing)
            .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
            .Where(x => owners[x.Item1] != owners[x.Item2])
            .ToLookup(x => owners[x.Item1], x => (owners[x.Item2], x.Item2));
        wars = WarCoalition.HostilePairs(security);
    }

    internal static WorldState Close(Scenario scenario, WorldState world, CalibrationParameters? parameters = null)
    {
        if (scenario.Id != "world-2000" || world.Date.Day != 1 || world.Date <= scenario.Start ||
            world.International?.Date >= world.Date || world.Security?.Geopolitics is null) return world;
        return new InternationalReview(scenario, world, parameters ?? CalibrationParameters.Default).Review();
    }

    private bool Live(string id) => policies.ContainsKey(id) && countries.GetValueOrDefault(id)?.Institutions?.HasState == true;
    private CrisisExposure Effect(string id) => effects.GetValueOrDefault(id) ?? new();
    private double Draw(string key, string id) => RandomEventCalendar.Sample(scenario.EventSeed, date, key, id);
    private static double Unit(double value) => Math.Clamp(value, 0, 1);
    private static string Key(string a, string b) => BilateralDiplomacy.Key(a, b);
    private bool War(string a, string b) => wars.Contains(Key(a, b));
    private double Opinion(string a, string b) => AccessModel.Affinity(scenario, world, a, b);
    private void News(string type, string id, string title, string detail, string? other = null, string? region = null)
    {
        var key = $"{date:yyyyMMdd}/{type}/{id}/{other}/{region}";
        if (reported.Add(key)) events.Add(new(key, type, date, id, region, title, detail, null, PartnerCountryId: other));
    }

    private void Incident(string a, string b, string region, string reason, double severity)
    {
        if (a == b || incidents.Any(i => i.First == a && i.Second == b && i.Cause == reason && i.On > date.AddMonths(-4))) return;
        incidents.Add(new(a, b, region, reason, date, severity));
    }

    private WorldState Review()
    {
        var pandemic = Health();
        var borders = Migration();
        var rivers = Water();
        var factions = Networks();
        var shipping = Sea(factions);
        var channels = Diplomacy();
        var areas = Payments(channels);
        var chips = Fabrication();
        Finance(areas, channels, chips);
        var state = new InternationalMonth(date, pandemic, factions, [.. missions], channels, areas, rivers, shipping, borders, chips);
        var relations = (security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty).ToBuilder();
        foreach (var channel in channels)
        {
            var (a, b) = string.CompareOrdinal(channel.A, channel.B) <= 0 ? (channel.A, channel.B) : (channel.B, channel.A);
            var key = Key(a, b);
            if (!shifts.TryGetValue(key, out var shift)) continue;
            var baseline = BilateralDiplomacy.Opening(scenario.Security, a, b);
            relations[key] = BilateralDiplomacy.Score(a, b, baseline, null, relations).Shift(shift);
        }
        // Review every counterpart once at accession, including countries without a diplomatic channel.
        foreach (var c in countries.Values)
        {
            if (!Live(c.Id) || c.Politics?.Direction is not { ForeignDistance: > .08, ForeignPower: > .1 } d || d.ForeignSince != date) continue;
            foreach (var other in countries.Values)
            {
                if (other.Id == c.Id || !Live(other.Id)) continue;
                var gap = other.Politics?.Direction is { } partner ? d.ForeignPolicy.Distance(partner.ForeignPolicy)
                    : Math.Abs(d.ForeignPolicy.Liberties - other.Institutions!.Practice.Axes.CivilLiberties);
                var shift = Math.Clamp((20 - gap) * d.ForeignDistance * d.ForeignPower, -12, 8);
                if (Math.Abs(shift) < .5) continue;
                var (a, b) = string.CompareOrdinal(c.Id, other.Id) < 0 ? (c.Id, other.Id) : (other.Id, c.Id);
                var key = Key(a, b);
                var baseline = BilateralDiplomacy.Opening(scenario.Security, a, b);
                relations[key] = BilateralDiplomacy.Score(a, b, baseline, null, relations).Shift(shift);
                shifts[key] = shifts.GetValueOrDefault(key) + shift;
            }
        }
        var vulnerable = new HashSet<string>();
        foreach (var p in world.CivilTransport?.Maritime?.Passages ?? [])
        {
            if (p.Channel is { History.Length: > 1 } route)
                foreach (var e in route.Exposure)
                    if (e.Share >= .6 && e.CargoUsd > 100 && route.History[^1].Loss > .15 &&
                        route.History[^2].Loss <= .15 && vulnerable.Add(e.Country))
                        News("maritime_delay", e.Country, "Concentrated maritime trade",
                            "A disrupted passage carries most of this country's maritime trade.", route.Operator,
                            SeaPassages.Channels.GetValueOrDefault(p.Id)?.Banks[0]);
            if (p.Channel is not { Operator: { } actor } c || !Live(actor) ||
                c.Policy is not ("denyFleet" or "denyPassage" or "minePassage" or "closePassage")) continue;
            // Under a general closure traffic disappears. Include partners with
            // standing diplomatic channels as well as today's affected coasts.
            var former = c.Target != null ? new[] { c.Target } :
                c.Shores.Concat(c.Exposure.Where(e => e.Share > .2).Select(e => e.Country))
                    .Concat(channels.Where(d => d.A == actor || d.B == actor)
                        .Select(d => d.A == actor ? d.B : d.A)).Distinct();
            foreach (var partner in former)
            {
                if (partner == actor || !Live(partner) || War(actor, partner)) continue;
                var (a, b) = string.CompareOrdinal(actor, partner) < 0 ? (actor, partner) : (partner, actor);
                var key = Key(a, b);
                var guaranteed = world.PlayerStates?.Find(actor)?.Diplomacy?.Active("transit", partner, date) == true;
                var penalty = guaranteed ? -2.5 : c.Target != null ? -1.2 : c.Regime is "neutralCanal" or "locks" ? -.55 : -.25;
                var baseline = BilateralDiplomacy.Opening(scenario.Security, a, b);
                relations[key] = BilateralDiplomacy.Score(a, b, baseline, null, relations).Shift(penalty);
                shifts[key] = shifts.GetValueOrDefault(key) + penalty;
            }
        }
        var disputes = security.Disputes.ToBuilder();
        for (int i = 0; i < disputes.Count; i++)
        {
            var d = disputes[i];
            if (d.SideA == d.SideB || d.DomesticOpposition != null) continue;
            var shift = shifts.GetValueOrDefault(Key(d.SideA, d.SideB));
            if (shift != 0) disputes[i] = d with
            {
                AttitudeA = Math.Clamp(d.AttitudeA + shift, -100, 100),
                AttitudeB = Math.Clamp(d.AttitudeB + shift, -100, 100)
            };
        }
        return world with
        {
            International = state,
            Countries = [.. world.Countries.Select(c => countries[c.Id] with { Exposure = effects.GetValueOrDefault(c.Id) })],
            Security = security with
            {
                Disputes = disputes.ToImmutable(),
                DiplomaticRelations = relations.ToImmutable(),
                Geopolitics = geo with { Incidents = [.. incidents] }
            },
            Events = events.ToImmutable()
        };
    }

    // Global health shock is a macroeconomic abstraction. Local crises supply the origin.
    private Outbreak? Health()
    {
        var prior = old?.Pandemic;
        var outbreak = prior;
        if (prior != null)
        {
            var severity = prior.Severity * (prior.Months < 5 ? 1.48 : .86);
            outbreak = severity < .045 ? null : prior with { Months = prior.Months + 1, Severity = Unit(severity) };
            if (outbreak == null && countries.ContainsKey(prior.Origin))
                News("pandemic_end", prior.Origin, "The pandemic has ended", "Pressure on health services has eased and controls are being lifted.");
        }
        else if (Draw("global-health", "world") < tuning.PandemicRisk)
        {
            var origin = world.Events.Where(e => e.Type == "health_crisis" && Live(e.CountryId))
                .OrderByDescending(e => population[e.CountryId]).FirstOrDefault();
            if (origin != null)
            {
                outbreak = new(origin.CountryId, 1, .2);
                News("pandemic", origin.CountryId, "International health emergency", "Additional countries are introducing emergency measures.");
            }
        }
        if (outbreak == null && prior == null && !countries.Values.Any(c => c.Exposure?.Restrictions > .01)) return null;
        var visits = (world.Tourism?.Flows ?? []).Where(f => owners[f.FromRegionId] != owners[f.ToRegionId])
            .GroupBy(f => owners[f.ToRegionId]).ToDictionary(g => g.Key, g => g.Sum(f => (double)f.OvernightTrips + f.DayTrips));
        foreach (var c in countries.Values.Where(c => Live(c.Id)))
        {
            var access = Unit(.35 + 8 * visits.GetValueOrDefault(c.Id) / population[c.Id]);
            var trust = Unit((c.Politics?.Trust ?? c.GovernmentSupport) / 100);
            var priorRules = c.Exposure?.Restrictions ?? 0;
            var care = Unit(c.Development?.Health ?? .5);
            var exposure = c.Id == outbreak?.Origin ? 1 : .45 + .55 * access;
            var burden = Unit((outbreak?.Severity ?? 0) * exposure * (1.3 - .5 * care - .28 * priorRules * trust));
            var rules = Unit(.52 * priorRules + .48 * burden * (.8 + .6 * trust));
            if (rules < .01 && burden == 0) continue;
            effects[c.Id] = Effect(c.Id) with
            {
                Illness = burden,
                Restrictions = rules,
                ConfidenceLoss = 7 * rules * (1 - trust)
            };
            if (rules >= .38 && priorRules < .38)
                News("travel_controls", c.Id, "Cross-border travel restricted", "The government restricted travel and increased spending on health services.");
        }
        return outbreak;
    }

    private ImmutableArray<BorderDeal> Migration()
    {
        var deals = ImmutableArray.CreateBuilder<BorderDeal>();
        var recent = (world.Migration?.Flows ?? []).Where(f => f.FromCountryId != f.ToCountryId)
            .Select(f => (From: f.FromCountryId, To: f.ToCountryId, Count: (long)f.Moved)).ToArray();
        foreach (var group in recent.Where(f => Live(f.To) && Live(f.From)).GroupBy(f => (f.From, f.To)))
        {
            var (a, b) = group.Key;
            var share = group.Sum(f => f.Count) / population[b];
            if (share < .0005 || !borders[a].Any(p => p.Country == b)) continue;
            var pressure = Opinion(a, b) < -35 && policies[a].Revisionism > 45;
            if (!pressure && Opinion(a, b) < 0 || War(a, b)) continue;
            var prior = old?.Borders.FirstOrDefault(x => x.Origin == a && x.Destination == b);
            if (prior != null && prior.Months > 1) continue;
            deals.Add(new(a, b, pressure, 6));
            if (prior == null || prior.Pressure != pressure)
                News("border_deal", b, pressure ? "Migration pressure at the border" : "Migration agreement",
                    pressure ? "A neighbouring government eased exit controls during a diplomatic dispute." : "Both governments agreed to coordinate border checks.", a);
            if (pressure) Incident(b, a, hubs[a], "Border pressure", 12);
        }
        foreach (var d in old?.Borders ?? [])
            if (d.Months > 1 && Live(d.Origin) && Live(d.Destination) && !War(d.Origin, d.Destination))
                deals.Add(d with { Months = d.Months - 1 });
        var arrivals = recent.GroupBy(x => x.To).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        foreach (var c in countries.Values)
        {
            var stress = Unit(.83 * (c.Exposure?.MigrationPressure ?? 0) +
                Math.Max(0, arrivals.GetValueOrDefault(c.Id) / population[c.Id] - .0003) * 210 *
                (1 + (c.Society?.Civic?.IntegrationLoad ?? 0)));
            if (stress > .01) effects[c.Id] = Effect(c.Id) with { MigrationPressure = stress };
        }
        return deals.ToImmutable();
    }

    private ImmutableArray<RiverCompact> Water()
    {
        var rows = ImmutableArray.CreateBuilder<RiverCompact>();
        foreach (var a in geo.Areas.Where(a => a.Kind == "Water" && Live(a.First) && Live(a.Second)))
        {
            var prior = old?.Rivers.FirstOrDefault(x => x.Region == a.Region);
            var resistance = Math.Max(countries[a.First].Politics?.Direction?.Isolation ?? 0,
                countries[a.Second].Politics?.Direction?.Isolation ?? 0);
            var treaty = !War(a.First, a.Second) && Opinion(a.First, a.Second) >= (prior?.Treaty == true ? -22 : 12) + 35 * resistance;
            var supply = countries[a.First].Development?.Observation.EnergyCoverage ?? 1;
            var filling = supply < .98 || a.Tension > 20;
            var level = Unit((prior?.Reservoir ?? 0) + (filling ? .025 : -.01));
            var loss = Unit(level * (.15 + .006 * a.Tension) * (treaty ? .28 : 1));
            rows.Add(new(a.First, a.Second, a.Region, level, loss, treaty));
            if (loss > .01) effects[a.Second] = Effect(a.Second) with { WaterLoss = Math.Max(Effect(a.Second).WaterLoss, loss) };
            if (loss >= .12 && !(prior?.Shortfall >= .12))
            {
                Incident(a.Second, a.First, a.Region, "Water allocation", 22);
                News("river_crisis", a.Second, "River flow dispute", "Reservoir filling is reducing water available for irrigation downstream.", a.First);
            }
            if (treaty && prior is { Treaty: false })
                News("water_treaty", a.Second, "Water agreement", "The two states agreed on a minimum downstream flow.", a.First);
        }
        return rows.ToImmutable();
    }
}
