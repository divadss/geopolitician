using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record InterventionMetric(string Id, string Group, string Label, string Mode, int Price, bool Regional = false);

public sealed partial class InterventionMarket
{
    // Multipliers use a logarithmic price. Ten equal payments buy exactly the
    // same factor as one, and an inverse payment reverses it before rounding.
    private static InterventionMetric[] Definitions() =>
    [
        new("gdp","Ekonomika","HDP v běžných cenách","factor",10000,true),
        new("realGdp","Ekonomika","Reálné HDP","factor",10000,true),
        new("perCapita","Ekonomika","HDP na obyvatele","factor",10000,true),
        new("population","Obyvatelstvo","Počet obyvatel","factor",10000,true),
        new("density","Obyvatelstvo","Hustota zalidnění","factor",10000,true),
        new("fertility","Obyvatelstvo","Porodnost · násobek sazby","factor",500,true),
        new("mortality","Obyvatelstvo","Úmrtnost · násobek sazby","factor",500,true),
        new("debt","Ekonomika","Veřejný dluh","factor",5000),
        new("reserves","Ekonomika","Devizové rezervy","factor",2500),
        new("wage","Ekonomika","Mzdová úroveň · násobek","factor",5000,true),
        new("productivity","Ekonomika","Produktivita · násobek","factor",10000,true),
        new("employment","Ekonomika","Zaměstnanost","pp",20000,true),
        new("unemployment","Ekonomika","Nezaměstnanost","pp",20000,true),
        new("incomeTax","Ekonomika","Sazba daně z příjmů","pp",1000),
        new("interest","Ekonomika","Úroková sazba měny","pp",5000),
        new("support","Politika","Podpora vlády","points",1000),
        new("party","Politika","Podpora politické strany","points",2000),
        new("stability","Politika","Politická stabilita","points",2000),
        new("corruption","Politika","Korupce","points",1000),
        new("loyalty","Politika","Loajalita režimu","points",1000),
        new("legitimacy","Politika","Legitimita režimu","points",1500),
        new("media","Politika","Kontrola médií","points",1000),
        new("competition","Politika","Politická soutěž","points",2500),
        new("reform","Politika","Tlak na reformy","points",1000),
        new("satisfaction","Společnost","Spokojenost","points",1000,true),
        new("safety","Společnost","Pocit bezpečí","points",1000),
        new("court","Společnost","Důvěra v soudy","points",500),
        new("police","Společnost","Důvěra v policii","points",500),
        new("administration","Společnost","Kvalita správy","points",1500),
        new("livingStandard","Společnost","Životní úroveň","points",1000),
        new("businessConfidence","Společnost","Důvěra podniků","points",1000),
        new("education","Společnost","Pokrytí vzděláváním","pp",1500,true),
        new("health","Společnost","Pokrytí zdravotní péčí","pp",1500,true),
        new("technology","Společnost","Technologická úroveň","factor",3000,true),
        new("opinion","Diplomacie","Mínění o jiné zemi","points",100),
        new("trust","Diplomacie","Diplomatická důvěra","points",250),
        new("reputation","Diplomacie","Mezinárodní reputace","points",1000),
        new("openness","Obchod","Obchodní otevřenost","points",500),
        new("tariff","Obchod","Úprava celní sazby","pp",1000),
        new("food","Zdroje","Zásoby potravin","factor",500,true),
        new("crops","Zdroje","Výnos sklizně · násobek","factor",2000,true),
        new("energyStock","Zdroje","Energetické zásoby","factor",1000,true),
        new("generation","Zdroje","Výrobní kapacita elektráren","factor",2000),
        new("oilProduction","Zdroje","Těžební kapacita ropy","factor",3000),
        new("gasProduction","Zdroje","Těžební kapacita plynu","factor",3000),
        new("coalProduction","Zdroje","Těžební kapacita uhlí","factor",1500),
        new("efficiency","Zdroje","Energetická účinnost","factor",2000),
        new("pollution","Zdroje","Znečištění","pp",500,true),
        new("waterStress","Zdroje","Vodní stres","pp",500,true),
        new("resources","Zdroje","Dostupnost přírodních zdrojů","pp",1500,true),
        new("urban","Obyvatelstvo","Podíl městského obyvatelstva","pp",2500,true),
        new("mobility","Společnost","Sociální mobilita","pp",1000),
        new("consumer","Společnost","Důvěra domácností","points",1000),
        new("delivery","Společnost","Dostupnost místních služeb","pp",1000,true),
        new("innovation","Společnost","Pokrok k technologickému milníku","pp",1000),
        new("cars","Doprava","Auta na 1 000 obyvatel","factor",1500,true),
        new("homes","Bydlení","Počet bytů","factor",5000,true),
        new("housePrice","Bydlení","Cenový index bydlení","factor",3000,true),
        new("rent","Bydlení","Index nájemného","factor",2000,true),
        new("skilled","Ekonomika","Podíl kvalifikované pracovní síly","pp",2500),
        new("vacancies","Ekonomika","Volná pracovní místa","factor",1000),
        new("road","Doprava","Kvalita dálnic","points",1000,true),
        new("rail","Doprava","Kvalita železnic","points",1000,true),
        new("roadAccess","Doprava","Dálniční pokrytí","points",1000,true),
        new("railAccess","Doprava","Železniční pokrytí","points",1000,true),
        new("admissions","Obyvatelstvo","Limit přijetí migrantů · násobek","factor",200),
        new("attractiveness","Obyvatelstvo","Atraktivita pro stěhování","pp",500,true),
        new("construction","Bydlení","Bytová výstavba · násobek","factor",200,true),
        new("schoolPlaces","Společnost","Školní místa · násobek","factor",200,true),
        new("medicalStaff","Společnost","Zdravotnické úvazky · násobek","factor",200,true),
        new("beds","Doprava","Lůžkonoci · násobek","factor",100,true),
        new("seats","Doprava","Místa na spoji za měsíc","factor",100,true),
        new("portFood","Doprava","Překládka jídla v přístavu · násobek","factor",100,true),
        new("grid","Zdroje","Přenosová kapacita sítě","factor",200,true),
        new("loanPremium","Ekonomika","Přirážka k úroku nových úvěrů","pp",2000),
        new("retraining","Ekonomika","Rekvalifikace · násobek","factor",100),
        new("activists","Politika","Podíl aktivních členů strany","pp",500)
    ];

    public static FrozenDictionary<string, InterventionMetric> Catalog { get; } =
        Definitions().ToFrozenDictionary(m => m.Id, StringComparer.Ordinal);

    private readonly Scenario _scenario;
    private readonly WorldState _world;
    private readonly InterventionOrder _order;
    private readonly InterventionMetric _metric;
    private readonly int _index;
    private readonly int[] _all;
    private readonly int[] _targets;
    private readonly RegionDefinition[] _definitions;
    private readonly Dictionary<string, long> _presence;
    private readonly double[] _rates;
    private readonly double[] _reference;
    private readonly ImmutableArray<RegionState>.Builder _regions;
    private readonly List<StatChange> _changes = [];
    private readonly double _delta;
    private readonly double _factor;
    private CountryState _country;
    private SecurityState _security;
    private PowerSystem? _power;
    private ImmutableArray<CurrencyState> _currencies;
    private bool _war;
    private string? _targetName;

    internal static (RegionDefinition Region, string CurrencyId, string Owner)[] Territories(Scenario scenario, WorldState world)
    {
        var owners = (world.Security?.Administration ?? []).ToDictionary(r => r.RegionId, r => r.AccountingAuthority);
        return [.. scenario.Countries.SelectMany(c => c.Regions.Select(r => (r, c.CurrencyId, owners.GetValueOrDefault(r.Id, c.Id))))];
    }

    // Both the editor and settlement use fixed opening weights, including after a change of authority.
    private static double Price(InterventionMetric metric, InterventionPolicy policy, double populationShare, double outputShare)
    {
        var share = metric.Id is "gdp" or "realGdp" or "perCapita" or "productivity" ? outputShare : populationShare;
        var price = policy.Prices.GetValueOrDefault(metric.Id, metric.Price);
        if (price <= 0 || !double.IsFinite(share) || share <= 0) throw Invalid();
        return Math.Max(price * share, Math.Min(price, 100));
    }

    public static Dictionary<string, double> RegionalPrices(Scenario scenario, WorldState world, string country,
        string region, InterventionPolicy policy)
    {
        var rows = Territories(scenario, world).Where(r => r.Owner == country).ToArray();
        var local = rows.FirstOrDefault(r => r.Region.Id == region);
        if (local.Region == null || local.Region.Population <= 0) return [];
        var baseline = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var people = local.Region.Population / rows.Sum(r => (double)r.Region.Population);
        var output = local.Region.MonthlyOutputMillions / baseline[local.CurrencyId] /
            rows.Sum(r => r.Region.MonthlyOutputMillions / baseline[r.CurrencyId]);
        return Catalog.Values.Where(m => m.Regional && (output > 0 || m.Id is not ("gdp" or "realGdp" or "productivity")))
            .ToDictionary(m => m.Id, m => Price(m, policy, people, output));
    }

    internal InterventionMarket(Scenario scenario, WorldState world, InterventionOrder order, InterventionPolicy policy)
    {
        if (!policy.Enabled || policy.Version != order.Version || !scenario.GlobalCalibration || world.Security == null)
            throw new InvalidOperationException("Zásahy nejsou povoleny nebo se změnil ceník.");
        if (order.Credits <= 0 || order.Direction is not (-1 or 1) || string.IsNullOrEmpty(order.Metric) ||
            !Catalog.TryGetValue(order.Metric, out var metric) || order.Region != null && !metric.Regional ||
            (order.Partner != null) != (order.Metric is "opinion" or "trust") ||
            (order.Party != null) != (order.Metric is "party" or "activists") ||
            (order.Target != null) != (order.Metric is "seats" or "portFood")) throw Invalid();
        if (PlayerProtection.Blocks(scenario, world, order))
            throw new InvalidOperationException("Vlastní státy a připravovaná odtržení jsou chráněny před kreditními zásahy.");
        _scenario = scenario;
        _order = order;
        _world = world;
        _metric = metric;
        _security = world.Security;
        _power = world.Power;
        _currencies = world.Currencies;
        _country = world.Countries.FirstOrDefault(c => c.Id == order.Country) ?? throw Invalid();
        if (world.Date.Year == scenario.Start.Year && world.Date.Month == scenario.Start.Month &&
            metric.Id is "reserves" or "rent" or "housePrice" or "homes" or "vacancies" or "skilled"
                or "urban" or "resources" or "waterStress" or "pollution" or "delivery" or "innovation"
                or "consumer" or "mobility" or "businessConfidence" or "livingStandard" or "administration" or "trust"
                or "attractiveness" or "construction" or "retraining" or "grid" or "generation"
                or "oilProduction" or "gasProduction" or "coalProduction" or "efficiency"
            && _country.EconomyReport == null)
            throw new InvalidOperationException("Tento ukazatel bude dostupný po první měsíční uzávěrce.");
        _index = world.Countries.IndexOf(_country);
        _regions = world.Regions.ToBuilder();
        _presence = DisplacementLedger.PresenceChanges(_security, world.Migration);
        var fx = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var baseline = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var rows = Territories(scenario, world);
        _definitions = [.. rows.Select(r => r.Region)];
        _rates = [.. rows.Select(r => fx[r.CurrencyId])];
        _reference = [.. rows.Select(r => baseline[r.CurrencyId])];
        _all = [.. rows.Index().Where(x => x.Item.Owner == order.Country).Select(x => x.Index)];
        _targets = order.Region == null ? _all : [.. _all.Where(i => _definitions[i].Id == order.Region)];
        if (_targets.Length == 0 || _targets.Sum(People) <= 0) throw Invalid();
        double Share(Func<int, double> weight) => order.Region == null ? 1 : _targets.Sum(weight) / _all.Sum(weight);
        var regionalPrice = Price(metric, policy, Share(i => _definitions[i].Population),
            Share(i => _definitions[i].MonthlyOutputMillions / _reference[i]));
        _delta = order.Direction * (double)order.Credits / regionalPrice;
        _factor = metric.Mode == "factor" ? Math.Pow(1.1, _delta / 10) : 1;
        if (!double.IsFinite(_factor) || _factor is < .001 or > 1000 || _factor == 1 && metric.Mode == "factor") throw Invalid();
    }

    private static InvalidOperationException Invalid() =>
        new("Změnu nelze provést v tomto rozsahu nebo pro zvolený cíl. Zkuste menší částku či jiný ukazatel.");

    private long People(int i) => _definitions[i].Population + _presence.GetValueOrDefault(_definitions[i].Id);
    private RegionalEffect Effect(int i) => _security.PlayerEffects?.GetValueOrDefault(_definitions[i].Id) ?? new();
    private void SetEffect(int i, RegionalEffect effect) => _security = _security with
    {
        PlayerEffects = (_security.PlayerEffects ?? ImmutableDictionary<string, RegionalEffect>.Empty)
            .SetItem(_definitions[i].Id, effect)
    };

    // Composite scores are rebuilt from fundamentals every month. A one-off
    // change in perceptions loses half its strength in six settlements. Never
    // bank a hidden excess above a hard limit to spend on a later reversal.
    private static readonly double MonthlyRetention = Math.Pow(.5, 1d / 6);
    internal static double Residual(double? prior, double baseline, double maximum = 100)
    {
        if (prior is null or 0) return 0;
        var retained = Math.Clamp(prior.Value * MonthlyRetention, -baseline, maximum - baseline);
        return Math.Abs(retained) < 1e-8 ? 0 : retained;
    }

    private static double Valid(double value, double min = 0, double max = double.MaxValue)
    {
        if (!double.IsFinite(value) || value < min || value > max) throw Invalid();
        return value;
    }

    private void Record(string metric, double before, double after, string unit)
    {
        if (!double.IsFinite(before) || !double.IsFinite(after)) throw Invalid();
        if (before != after) _changes.Add(new(metric, before, after, unit));
    }

    private double Change(double value, double max = 100, double min = 0, string unit = "b.")
    {
        var next = Valid(_metric.Mode == "factor" ? value * _factor : value + _delta /
            (_metric.Mode == "pp" ? 100 : 1), min, max);
        Record(_metric.Id, value, next, _metric.Mode == "pp" ? "share" : unit);
        return next;
    }

    internal InterventionPlan Calculate(WorldEngine engine)
    {
        switch (_metric.Id)
        {
            case "gdp":
            case "realGdp":
            case "population":
            case "density":
            case "perCapita":
                DemographyAndOutput();
                break;
            case "opinion": case "trust": Diplomacy(); break;
            case "party": Party(); break;
            case "activists": Activists(); break;
            case "seats":
            case "portFood":
                TransportCapacity();
                break;
            case "admissions":
            case "loanPremium":
            case "retraining":
                NationalCapacity();
                break;
            case "construction":
            case "schoolPlaces":
            case "medicalStaff":
            case "beds":
                RegionalCapacity();
                break;
            case "grid":
            case "generation":
            case "oilProduction":
            case "gasProduction":
            case "coalProduction":
            case "efficiency":
                Power();
                break;
            default:
                if (_metric.Regional) Regional();
                else National();
                break;
        }
        if (_changes.Count == 0) throw Invalid();
        var id = "player-" + Guid.NewGuid().ToString("N");
        static string Describe(StatChange change)
        {
            var label = Catalog.GetValueOrDefault(change.Metric)?.Label ?? change.Metric;
            var scale = change.Unit == "share" ? 100 : 1;
            var unit = change.Unit == "share" ? "%" : change.Unit;
            return FormattableString.Invariant($"{label} {change.Before * scale:G10} → {change.After * scale:G10} {unit}");
        }
        var detail = string.Join(" · ", _changes.OrderByDescending(c => c.Metric == _metric.Id).Take(6).Select(Describe));
        var target = _targetName ?? _order.Partner ?? _order.Party;
        var root = new WorldEvent(id, "player_intervention", _world.Date, _country.Id, _order.Region,
            "Zásah hráče · " + _metric.Label + (target == null ? "" : " · " + target),
            detail, null, PartnerCountryId: _order.Partner);
        var next = _world with
        {
            Countries = _world.Countries.SetItem(_index, _country),
            Regions = _regions.ToImmutable(),
            Revision = checked(_world.Revision + 1),
            Security = _security,
            Currencies = _currencies,
            Events = [root],
            Power = _power
        };
        if (_war) next = WorldEngine.BeginCrisis(next, _country.Id, _order.Partner!, id);
        if (_metric.Id == "opinion") next = engine.ReviewCrises(next);
        // Keep the names as they were when the player paid, even after a transfer or a party merger.
        var region = _order.Region == null ? null : _definitions[_targets[0]].Name;
        var party = _order.Party == null ? null : _world.Countries[_index].Politics?.Parties.First(p => p.Id == _order.Party).Name;
        return new(next, new(id, next.Date, next.Revision, _scenario.Id, _order, _war, [.. _changes], region, party, _targetName));
    }
}
