using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Monthly, after pact decisions. Only actual neighbours, disputes and overseas interests
// are eligible for coercion. Any country can become an influential partner.
internal sealed class GeopoliticalCalendar
{
    private readonly Scenario _scenario;
    private readonly RegionalConflictCalendar _regional;
    private readonly IReadOnlyDictionary<string, string> _owners;
    private readonly HashSet<(string, string)> _borders = [];
    private readonly HashSet<(string, string)> _frontier = [];
    private readonly Dictionary<string, RegionDefinition> _hubs;
    private readonly HashSet<string> _ports;
    private readonly Dictionary<string, double> _openingOutput;
    private readonly HashSet<string> _modeled;
    private readonly Dictionary<(string, string), BilateralRelationship> _opening = [];

    private readonly Func<DateOnly, CalibrationParameters>? _tuning;
    internal GeopoliticalCalendar(Scenario scenario, SecurityDefinition security, Func<DateOnly, CalibrationParameters>? tuning = null)
    {
        _scenario = scenario;
        _tuning = tuning;
        _regional = new(scenario, tuning);
        _owners = ArmyFormations.RegionOwners(scenario);
        _hubs = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.MaxBy(r => r.Population)!);
        var rates = scenario.Currencies.ToDictionary(u => u.Id, u => u.UnitsPerDollar);
        _openingOutput = scenario.Countries.ToDictionary(c => c.Id,
            c => c.Regions.Sum(r => r.MonthlyOutputMillions) / rates[c.CurrencyId]);
        _modeled = security.Disputes.Where(d => d.Modeled).Select(d => d.Id).ToHashSet();
        _ports = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && !t.SmallLanding)
            .Select(t => t.RegionId).ToHashSet();
        foreach (var link in security.FormationNetwork?.Links ?? [])
            if (!link.SeaCrossing && _owners.TryGetValue(link.From, out var a) &&
                _owners.TryGetValue(link.To, out var b) && a != b)
            {
                _borders.Add((a, b));
                _borders.Add((b, a));
                _frontier.Add((a, link.To));
                _frontier.Add((b, link.From));
            }
        if (security.OpeningRelationships != null)
            foreach (var (id, rows) in security.OpeningRelationships)
                foreach (var row in rows) _opening[(id, row.PartnerId)] = row;
    }

    // Great-circle distance between the principal population centres. Military access
    // and treaties can offset distance, even for small islands on another continent.
    private double Remoteness(string a, string b)
    {
        const double rad = Math.PI / 180;
        var x = _hubs[a];
        var y = _hubs[b];
        var cosine = Math.Sin(x.Latitude * rad) * Math.Sin(y.Latitude * rad) +
            Math.Cos(x.Latitude * rad) * Math.Cos(y.Latitude * rad) * Math.Cos((x.Longitude - y.Longitude) * rad);
        var km = 6371 * Math.Acos(Math.Clamp(cosine, -1, 1));
        return Math.Clamp((km - 2500) / 550, -4, 17);
    }

    internal static (double Orientation, double Revisionism) Doctrine(CountryState country, bool lostLand)
    {
        var axes = country.Institutions?.Practice.Axes;
        var mandate = new CabinetMandate(country);
        var policy = mandate.ForeignPolicy();
        var orientation = .35 * (axes?.InternationalOpenness ?? 50) +
            .35 * policy.Integration + .30 * policy.Openness;
        var revision = .32 * policy.Defence + .23 * (100 - orientation) +
            .24 * (100 - (axes?.ExecutiveChecks ?? 50)) + .21 * (100 - (axes?.CivilianControl ?? 50));
        if (mandate.Direction is { } d)
        {
            orientation = Math.Max(0, orientation - 16 * d.Isolation);
            revision += d.ForeignIntent.Revisionism * d.ForeignPower * (lostLand ? 31 : 14);
        }
        return (orientation, Math.Clamp(revision + (lostLand ? 14 : 0), 0, 100));
    }

    internal GeopoliticalState Review(SecurityState security, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, DateOnly date, ConstitutionalState? constitution,
        IReadOnlyList<RegionState>? regions, ImmutableArray<WorldEvent>.Builder events)
    {
        if (security.Geopolitics is { } current && current.ReviewedOn >= date) return current;
        var old = (security.Geopolitics?.Policies ?? []).ToDictionary(p => p.Country);
        var prior = (security.Geopolitics?.Rivalries ?? []).ToDictionary(r => (r.Actor, r.Target));
        var order = constitution?.Order ?? TerritorialOrder.Empty;
        var absent = order.Governments.Where(g => g.Lost).Select(g => g.Id).ToHashSet();
        var active = countries.Values.Where(c => c.Institutions?.HasState != false && !absent.Contains(c.Id))
            .OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        var disputes = BilateralDiplomacy.IndexDisputes(security.Disputes, _modeled);
        var opposition = new WarOpposition(security, date);
        double Opinion(string a, string b)
        {
            var key = BilateralDiplomacy.Key(a, b);
            return BilateralDiplomacy.Score(a, b, _opening.GetValueOrDefault((a, b)),
                disputes.GetValueOrDefault(key), security.DiplomaticRelations, key).FromFirst;
        }

        var pacts = (security.DefensePacts ?? []).Where(p => p.Since <= date && p.DissolvedOn == null)
            .SelectMany(p => p.Members.Select(m => (m, p))).ToLookup(x => x.m, x => x.p);
        var allies = pacts.ToDictionary(g => g.Key, g => g.SelectMany(p => p.Members).ToHashSet());
        bool Allied(string a, string b) => allies.GetValueOrDefault(a)?.Contains(b) == true ||
            constitution?.Federations.Any(f => f.Members.Contains(a) && f.Members.Contains(b)) == true;
        var bases = BaseValues(security, date);
        var hosts = bases.ToLookup(k => k.Key.Host);
        var administration = (security.Administration ?? []).ToDictionary(a => a.RegionId);
        // A voluntary accession or a jointly agreed civil administration is not a grievance.
        var losses = administration.Values.Where(a => a.Administrator != a.RecognizedTerritory &&
            (a.Unilateral ||
             a.Basis == RegionalAdministration.CessionBasis && date.Year - a.EffectiveOn.Year < 15))
            .ToArray();
        var lost = losses.Select(a => a.RecognizedTerritory).ToHashSet();
        var doctrine = active.ToDictionary(c => c.Id, c => Doctrine(c, lost.Contains(c.Id)));
        var output = active.ToDictionary(c => c.Id, c => Math.Max(0, c.Development?.Observation.NominalOutputUsd ?? _openingOutput[c.Id]));
        var globalOutput = Math.Max(1, output.Values.Sum());
        var personnel = Math.Max(1d, forces.Values.Sum(f => (double)(f.ActivePersonnel ?? 0)));
        var power = active.ToDictionary(c => c.Id, c => .7 * output[c.Id] / globalOutput +
            .3 * (forces.GetValueOrDefault(c.Id)?.ActivePersonnel ?? 0) / personnel);
        var majors = power.Where(k => k.Value >= .018).OrderByDescending(k => k.Value).Take(12)
            .Select(k => k.Key).ToHashSet();
        var neighbours = _borders.ToLookup(k => k.Item1, k => k.Item2);
        var policies = new Dictionary<string, ForeignPolicy>();
        foreach (var c in active)
        {
            var id = c.Id;
            var last = old.GetValueOrDefault(id);
            var (orientation, revisionism) = doctrine[id];
            if (last != null) revisionism = .8 * last.Revisionism + .2 * revisionism;
            string? partner = null;
            double influence = 0;
            foreach (var other in majors.Concat(neighbours[id]).Concat(hosts[id].Select(x => x.Key.Guest)).Distinct()
                .Order(StringComparer.Ordinal))
            {
                if (other == id || !power.TryGetValue(other, out var weight) || weight <= power[id]) continue;
                var affinity = Opinion(id, other);
                if (affinity < 0) continue;
                var ally = Allied(id, other);
                var hosting = bases.GetValueOrDefault((other, id)).Influence;
                var proximity = _borders.Contains((id, other)) ? 20 :
                    hosting > 0 ? 0 : -Remoteness(id, other) * (ally ? .25 : 1);
                var credit = c.Exposure?.Creditor == other ? 16 * c.Exposure.CreditLeverage : 0;
                // Migrant networks facilitate cooperation. Exclusion in a specific host
                // can instead make that partnership politically costly at home.
                var community = c.Progress?.Diaspora.FirstOrDefault(x => x.Host == other);
                var settled = community == null ? 0 : Math.Max(0, community.Residents - community.Integrating);
                var contact = Math.Min(1, 25d * settled / Math.Max(1L, c.Development?.Observation.Population ?? 1));
                var access = Math.Clamp(((countries[other].Communities?.Exclusion ?? 0) - 5) / 25, 0, 1);
                var influenceAbroad = c.Communities is { } groups
                    ? contact * (3 - access * (3 + .08 * groups.DiasporaVoice)) : 0;
                var score = credit + influenceAbroad + Math.Min(25, 70 * Math.Sqrt(weight)) + .33 * affinity +
                    (ally ? 22 : 0) + proximity +
                    .14 * hosting + (last?.Partner == other ? 4 : 0) -
                    .14 * Math.Abs(orientation - doctrine[other].Orientation);
                if (score < 35 || score <= influence) continue;
                influence = Math.Min(100, score);
                partner = other;
            }
            policies[id] = new(id, revisionism, orientation, majors.Contains(id), partner, influence);
        }

        var movements = order.Movements.Where(m => m.Phase is not ("Self-government" or "Accession" or "Reintegrated"))
            .ToLookup(m => m.Parent);
        var local = regions?.ToDictionary(r => r.Id);
        var interests = HistoricalInterest.World2000.Where(h => _owners.ContainsKey(h.Region) &&
            !administration.ContainsKey(h.Region) && constitution?.States.Any(s => s.Regions.Contains(h.Region)) != true)
            .ToLookup(h => (h.Actor, _owners[h.Region]));
        var claims = losses
            .ToLookup(a => (a.RecognizedTerritory, a.Administrator));
        var disputed = order.Governments.Where(g => g.Claimant != null && !g.UnitedNations)
            .Select(g => (g.Claimant!, g.Id)).ToHashSet();
        var intelligence = (security.Intelligence ?? []).ToDictionary(s => s.CountryId, s => s.Quality);
        var pairs = _borders.Concat(disputes.Values.SelectMany(d => new[] { (d.SideA, d.SideB), (d.SideB, d.SideA) }))
            .Concat(prior.Keys).Concat(bases.Keys).Concat(claims.Select(g => g.Key)).Concat(disputed)
            .Concat(interests.Select(g => g.Key)).Distinct().OrderBy(k => k.Item1, StringComparer.Ordinal)
            .ThenBy(k => k.Item2, StringComparer.Ordinal);
        var result = ImmutableArray.CreateBuilder<RegionalRivalry>();
        foreach (var (a, b) in pairs)
        {
            if (a == b || !policies.TryGetValue(a, out var actor) || !policies.TryGetValue(b, out var target)) continue;
            var pair = (a, b);
            var previous = prior.GetValueOrDefault(pair);
            var neighbour = _borders.Contains(pair);
            var allied = Allied(a, b);
            var war = opposition.Since(a, b) != null;
            var hostility = Math.Max(0, -Opinion(a, b));
            var (value, sites) = bases.GetValueOrDefault(pair);
            var loss = Math.Max(.91 * (previous?.AccessLoss ?? 0), (previous?.BaseValue ?? 0) - value);
            if (loss < 1) loss = 0;
            var expansion = neighbour && !allied ? Expansion(a, b, date, pacts[b], Opinion) : 0;
            var pivot = .91 * (previous?.Realignment ?? 0);
            if (neighbour && !allied && (actor.MajorPower || power[a] > 2 * power[b]) &&
                old.TryGetValue(b, out var last) && old.TryGetValue(a, out var former))
            {
                var shift = Math.Abs(actor.Orientation - target.Orientation) - Math.Abs(former.Orientation - last.Orientation);
                var rival = target.Partner is { } p && p != a && Opinion(a, p) < -15;
                if (last.Partner == a && target.Partner != a) pivot = Math.Max(pivot, last.Influence * .75);
                if (rival && last.Partner != target.Partner) pivot = Math.Max(pivot, target.Influence);
                if (shift > 9 && (last.Partner == a || rival || hostility > 15))
                    pivot = Math.Max(pivot, Math.Min(100, 2 * shift));
            }
            if (pivot < 1 || allied) pivot = 0;
            var deployment = neighbour ? hosts[b].Where(k => k.Key.Guest != a && Opinion(a, k.Key.Guest) < -25)
                .Select(k => k.Value.Influence).DefaultIfEmpty().Max() : 0;
            var returnClaim = claims[pair].FirstOrDefault();
            var claim = returnClaim == null ? disputed.Contains(pair) ? 85d : 0 :
                returnClaim.Unilateral ? 100 : 35;
            string? region = returnClaim?.RegionId;
            double grievance = 0;
            var rights = countries[b].Institutions?.Practice.Axes;
            var exclusion = Math.Clamp(1 - .006 * (rights?.CivilLiberties ?? 50) -
                .006 * (rights?.Decentralization ?? 50), 0, 1);
            foreach (var h in interests[pair])
            {
                var dissatisfaction = Math.Max(0, 55 - (local?.GetValueOrDefault(h.Region)?.Satisfaction ?? 55));
                var link = .6 * h.Community + .4 * h.Language;
                if (local?.GetValueOrDefault(h.Region)?.Communities is { } area &&
                    countries[a].Communities is { } partner && countries[b].Communities is { } domestic)
                {
                    var nation = partner.Nationalities.Leading().Name;
                    var language = partner.Native.Leading().Name;
                    var minority = nation == domestic.Nationalities.Leading().Name ? 0 : area.Nationalities.Share(nation);
                    var speakers = language == domestic.Native.Leading().Name ? 0 : area.Native.Share(language);
                    link = .6 * minority + .4 * speakers;
                }
                var stress = Math.Min(100, link * exclusion * 3 * dissatisfaction);
                var revival = countries[a].Politics?.Direction;
                var salience = Math.Min(100, 100 * h.Claim *
                    (1 + .65 * (revival?.ForeignIntent.Revisionism ?? 0) * (revival?.ForeignPower ?? 0)));
                if (stress + salience > grievance + claim) region = h.Region;
                grievance = Math.Max(grievance, stress);
                claim = Math.Max(claim, salience);
            }
            var movement = neighbour || value > 0 ? movements[b].Where(m => m.Support >= 45 &&
                m.Phase is "Insurgency" or "Frozen" or "Petition" or "Autonomy" &&
                (m.Sponsor == null || m.Sponsor == a) &&
                (_frontier.Contains((a, m.Region)) || interests[pair].Any(h => h.Region == m.Region) ||
                    value > 0 && sites.Contains(m.Region))).MaxBy(m => m.Support + m.Control +
                    (interests[pair].Any(h => h.Region == m.Region) ? 60 : 0)) : null;
            if (movement != null)
            {
                region = movement.Region;
                grievance = Math.Max(grievance, Math.Min(100, movement.Support * exclusion *
                    (.6 * movement.LocalCommunity + .4 * movement.LocalLanguage) + .4 * movement.Control));
            }
            if (region == null && value > 0)
                region = sites[0];
            if (claim + grievance + expansion + pivot + value + loss + deployment <= 0 && previous?.HybridMonths is not > 0) continue;
            var motive = Math.Clamp((actor.Revisionism - 25) / 55, .1, 1.3);
            var stakes = .20 * claim + .19 * grievance + .27 * expansion + .32 * pivot +
                .30 * loss + .12 * deployment + .0015 * value * (pivot + expansion);
            var calibration = CalibrationParameters.AtClose(_tuning, date, _scenario.Start);
            var pressure = allied ? 0 : Math.Min(65, calibration.HybridPressure * stakes * motive * (.65 + Math.Min(.6, hostility / 100)));
            var priorMonths = region == previous?.Region ? previous?.HybridMonths ?? 0 : 0;
            var capability = countries[a].Bureau?.Skills?.Foreign ?? intelligence.GetValueOrDefault(a, 35);
            var counter = countries[b].Bureau?.Skills?.Counter ?? intelligence.GetValueOrDefault(b, 35);
            double Draw(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, date, key, a + "/" + b);
            var mandate = countries[a].Bureau?.Term == countries[a].GovernmentTerm ? countries[a].Bureau?.Policy : null;
            bool coercion = countries[a].IntelligencePosts != 0 && capability > 0 &&
                (mandate == null ? countries[a].DeploymentMandate == null :
                    mandate.Focus is "influence" or "pressure" or "disruption" && mandate.Risk != "low" &&
                    (mandate.Priorities is not { Length: > 0 } list || list.Contains(b))) &&
                date > _scenario.Start && !allied && !war && actor.Revisionism >= 48 &&
                forces.GetValueOrDefault(a)?.ActivePersonnel > 0 && countries[a].Budget?.Cash > 0 &&
                (hostility >= 18 || expansion >= 35 || pivot >= 30 || loss >= 30) &&
                pressure >= (priorMonths > 0 ? 8 : 13);
            var months = coercion && (priorMonths > 0 || Draw("hybrid-campaign") < Math.Min(.30, pressure / 240))
                ? priorMonths + 1 : 0;
            var exposed = months > 0 && (priorMonths > 0 && previous?.Exposed == true ||
                Draw("hybrid-detection") < Math.Clamp(.13 + (counter - capability) * calibration.IntelligenceAdvantage, .03, .45));
            var sponsoring = months > 0 && movement is { Support: >= 50 } && (neighbour || value >= 30);
            if (months > 0)
                pressure += Math.Min(20, months * 2) * Math.Clamp(1 + .006 * (capability - counter), .45, 1.4);
            if (exposed && (previous?.Exposed != true || priorMonths == 0))
                events.Add(new($"{date:yyyyMMdd}/hybrid/{a}/{b}", "hybrid_exposed", date, b, region,
                    "Foreign interference exposed", "Intelligence services attributed a covert influence campaign.",
                    null, PartnerCountryId: a));
            if (months == 0 && previous?.Exposed == true)
                events.Add(new($"{date:yyyyMMdd}/hybrid-end/{a}/{b}", "hybrid_ended", date, b, previous.Region,
                    "Foreign interference subsides", "The previously identified campaign has ended.", null, PartnerCountryId: a));
            result.Add(new(a, b, region, claim, grievance, value, loss, expansion, pivot,
                Math.Min(85, pressure), months, exposed, sponsoring));
        }
        // A movement has a single funding ledger. Resolve simultaneous offers before spending.
        var winners = result.Where(r => r.Sponsoring).GroupBy(r => r.Region)
            .Select(g => g.MaxBy(r => r.Pressure)!).ToHashSet();
        var reviewed = new GeopoliticalState(date, [.. policies.Values], [.. result.Select(r => r.Sponsoring && !winners.Contains(r)
            ? r with { Sponsoring = false } : r)]);
        return _regional.Review(reviewed, security, countries, forces, date, order, local, disputes, Opinion, Allied, events, opposition);
    }

    private double Expansion(string actor, string target, DateOnly date, IEnumerable<DefensePact> pacts,
        Func<string, string, double> opinion)
    {
        double maximum = 0;
        foreach (var pact in pacts)
        {
            foreach (var member in pact.Members)
            {
                if (member == actor || member == target) continue;
                var joined = pact.Changes.Where(c => c.Joined && c.On <= date &&
                    (c.CountryId == target || c.CountryId == member)).Select(c => c.On).Append(pact.Since).Max();
                if (joined <= _scenario.Start) continue;
                var hostility = Math.Max(0, -opinion(actor, member) - 15);
                var elapsed = date.DayNumber - joined.DayNumber;
                maximum = Math.Max(maximum, hostility * (1 - Math.Clamp(elapsed / 1826d, 0, 1)) *
                    (.5 + pact.Credibility / 200));
            }
        }
        return maximum;
    }

    // Political influence requires both a usable agreement and an actual presence.
    // Keep only the regions that contributed, even when a pair has several treaties.
    internal Dictionary<(string Guest, string Host), (double Influence, List<string> Regions)> BaseValues(
        SecurityState security, DateOnly date)
    {
        var bases = new Dictionary<(string, string), (double, List<string>)>();
        if (security.Stations is not { Agreements.Length: > 0 } register) return bases;
        var controllers = ArmyFormations.Controllers(security);
        var permits = register.Agreements.Where(a => a.Ended == null && a.From <= date && date < a.Until)
            .ToLookup(a => (a.Guest, a.Host, a.Region));
        foreach (var site in register.Sites)
        {
            if (site.Country == site.Host || site.Status is not ("Active" or "Temporary") || site.Condition <= 0) continue;
            var personnel = site.Permanent + site.Temporary;
            if (personnel <= 0 || !permits[(site.Country, site.Host, site.Region)]
                    .Any(a => a.Usable(site.Branch, date, security, controllers))) continue;
            var value = (18 + Math.Min(52, 1.7 * Math.Sqrt(personnel)) + (_ports.Contains(site.Region) ? 25 : 0)) *
                Math.Clamp(site.Condition, 0, 1);
            var key = (site.Country, site.Host);
            var (previous, regions) = bases.GetValueOrDefault(key);
            regions ??= [];
            if (!regions.Contains(site.Region)) regions.Add(site.Region);
            bases[key] = (Math.Min(100, previous + value), regions);
        }
        return bases;
    }
}
