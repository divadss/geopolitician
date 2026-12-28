using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record RouteOffer(string Id, string Name, int Premium, int Risk, string Summary, string Requirement,
    string Effect, string? Obstacle, string? Partner);
public sealed record CharterOffer(GovernmentForm Model, StateCharter Defaults, int Premium, double Distance, string? Obstacle);
public sealed record FoundingOptions(string Parent, string Country, string Region, string RegionName, DateOnly Date,
    DateOnly Effective, string Settlement, string? Obstacle, RegionPrice Price, string Currency, double Share,
    double OutputShare, double Support, double Turnout, int Garrison, bool Capital, bool Isolated,
    string? FederalPartner, ImmutableArray<RouteOffer> Routes, ImmutableArray<CharterOffer> Forms);
public sealed record StateQuote(StateDraft Draft, int BasePrice, int RoutePrice, int CharterPrice, int Credits,
    DateOnly Effective, string Settlement, string Role, int Risk, string? Partner, double Compensation, int Version);

public sealed partial class FoundingMarket
{
    private readonly Scenario _scenario;
    private readonly WorldState _world;
    private readonly CountryDefinition _parent;
    private readonly CountryState _country;
    private readonly RegionDefinition _region;
    private readonly RegionState _local;
    private readonly RegionPrice _price;
    private readonly GovernmentForm _current;
    private readonly ConstitutionalRules _rules;
    private readonly ImmutableArray<string> _places;
    private readonly string? _federalPartner;
    private readonly int _volunteers;
    private readonly double _compensation;

    public FoundingOptions Offer { get; }

    public FoundingMarket(Scenario opening, WorldState world, RegionPrice price, ImmutableArray<string> places)
    {
        _scenario = opening.At(world);
        _world = world;
        _price = price;
        _places = places;
        _parent = _scenario.Countries.FirstOrDefault(c => c.Regions.Any(r => r.Id == price.Id)) ??
            throw new InvalidOperationException("Region už neexistuje.");
        _country = world.Countries.First(c => c.Id == _parent.Id);
        _region = _parent.Regions.First(r => r.Id == price.Id);
        _local = world.Regions.First(r => r.Id == price.Id);
        if (_country.Institutions is not { HasState: true } institutions || world.Security is not { } security)
            throw new InvalidOperationException("V této zemi není funkční státní správa.");
        _current = FoundingCatalog.Current(_parent, institutions);
        _rules = institutions.Government?.Charter ?? _parent.Charter!;
        var order = world.Constitution?.Order;
        var title = _scenario.History?.Territories.GetValueOrDefault(_parent.Id);
        var regionTitle = _scenario.History?.Territories.GetValueOrDefault(price.Id);
        var dependent = regionTitle is { Sovereign: not null } && regionTitle.Sovereign == _parent.Id &&
            regionTitle.Status != "Sovereign government";
        var voters = DisplacementLedger.PresenceChanges(security, world.Migration);
        var people = Math.Max(0, _region.Population + voters.GetValueOrDefault(price.Id));
        var population = _country.Development?.Observation.Population ??
            _parent.Regions.Sum(r => r.Population + voters.GetValueOrDefault(r.Id));
        var share = Math.Clamp((double)people / Math.Max(1, population), 0, 1);
        var outputShare = _region.MonthlyOutputMillions / Math.Max(.001, _parent.Regions.Sum(r => r.MonthlyOutputMillions));
        var capital = _scenario.CapitalRegions?.Contains(price.Id) == true;
        var isolated = price.ExternalNeighbours == 0 && price.Port is not ("ocean" or "landing");
        var administration = security.Administration?.FirstOrDefault(a => a.RegionId == price.Id);
        var activeBattle = security.Disputes.SelectMany(d => d.Battles)
            .Any(b => b.RegionId == price.Id && b.ClosedOn == null && !b.Suspended && b.CeasefireUntil == null);
        var atWar = security.Disputes.Any(d => (d.SideA == _parent.Id || d.SideB == _parent.Id)
            && d.WarSince != null && d.PeaceOn == null);
        var conflict = security.Occupations?.Any(o => o.RegionId == price.Id) == true ||
            security.ContestedControl?.Any(o => o.RegionId == price.Id) == true || activeBattle;
        var denied = _parent.Regions.Length < 2 ? "Původní zemi musí zůstat alespoň jeden region." :
            people < 10000 || population - people < 10000 ? "Oběma zemím musí zůstat alespoň 10 000 obyvatel." :
            world.PlayerStates?.Protected(_parent.Id) == true ? "Z hráčského státu nelze koupit další odtržení." :
            world.PlayerStates?.Reserved(_parent.Id) == true ? "V této zemi už probíhá příprava odtržení." :
            world.PlayerStates?.States.Any(p => p.Parent == _parent.Id && p.Status == "Founded" &&
                world.Date.DayNumber - p.Effective.DayNumber < 365) == true ? "Od posledního placeného odtržení musí uplynout rok." :
            (order?.Status(_parent.Id)?.Sovereign ?? (title == null || title.Status == "Sovereign government")) == false ?
                "Svrchovanost původní země není vyřešena." :
            administration != null && (administration.Administrator != _parent.Id || administration.AccountingAuthority != _parent.Id ||
                administration.Sovereign != null && administration.Sovereign != _parent.Id) ?
                "Region je pod jinou správou nebo má sporný právní status." :
            conflict ? "V regionu probíhají boje nebo se o něj vede spor." :
            order?.Ballots?.Any(b => b.Region == price.Id && b.Active && b.Stage != "Ratified") == true ?
                "Právě se rozhoduje o postavení tohoto regionu." : null;

        var local = _country.Politics?.Regions.FirstOrDefault(r => r.Id == price.Id);
        var axes = institutions.Practice.Axes;
        var movement = order?.Movements.FirstOrDefault(m => m.Region == price.Id && m.Parent == _parent.Id);
        var vote = order?.Ballots?.FirstOrDefault(b => b.Region == price.Id && b.Stage == "Ratified" && b.Recipient == null)?.Vote;
        // A paid independence campaign supplies an organized local initiative.
        // Never overwrite a real ballot. Absent polling, model an electoral
        // mandate from representation, turnout, fiscal stakes and local strain.
        var fiscalGap = Math.Clamp(outputShare / Math.Max(share, .001) - 1, -.8, 1.5);
        var support = vote != null ? 100d * vote.Yes / Math.Max(1, vote.Yes + vote.No) :
            Math.Clamp(46 + .08 * axes.Competition + .08 * axes.Decentralization + 6 * fiscalGap +
            .13 * (55 - _local.Satisfaction) + .1 * (50 - _country.GovernmentSupport) +
            (local?.Council != null ? 3 : 0) + (movement?.Support ?? 0) * .18, 5, 95);
        var turnout = vote != null ? 100d * vote.Cast / Math.Max(1, vote.Electorate) :
            Math.Clamp(local is { Turnout: > 0 } ? local.Turnout : 48 + .18 * axes.Competition + .10 * axes.CivilLiberties, 0, 100);
        var garrison = LocalTroops(security, _parent.Id, price.Id);
        var loyalty = institutions.Government?.ArmyLoyalty ?? axes.CivilianControl;
        var ambition = institutions.Government?.OfficerAmbition ?? 100 - loyalty;
        var readiness = .42 * (100 - loyalty) + .24 * ambition + .24 * support + .10 * (100 - _country.GovernmentSupport);
        _volunteers = (int)Math.Floor(garrison * Math.Clamp((readiness - 29) / 85, 0, .60));
        _compensation = Math.Max(0, .025 * _local.NominalOutput * 12);
        var home = _country.Budget;
        var funds = (home?.Cash - home?.StabilizationFund ?? 0) * share;
        var partners = Neighbours().Where(id => id != _parent.Id &&
            !security.Disputes.Any(d => d.Opposes(_parent.Id, id)) && !PlayerProtection.National(world, id))
            .Select(id => (Country: world.Countries.First(c => c.Id == id),
                Relations: AccessModel.Affinity(_scenario, world, id, _parent.Id)))
            .Where(x => x.Country.Institutions?.HasState == true && order?.Status(x.Country.Id)?.Lost != true)
            .OrderByDescending(x => x.Relations).ThenBy(x => x.Country.Id, StringComparer.Ordinal).ToArray();
        _federalPartner = partners.FirstOrDefault(p => p.Relations >= 40 && p.Country.GovernmentSupport > 50 &&
            !atWar && world.Constitution?.Federations.Any(f => f.Members.Contains(p.Country.Id)) != true).Country?.Id;
        var mediation = partners.FirstOrDefault(p => p.Relations >= 0 && Math.Abs(p.Relations) <= 55).Country?.Id;
        var sponsor = partners.FirstOrDefault(p => p.Relations > -55 && p.Country.GovernmentSupport >= 45 &&
            security.Defense.Any(d => d.CountryId == p.Country.Id && d.ActivePersonnel >= Math.Max(1000, garrison) &&
                d.Readiness >= 35)).Country?.Id;
        var peace = order?.Ballots?.Any(b => b.Region == price.Id && b.PeaceSettlement && b.Stage == "Ratified") == true;
        var fragmentation = institutions.Government?.Authority == RegimeState.Collapse ||
            _country.PublicAccounts is { MonthsLate: >= 2 } fiscal && fiscal.WageDelay(BudgetChapter.Administration) > .5;
        var treaty = vote != null || support >= 56 && !atWar &&
            .36 * support + .32 * axes.Competition + .16 * axes.Decentralization + .16 * (100 - _country.GovernmentSupport)
            - 50 * outputShare - (capital ? 14 : 0) >= 48;
        string? Obstacle(string id) => id switch
        {
            "vote" when support < 55 || turnout < 50 => "Chybí podpora 55 % hlasujících nebo účast 50 %.",
            "unilateral" when support <= 50 || local?.Council == null && axes.Decentralization < 35 =>
                "Místní správa zatím nemá většinu nebo dost pravomocí.",
            "treaty" when !treaty => "Ústřední vláda dosud nesouhlasí s rozdělením území.",
            "federation" when _rules.Structure != StateStructure.Federal || !treaty || vote == null =>
                "Je třeba ratifikovaný odchod členské země federace.",
            "buyout" when !treaty || funds < _compensation * .2 || _compensation <= 0 =>
                "Chybí dohoda nebo volné peníze na první splátku vyrovnání.",
            "decolonization" when !dependent || !treaty => "Vyžaduje souhlas se vznikem státu na závislém území.",
            "mediation" when mediation == null || !treaty => "Chybí schválená dohoda s neutrálním prostředníkem.",
            "guarantee" when sponsor == null || support < 50 => "Žádná dostupná mocnost nepřijala podmínky ochrany.",
            "peace" when !peace => "Chybí ratifikovaná mírová dohoda o nezávislosti.",
            "coup" when _volunteers < 50 => "V místě není dost vojáků ochotných podpořit převrat.",
            "uprising" when movement is not { Control: >= 50, Phase: "Insurgency" } || support < 50 =>
                "Povstalci neovládají správní centrum s podporou místní většiny.",
            "collapse" when !fragmentation || _local.Community?.LocalReceipts is not > 0 =>
                "Ústřední moc stále funguje nebo místní úřady nevybírají daně.",
            _ => null
        };
        var routes = FoundingCatalog.Routes.Select(r => new RouteOffer(r.Id, r.Name, r.Premium(price.Credits),
            Math.Clamp(r.Risk + (atWar && !r.Consensual ? 1 : 0), 0, 4), r.Summary, r.Requirement, r.Effect,
            Obstacle(r.Id), r.Id switch { "guarantee" => sponsor, "mediation" => mediation, _ => null })).ToImmutableArray();
        var forms = FoundingCatalog.Forms.Select(f =>
        {
            var model = f.Id == _current.Id ? _current : f;
            return new CharterOffer(model, DefaultCharter(model), model.Premium(price.Credits, _current),
                model.Distance(_current), model.Id == "rotating" && !CanRotate() ?
                    "Rotace koruny vyžaduje dohodu s další monarchií." : null);
        }).ToImmutableArray();
        var stamp = FormattableString.Invariant($"{FoundingCatalog.Version}/{_parent.Id}/{_current.Id}/{_rules.Executive}/{_rules.Head}/{_current.Crown}/{_rules.HeadPower}/{capital}/{isolated}");
        Offer = new(_parent.Id, _parent.Name, price.Id, _region.Name, world.Date, FoundingCatalog.EffectiveOn(world.Date), stamp,
            denied, price, _parent.CurrencyId, share, outputShare, support, turnout, garrison, capital, isolated,
            _federalPartner, routes, forms);
    }

    private IEnumerable<string> Neighbours()
    {
        var regions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in _scenario.Security?.FormationNetwork?.Links ?? [])
        {
            if (link.SeaCrossing || link.FleetOnly || link.BorderKm is not > 0) continue;
            if (link.From == _region.Id) regions.Add(link.To);
            if (link.To == _region.Id) regions.Add(link.From);
        }
        foreach (var c in _scenario.Countries)
            if (c.Regions.Any(r => regions.Contains(r.Id))) yield return c.Id;
    }

    internal static int LocalTroops(SecurityState security, string parent, string region) =>
        security.Defense.FirstOrDefault(x => x.CountryId == parent)?.Composition is { } roster
            ? ArmyFormations.For(roster).Where(g => g.Branch == MilitaryBranch.Land &&
                g.RegionId == region && g.Mission == null && g.Movement == null && g.EquipmentPurchaseId == null)
                .Sum(g => g.Personnel) : 0;
}
