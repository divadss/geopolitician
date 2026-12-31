using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Reuse a tariff schedule only while the participating governments are unchanged.
internal sealed class CustomsUnion
{
    internal readonly record struct Preference(string? Name, double IndustrialReduction, double PrimaryReduction);
    private sealed record Schedule(HashSet<string> Members, HashSet<string> Former, HashSet<string> ExitAgreements,
        string[] Authority, int[][] Groups, OpeningTariffs?[] Anchors, Preference[,] Agreements)
    {
        public bool Matches(EconomicBloc bloc, EuropeanUnion? union) =>
            Members.SetEquals(bloc.Members) && Former.SetEquals(bloc.Former) &&
            Former.All(id => ExitAgreements.Contains(id) == (union?.Countries.GetValueOrDefault(id)?.ExitAgreement == true));
    }
    private readonly Scenario _scenario;
    private readonly Schedule _opening;
    private Schedule? _recent;
    private readonly Dictionary<string, int> _index;
    private readonly int _seed;

    public CustomsUnion(Scenario scenario)
    {
        _scenario = scenario;
        _seed = scenario.EventSeed;
        var ids = scenario.Countries.Select(c => c.Id).ToArray();
        _index = ids.Select((id, i) => (id, i)).ToDictionary();
        _opening = Build(Members("EU"), [], null);
    }

    private HashSet<string> Members(string id) => [.. _scenario.History?.Organizations.FirstOrDefault(o => o.Id == id)?.Members ?? []];

    private Schedule Build(HashSet<string> eu, HashSet<string> former, EuropeanUnion? union)
    {
        var exits = former.Where(id => union?.Countries.GetValueOrDefault(id)?.ExitAgreement == true).ToHashSet();
        var ids = _scenario.Countries.Select(c => c.Id).ToArray();
        var catalog = _scenario.History?.Europe;
        bool Area(string id) => eu.Contains(id) || id is "ISL" or "NOR" or "LIE";
        var customsPair = !eu.Contains("CZE") && !eu.Contains("SVK") && !former.Contains("CZE") && !former.Contains("SVK");
        string[] authority = [.. ids.Select(id => eu.Contains(id) ? "EU" : _scenario.Id == "world-2000" && SouthernAfrica.Sacu(id) ? "SACU" : customsPair && id is "CZE" or "SVK" ? "CZ-SK" : id)];
        int[][] groups = [.. Enumerable.Range(0, ids.Length).GroupBy(i => authority[i]).Select(g => g.ToArray())];
        OpeningTariffs?[] anchors = [.. authority.Select(id => _scenario.Tariffs.GetValueOrDefault(id switch
        {
            "EU" => "EUU", "SACU" => "ZAF", "CZ-SK" => "CZE", _ => id
        }))];
        var agreements = new Preference[ids.Length, ids.Length];
        for (var i = 0; i < ids.Length; i++)
            for (var j = 0; j < ids.Length; j++)
            {
                var a = ids[i];
                var b = ids[j];
                var partner = eu.Contains(a) ? b : eu.Contains(b) ? a : null;
                agreements[i, j] = authority[i] == authority[j] ? new(authority[i], 1, 1)
                    : Area(a) && Area(b) ? new("EEA", 1, .2)
                    : partner != null && former.Contains(partner) ?
                        exits.Contains(partner) ? new("EU trade agreement", .9, 0) : default
                    : partner != null && catalog?.CustomsPartners.Contains(partner) == true ? new("EU–Türkiye", 1, 0)
                    : partner != null && catalog?.EuropeAgreements.Contains(partner) == true
                        ? new("Europe Agreement", eu.Contains(a) ? 1 : .9, 0)
                    : default;
            }
        return new(eu, former, exits, authority, groups, anchors, agreements);
    }

    public CustomsMonth Review(WorldState opening, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var countries = opening.Countries;
        var reports = new CustomsReport[countries.Length];
        var pressures = new double[countries.Length];
        var union = opening.Blocs?.FirstOrDefault(b => b.Id == "EU");
        var schedule = _opening;
        if (union != null && !_opening.Matches(union, opening.Europe))
            schedule = _recent is { } previousSchedule && previousSchedule.Matches(union, opening.Europe)
                ? previousSchedule : _recent = Build([.. union.Members], [.. union.Former], opening.Europe);
        var authority = schedule.Authority;
        var groups = schedule.Groups;
        var agreements = schedule.Agreements;
        var anchors = schedule.Anchors;
        EuropeanDecision? vote = null;
        var eftaBloc = opening.Blocs?.FirstOrDefault(b => b.Id == "EFTA");
        if (eftaBloc is { Former.Length: > 0 })
        {
            agreements = (Preference[,])agreements.Clone();
            foreach (var id in eftaBloc.Former)
            {
                if (!_index.TryGetValue(id, out var i)) continue;
                for (var j = 0; j < countries.Length; j++)
                    if (agreements[i, j].Name == "EEA") agreements[i, j] = agreements[j, i] = default;
            }
        }
        var asean = OrganizationPolicy.Roster(_scenario, opening, "ASEAN");
        var mercosur = OrganizationPolicy.Roster(_scenario, opening, "MERCOSUR");
        var efta = OrganizationPolicy.Roster(_scenario, opening, "EFTA");
        var wto = OrganizationPolicy.Roster(_scenario, opening, "WTO");
        var partner = opening.Organizations?.EftaPartner;
        if (asean.Count > 1 || partner != null)
        {
            if (ReferenceEquals(agreements, schedule.Agreements)) agreements = (Preference[,])agreements.Clone();
            var reduction = OrganizationPolicy.AseanReduction(_scenario.Start, date.AddMonths(-1));
            foreach (var a in asean.Where(_index.ContainsKey))
                foreach (var b in asean.Where(_index.ContainsKey))
                    if (a != b) agreements[_index[a], _index[b]] = new("ASEAN", reduction, reduction / 2);
            if (partner != null && _index.TryGetValue(partner, out var p))
                foreach (var member in efta.Where(_index.ContainsKey))
                    agreements[p, _index[member]] = agreements[_index[member], p] = new("EFTA", .5, .15);
        }
        // Use the effective roster for both opening schedules and newly
        // negotiated treaties. A delegated tariff area can use a preference
        // only if all its constituents have signed it. Never stack discounts.
        HashSet<string>? barriers = null;
        void Apply(Preference preference, HashSet<string> members)
        {
            if (members.Count < 2) return;
            barriers ??= RegionalTrade.Barriers(_scenario, opening);
            var active = members.Where(_index.ContainsKey).Select(id => _index[id]).ToHashSet();
            foreach (var group in groups)
                if (group.Length > 1 && !group.All(active.Contains)) active.ExceptWith(group);
            foreach (var i in active)
                foreach (var j in active)
                {
                    if (i >= j || authority[i] == authority[j] ||
                        barriers.Contains(BilateralDiplomacy.Key(countries[i].Id, countries[j].Id))) continue;
                    var old = agreements[i, j];
                    if (old.IndustrialReduction >= preference.IndustrialReduction &&
                        old.PrimaryReduction >= preference.PrimaryReduction && old.Name != "EEA") continue;
                    if (ReferenceEquals(agreements, schedule.Agreements)) agreements = (Preference[,])agreements.Clone();
                    agreements[i, j] = agreements[j, i] = new Preference(preference.Name,
                        Math.Max(old.IndustrialReduction, preference.IndustrialReduction),
                        Math.Max(old.PrimaryReduction, preference.PrimaryReduction));
                }
        }
        foreach (var organization in _scenario.History?.Organizations ?? [])
            if (organization.Preference is { } terms)
                Apply(new(organization.Id, terms.IndustrialRelief, terms.PrimaryRelief), organization.Id switch
                {
                    "MERCOSUR" => mercosur,
                    "EFTA" => efta,
                    _ => OrganizationPolicy.Roster(_scenario, opening, organization.Id)
                });
        foreach (var bloc in opening.Blocs ?? [])
            if (bloc.Dissolved == null && bloc.Treaty is { New: true } charter && charter.SignedOn <= opening.Date)
                Apply(new(bloc.Label, charter.IndustrialRelief, charter.PrimaryRelief),
                    OrganizationPolicy.Roster(_scenario, opening, bloc.Id));
        if (opening.Constitution is { Federations.Length: > 0 } changes)
        {
            authority = [.. authority];
            foreach (var federation in changes.Federations)
                foreach (var member in federation.Members)
                    authority[_index[member]] = federation.Id;
            groups = [.. Enumerable.Range(0, countries.Length).GroupBy(i => authority[i]).Select(g => g.ToArray())];
            agreements = (Preference[,])agreements.Clone();
            // A federal government keeps only preferences shared by all its members.
            foreach (var group in groups.Where(g => authority[g[0]] != schedule.Authority[g[0]]))
                for (var j = 0; j < countries.Length; j++)
                {
                    if (authority[j] == authority[group[0]]) continue;
                    var common = agreements[group[0], j];
                    if (group.Any(i => agreements[i, j] != common)) common = default;
                    foreach (var i in group) agreements[i, j] = agreements[j, i] = common;
                }
        }
        foreach (var group in groups)
        {
            var pressure = group.Average(i => TradeDiplomacy.Pressure(countries[i]));
            var sameAnchor = group.All(i => anchors[i] == anchors[group[0]]);
            var baseline = sameAnchor ? anchors[group[0]] : null;
            var freedom = group.Average(i => countries[i].Institutions?.Practice.Axes.Economic.Trade ?? 60);
            var estimated = .015 + .16 * (1 - freedom / 100);
            var industrial = group.Average(i => anchors[i]?.Manufactures?.Rate ?? estimated);
            var primary = group.Average(i => anchors[i]?.Primary?.Rate ?? estimated * 1.15);
            var previous = group.Select(i => countries[i].EconomyReport?.Customs).Where(r => r?.Authority == authority[group[0]])
                .Select(r => r!.PolicyAdjustment).DefaultIfEmpty().Average();
            var adjustment = previous;
            if (date.Month is 1 or 7 && group.All(i => countries[i].EconomyReport != null))
            {
                var target = Math.Clamp((pressure - .48) * .10, -.025, .055);
                var proposal = previous + Math.Clamp(target - previous, -.01, .01);
                if (authority[group[0]] == "EU" && opening.Europe is { } europe)
                {
                    // A Commission proposal needs 62 of 87 votes in the opening Council.
                    int Votes(int i) => europe.Countries[countries[i].Id].CouncilVotes;
                    var against = group.Where(i =>
                    {
                        var preference = Math.Clamp((TradeDiplomacy.Pressure(countries[i]) - .48) * .10, -.025, .055);
                        return Math.Abs(preference - proposal) > Math.Abs(preference - previous) + .002;
                    }).ToArray();
                    var total = group.Sum(Votes);
                    var yes = total - against.Sum(Votes);
                    var approved = yes * 87 >= total * 62;
                    vote = new(date, approved ? "Common tariff approved" : "Common tariff proposal rejected",
                        yes, total, 0, 0, [.. against.Select(i => countries[i].Id)]);
                    if (approved) adjustment = proposal;
                }
                else adjustment = proposal;
            }
            if (group.Any(i => wto.Contains(countries[i].Id)))
                adjustment = Math.Min(.015, adjustment);
            foreach (var i in group)
            {
                pressures[i] = pressure;
                reports[i] = new(authority[i], industrial, primary, baseline?.Manufactures?.Year,
                    baseline?.Primary?.Year, adjustment, []);
            }
        }
        // Coordinate the external schedule without treating the internal preference as duty free.
        var externalMembers = mercosur.Where(_index.ContainsKey).Select(id => _index[id]).Where(i => authority[i] == countries[i].Id).ToArray();
        if (externalMembers.Length > 1)
        {
            var industrial = externalMembers.Average(i => reports[i].Manufactures);
            var primary = externalMembers.Average(i => reports[i].Primary);
            var adjustment = externalMembers.Average(i => reports[i].PolicyAdjustment);
            foreach (var i in externalMembers)
                reports[i] = reports[i] with { Manufactures = industrial, Primary = primary, PolicyAdjustment = adjustment };
        }
        var disputes = TradeDiplomacy.Review(opening, date, events, _index, authority, pressures, _seed);
        var bySide = disputes.SelectMany(d => new[] { (authority[_index[d.Initiator]], d),
            (authority[_index[d.Respondent]], d) }).ToLookup(p => p.Item1, p => p.d);
        for (int i = 0; i < countries.Length; i++)
            reports[i] = reports[i] with { Disputes = [.. bySide[authority[i]]] };
        var result = new CustomsMonth(reports, agreements, disputes, _index) { TradeVote = vote };
        foreach (var remedy in OrganizationPolicy.Remedies(_scenario, opening))
            result.ApplyRemedy(_index[remedy.Country], _index[remedy.Partner!], remedy.Decision);
        return result;
    }
}

internal sealed class CustomsMonth
{
    private readonly CustomsUnion.Preference[,] _agreements;
    private readonly Dictionary<(string, string), (string Sector, double Rate)> _additional = [];
    // Most supplier bids use the same ordinary schedule for their buyer.
    // Assess it once per close. Tariff disputes and awards still apply per pair.
    private readonly IndustrialDuties[] _ordinary;
    public CustomsReport[] Reports { get; }
    public EuropeanDecision? TradeVote { get; init; }

    internal CustomsMonth(CustomsReport[] reports, CustomsUnion.Preference[,] agreements,
        List<TariffDispute> disputes, Dictionary<string, int> index)
    {
        Reports = reports;
        _agreements = agreements;
        _ordinary = new IndustrialDuties[reports.Length];
        for (var i = 0; i < reports.Length; i++)
            _ordinary[i] = Assess(reports[i], default, default, 0, null);
        foreach (var d in disputes)
        {
            var a = reports[index[d.Initiator]].Authority;
            var b = reports[index[d.Respondent]].Authority;
            _additional[(a, b)] = (d.Sector, d.Surcharge);
            _additional[(b, a)] = (d.CounterSector, d.CounterDuty);
        }
    }

    private readonly Dictionary<(int Buyer, int Seller), double> _remedies = [];

    internal void ApplyRemedy(int buyer, int seller, string decision) =>
        _remedies[(buyer, seller)] = decision == "Compensation" ? -.01 : .02;

    public (IndustrialDuties Rates, string? Agreement) Quote(int buyer, int seller, IndustrialDuties? assessed = null)
    {
        var report = Reports[buyer];
        if (report.Authority == Reports[seller].Authority) return (default, report.Authority);
        var deal = _agreements[buyer, seller];
        var penalty = _additional.Count == 0 ? default : _additional.GetValueOrDefault((report.Authority, Reports[seller].Authority));
        var remedy = _remedies.Count == 0 ? 0 : _remedies.GetValueOrDefault((buyer, seller));
        if (deal.Name == null && deal.IndustrialReduction == 0 && penalty.Rate == 0 && remedy == 0)
            return (_ordinary[buyer], null);
        return (Assess(report, deal, penalty, remedy, assessed), deal.Name);
    }

    // Opening customs receipts can include other border charges beyond the
    // industrial tariff. Keep only the residual on these goods. A preference
    // applies to both components and the invoice is settled exactly once.
    internal IndustrialDuties MerchandiseRates(int buyer, int seller, double levy)
    {
        var rates = Quote(buyer, seller).Rates;
        var schedule = Reports[buyer].Manufactures;
        if (levy <= schedule || rates.Average <= 0) return rates;
        var residual = (levy - schedule) * (1 - _agreements[buyer, seller].IndustrialReduction);
        return new(rates.Machinery + residual, rates.Electronics + residual,
            rates.Metals + residual, rates.Vehicles + residual);
    }

    private static IndustrialDuties Assess(CustomsReport report, CustomsUnion.Preference deal,
        (string? Sector, double Rate) penalty, double remedy, IndustrialDuties? assessed)
    {
        var rate = Math.Max(0, report.Manufactures + report.PolicyAdjustment) * (1 - deal.IndustrialReduction);
        // The U.S. import return already includes preferences. Keep simulated
        // changes and dispute surcharges, but do not grant the preference twice.
        double Sector(string name, double weight, double? observed)
        {
            var applied = observed != null && deal.Name == "NAFTA"
                ? Math.Max(0, observed.Value + report.PolicyAdjustment * (1 - deal.IndustrialReduction) * weight)
                : rate * weight;
            return Math.Clamp(applied + (penalty.Sector == name ? penalty.Rate : 0) + remedy, 0, 1);
        }
        return new(Sector("Machinery", .9, assessed?.Machinery), Sector("Electronics", .75, assessed?.Electronics),
            Sector("Metals", 1.35, assessed?.Metals), Sector("Vehicles", 1.45, assessed?.Vehicles));
    }

    public double Primary(int buyer, int seller, bool energy)
    {
        var r = Reports[buyer];
        if (r.Authority == Reports[seller].Authority) return 0;
        return Math.Clamp((r.Primary + r.PolicyAdjustment) * (energy ? .55 : 1.45) *
            (1 - _agreements[buyer, seller].PrimaryReduction), 0, 1);
    }
}
