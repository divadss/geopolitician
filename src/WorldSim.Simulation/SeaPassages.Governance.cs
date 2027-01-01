using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class SeaPassages
{
    // The first district contains the operating authority. On an open strait
    // each shore can defend its waters, but cannot levy canal tolls.
    internal sealed record Channel(string Regime, double Draft, double Beam, params string[] Banks);
    internal static readonly Dictionary<string, Channel> Channels = new()
    {
        ["Suez"] = new("neutralCanal", 17.7, 77, "EG-IS", "EG-PTS", "EG-SUZ"),
        ["Panama"] = new("locks", 12, 32.3, "PA-8", "PA-3"),
        ["Kiel"] = new("canal", 9.5, 32.5, "DE-SH"),
        ["Malacca"] = new("transit", 20, 90, "MY-04", "ID-RI", "SG-01"),
        ["Hormuz"] = new("transit", 26, 100, "OM-MU", "IR-23"),
        ["Bosporus & Dardanelles"] = new("convention", 20, 65, "TR-34", "TR-17"),
        ["Gibraltar"] = new("transit", 32, 110, "ES-CA", "MA-01"),
        ["Bab-el-Mandeb"] = new("transit", 26, 100, "YE-TA", "DJ-OB", "ER-DK"),
        ["Danish straits"] = new("transit", 15, 70, "DK-85", "DK-83", "SE-M"),
        ["Sunda"] = new("transit", 17, 75, "ID-BT", "ID-LA"),
        ["Taiwan"] = new("transit", 25, 100, "TWN", "CN-FJ"),
        ["Korea"] = new("transit", 25, 100, "KR-26", "JP-42"),
        ["Dover"] = new("transit", 21, 95, "GB-KEN", "FR-62"),
        ["Bering"] = new("transit", 25, 100, "US-AK", "RU-CHU"),
        ["Lombok"] = new("transit", 32, 110, "ID-BA", "ID-NB"),
        ["Makassar"] = new("transit", 32, 110, "ID-KI", "ID-SR"),
        ["Torres"] = new("transit", 12.2, 60, "AU-QLD", "PG-WPD"),
        ["Magellan"] = new("transit", 21, 75, "CL-MA"),
        ["Northern Sea Route"] = new("polar", 12, 36, "RU-KYA", "RU-CHU")
    };

    internal static string[] Holders(ScenarioIndex atlas, IReadOnlyDictionary<string, string> controllers,
        Channel channel) => [.. channel.Banks.Select(r => controllers.GetValueOrDefault(r) ?? atlas.Owners.GetValueOrDefault(r))
            .OfType<string>().Distinct()];

    internal static bool Canal(Channel channel) => channel.Regime is "locks" or "neutralCanal" or "canal";

    // A coastal authority and a recent customer may negotiate transit even
    // without a land border. A signed agreement survives temporary diversion.
    internal static void AddTransitPartners(WorldState world, string country, HashSet<string> partners)
    {
        foreach (var passage in world.CivilTransport?.Maritime?.Passages ?? [])
        {
            if (passage.Channel is not { } c) continue;
            if (c.Shores.Contains(country)) partners.UnionWith(c.Exposure.Select(e => e.Country));
            if (c.Exposure.Any(e => e.Country == country)) partners.UnionWith(c.Shores);
        }
        partners.Remove(country);
    }

    internal static IEnumerable<DecisionChoice> Choices(Scenario scenario, WorldState world, CountryState country,
        DomesticOrders? orders)
    {
        if (world.Security is not { } security) yield break;
        var atlas = ScenarioIndex.For(scenario);
        var controllers = ArmyFormations.Controllers(security);
        foreach (var (name, channel) in Channels)
        {
            var holders = Holders(atlas, controllers, channel);
            if (!holders.Contains(country.Id) || Canal(channel) && holders[0] != country.Id) continue;
            var order = orders?.Channels?.FirstOrDefault(o => o.Passage == name);
            var anchor = channel.Banks[0];
            DecisionChoice Choice(string mode, string? target = null) =>
                new(mode, target, anchor, target) { Passage = name, Standing = (order?.Mode ?? "automatic") == mode && order?.Target == target };
            yield return Choice("automatic");
            yield return Choice("guardPassage");
            yield return Choice("escortPassage");
            yield return Choice("closePassage");
            if (security.Disputes.Any(w => w.WarSince != null && w.PeaceOn == null && w.Involves(country.Id)) &&
                security.Defense.Any(f => f.CountryId == country.Id && f.Navy != null)) yield return Choice("minePassage");
            if (Canal(channel))
            {
                yield return Choice("expandPassage");
                yield return new("passageFee", Region: anchor, Current: order?.Tariff ?? 100, Max: 200)
                { Passage = name, Instruction = order?.Tariff ?? 100 };
            }
            foreach (var other in world.Countries)
            {
                if (other.Id == country.Id || other.Institutions?.HasState == false) continue;
                yield return Choice("denyFleet", other.Id);
                yield return Choice("denyPassage", other.Id);
            }
        }
    }

    internal static DomesticOrders Issue(DomesticOrders orders, string anchor, string mode, string? target, int tariff)
    {
        var name = Channels.Single(p => p.Value.Banks[0] == anchor).Key;
        var saved = orders.Channels ?? [];
        var previous = saved.FirstOrDefault(o => o.Passage == name) ?? new PassageOrder(name, "automatic", null, 100);
        var next = mode == "passageFee" ? previous with { Tariff = tariff } : previous with { Mode = mode, Target = target };
        return orders with { Channels = [.. saved.Where(o => o.Passage != name), next] };
    }

    private readonly ChannelStatus?[] _status = new ChannelStatus?[Links.Length];
    private readonly double[] _fees = new double[Links.Length];
    private readonly DateOnly _month;
    private readonly Dictionary<(int, Route), double> _diversions = [];
    private readonly Dictionary<string, double> _cargo = [];
    private readonly Dictionary<(int, string), double> _through = [];

    private void Govern(Scenario scenario, WorldState world, IReadOnlyDictionary<string, double>? overrides)
    {
        var atlas = ScenarioIndex.For(scenario);
        var controllers = world.Security == null ? new Dictionary<string, string>() : ArmyFormations.Controllers(world.Security);
        var prior = (world.CivilTransport?.Maritime?.Passages ?? []).ToDictionary(p => p.Id);
        var nations = world.Countries.ToDictionary(c => c.Id);
        var regions = world.Regions.ToDictionary(r => r.Id);
        var forces = (world.Security?.Defense ?? []).ToDictionary(f => f.CountryId);
        var wars = (world.Security?.Disputes ?? []).Where(w => w.WarSince != null && w.PeaceOn == null &&
            w.DomesticOpposition == null).ToArray();
        foreach (var (name, channel) in Channels)
        {
            var i = PassageIndex[name];
            var link = Links[i];
            var shores = Holders(atlas, controllers, channel);
            if (shores.Length == 0) continue;
            var old = prior.GetValueOrDefault(name);
            var prev = old?.Channel;
            var canal = Canal(channel);
            var banks = channel.Banks.Where(regions.ContainsKey).Select(r => regions[r]).ToArray();
            var hazards = shores.SelectMany(s => forces.GetValueOrDefault(s)?.Approaches?.Ports ?? [])
                .Where(h => channel.Banks.Contains(h.Region)).ToArray();
            var naval = shores.Select(s => forces.GetValueOrDefault(s)).Where(f => f?.Navy != null)
                .Select(f => f!.Readiness / 100).DefaultIfEmpty().Max();
            var threat = world.International?.Shipping.FirstOrDefault(c => c.Passage == name);
            var war = wars.Where(w => WarProduction.Participants(w).Any(shores.Contains)).ToArray();
            var enemies = war.SelectMany(w => WarProduction.Participants(w).Where(p =>
                shores.Any(s => w.Opposes(s, p)))).Distinct().ToArray();
            PassageOrder? Policy(string s) => nations.GetValueOrDefault(s) is { Directives: { } orders } c &&
                orders.Term == c.GovernmentTerm ? orders.Channels?.FirstOrDefault(o => o.Passage == name) : null;
            var authorities = canal ? shores[..1] : shores;
            var manager = authorities.MaxBy(s => Policy(s)?.Mode switch
            {
                "closePassage" => 5,
                "minePassage" => 4,
                "denyPassage" => 3,
                "denyFleet" => 2,
                null or "automatic" => 0,
                _ => 1
            })!;
            var order = Policy(manager);
            var mode = order?.Mode ?? "automatic";
            var protection = authorities.Any(s => Policy(s)?.Mode == "escortPassage") ||
                mode == "automatic" && (threat?.Threat > .15 || war.Length > 0 || prev?.Mines > .05);
            var escort = Math.Clamp((threat?.Protection ?? 0) + (protection ? .42 * naval : 0) +
                hazards.Select(h => h.Escort).DefaultIfEmpty().Max(), 0, 1);
            var defence = .18 * naval + .3 * escort;
            var landing = war.SelectMany(w => w.Battles).Count(b => b.ClosedOn == null && channel.Banks.Contains(b.RegionId));
            var blockade = Math.Clamp(hazards.Select(h => h.Interdiction + .25 * Math.Max(0, -h.SeaControl))
                .DefaultIfEmpty().Max() * (1 - defence) + Math.Min(.5, .15 * landing) * (1 - escort), 0, 1);
            var mines = Math.Clamp(Math.Max(hazards.Select(h => h.Mines).DefaultIfEmpty().Max(),
                (prev?.Mines ?? 0) * .87) - .21 * escort, 0, 1);
            var damage = Math.Clamp(Math.Max(0, (prev?.Damage ?? 0) - .04 - .04 * naval) +
                .22 * banks.Select(b => Math.Max(b.Hazard?.Port ?? 0, InfrastructureLedger.Transport(b)))
                    .DefaultIfEmpty().Max() + .09 * blockade, 0, 1);
            var works = banks.Select(b => b.Transport?.PortImprovement ?? 0).DefaultIfEmpty().Average() / 100;
            var improvement = Math.Clamp(Math.Max(prev?.Improvement ?? 0, works) +
                (prev?.Policy == "expandPassage" && canal && old?.FeesUsd > 0 ? Math.Min(.012, old.FeesUsd / 8000) : 0), 0, 1);
            var drought = banks.Select(b => b.Community?.DroughtStress ?? 0).DefaultIfEmpty().Max();
            var water = channel.Regime == "locks" ? Math.Clamp((prev?.Water ?? 1) + .28 - .44 * drought -
                (prev?.WaterUsed ?? 0) / 400 - banks.Select(b => b.Hazard?.Water ?? 0).DefaultIfEmpty().Max(), 0, 1) : 1;
            var ice = channel.Regime == "polar" ? Ice(_month) : 1;
            var capacity = link.Capacity * (1 + improvement);
            var availability = _available[i] / link.Capacity * Math.Min(1, water * 1.6) *
                (1 - damage) * (1 - mines * .75) * (1 - blockade);
            var military = new HashSet<string>(StringComparer.Ordinal);
            var trade = new HashSet<string>(StringComparer.Ordinal);
            if (channel.Regime == "convention")
                foreach (var w in wars.Where(w => w.Campaign?.MaritimeDays > 0 &&
                    WarProduction.Participants(w).Any(p => atlas.Countries.TryGetValue(p, out var c) &&
                        c.Regions.Any(r => Area(r.Longitude, r.Latitude) == Basin.Black))))
                    military.UnionWith(WarProduction.Participants(w).Except(shores));
            military.UnionWith(enemies.Except(shores));
            var closures = 0;
            foreach (var actor in authorities)
            {
                var policy = Policy(actor);
                if (policy?.Mode == "closePassage") closures++;
                if (policy is { Mode: "denyFleet" or "denyPassage", Target: { } target })
                {
                    military.Add(target);
                    var protectedTransit = world.PlayerStates?.Find(actor)?.Diplomacy?.Active("transit", target, world.Date) == true ||
                        world.PlayerStates?.Find(target)?.Diplomacy?.Active("transit", actor, world.Date) == true;
                    if (policy.Mode == "denyPassage" && (!protectedTransit || enemies.Contains(target))) trade.Add(target);
                }
                var force = forces.GetValueOrDefault(actor);
                if (policy?.Mode == "minePassage" && war.Any(w => w.Involves(actor)) && force?.Navy != null)
                {
                    var laying = .35 * force.Readiness / 100;
                    mines = Math.Min(1, mines + laying);
                    availability *= 1 - .75 * laying;
                }
            }
            if (closures > 0) availability *= closures == authorities.Length ? 0 :
                Math.Max(0, 1 - closures * (.25 + .55 * naval) * (1 - .5 * escort));
            if (overrides?.TryGetValue(name, out var loss) == true) availability = 1 - Math.Clamp(loss, 0, 1);
            var status = ice == 0 ? "ice" : mode == "closePassage" ? "closure" : water < .625 ? "drought" :
                blockade > .1 ? "blockade" : mines > .1 ? "mines" : damage > .1 ? "repairs" :
                _available[i] < link.Capacity * .99 && threat?.Threat is not > .02 ? "accident" :
                trade.Count > 0 || military.Count > 0 ? "restricted" : escort > 0 ? "convoy" : "open";
            _available[i] = capacity * availability;
            _capacity[i] = capacity;
            _premium[i] += .07 * (blockade + mines);
            var history = prev?.History ?? [];
            _status[i] = new(manager, [.. shores], channel.Regime, mode, order?.Target,
                link.Fee * ((order?.Tariff ?? 100) / 100d), channel.Draft * (1 + .32 * improvement) * (.8 + .2 * water),
                channel.Beam * (1 + .55 * improvement), improvement, damage, mines, blockade, escort, water, 0,
                status, history, [], [.. military.Order(StringComparer.Ordinal)], [.. trade.Order(StringComparer.Ordinal)]);
        }
    }

    private ChannelStatus? Close(int i)
    {
        if (_status[i] is not { } state) return null;
        var loss = 1 - _available[i] / _capacity[i];
        var history = state.History.Where(m => m.Month < _month).TakeLast(23);
        return state with
        {
            WaterUsed = state.Regime == "locks" ? 110 * _used[i] / _capacity[i] : 0,
            History = [.. history, new(_month, state.Status, _used[i], _fees[i], loss)],
            Detours = [.. _diversions.Where(d => d.Key.Item1 == i).OrderByDescending(d => d.Value).Take(5)
                .Select(d => new PassageDetour(d.Key.Item2.Via, d.Value))],
            Exposure = [.. _cargo.Where(p => _through.ContainsKey((i, p.Key))).Select(p =>
                new PassageExposure(p.Key, _through[(i, p.Key)] / p.Value, _through[(i, p.Key)]))
                .OrderByDescending(e => e.Share).ThenByDescending(e => e.CargoUsd)]
        };
    }

    private void Record(int[] path, double value, string? country)
    {
        if (country == null || value <= 0) return;
        _cargo[country] = _cargo.GetValueOrDefault(country) + value;
        foreach (var i in path) _through[(i, country)] = _through.GetValueOrDefault((i, country)) + value;
    }
}
