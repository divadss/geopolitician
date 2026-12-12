using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Membership is the opening roster. The simulation does not assume future accessions.
internal sealed class CustomsUnion
{
    internal readonly record struct Preference(string? Name, double IndustrialReduction, double PrimaryReduction);
    private readonly string[] _authority;
    private readonly Preference[,] _agreements;
    private readonly OpeningTariffs?[] _anchors;
    private readonly Dictionary<string, int> _index;
    private readonly int _seed;
    private readonly int[][] _groups;

    public CustomsUnion(Scenario scenario)
    {
        _seed = scenario.EventSeed;
        var ids = scenario.Countries.Select(c => c.Id).ToArray();
        _index = ids.Select((id, i) => (id, i)).ToDictionary();
        HashSet<string> Members(string id) => [.. scenario.History?.Organizations.FirstOrDefault(o => o.Id == id)?.Members ?? []];
        var eu = Members("EU");
        var efta = Members("EFTA");
        var mercosur = Members("MERCOSUR");
        static bool Nafta(string id) => id is "MEX" or "CAN" or "USA";
        bool Area(string id) => eu.Contains(id) || id is "ISL" or "NOR" or "LIE";
        _authority = [.. ids.Select(id => eu.Contains(id) ? "EU" : id is "CZE" or "SVK" ? "CZ-SK" : id)];
        _groups = [.. Enumerable.Range(0, ids.Length).GroupBy(i => _authority[i]).Select(g => g.ToArray())];
        _anchors = [.. _authority.Select(id => scenario.Tariffs.GetValueOrDefault(id switch
        {
            "EU" => "EUU", "CZ-SK" => "CZE", _ => id
        }))];
        _agreements = new Preference[ids.Length, ids.Length];
        for (var i = 0; i < ids.Length; i++)
            for (var j = 0; j < ids.Length; j++)
            {
                var a = ids[i];
                var b = ids[j];
                _agreements[i, j] = _authority[i] == _authority[j] ? new(_authority[i], 1, 1)
                    : Nafta(a) && Nafta(b) ? new("NAFTA", .92, .65)
                    : efta.Contains(a) && efta.Contains(b) ? new("EFTA", 1, .2)
                    : Area(a) && Area(b) ? new("EEA", 1, .2)
                    : mercosur.Contains(a) && mercosur.Contains(b) ? new("MERCOSUR", .9, .7)
                    : default;
            }
    }

    public CustomsMonth Review(WorldState opening, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var countries = opening.Countries;
        var reports = new CustomsReport[countries.Length];
        var pressures = new double[countries.Length];
        var authority = _authority;
        var groups = _groups;
        var agreements = _agreements;
        foreach (var bloc in opening.Blocs ?? [])
        {
            if (bloc.Former.IsEmpty || bloc.Id is not ("EU" or "EFTA" or "MERCOSUR")) continue;
            if (ReferenceEquals(authority, _authority)) authority = [.. _authority];
            if (ReferenceEquals(agreements, _agreements)) agreements = (Preference[,])_agreements.Clone();
            foreach (var id in bloc.Former)
            {
                if (!_index.TryGetValue(id, out var i)) continue;
                if (authority[i] == bloc.Id) authority[i] = id;
                for (var j = 0; j < countries.Length; j++)
                    if (agreements[i, j].Name == bloc.Id || bloc.Id is "EU" or "EFTA" && agreements[i, j].Name == "EEA")
                        agreements[i, j] = agreements[j, i] = default;
            }
            groups = [.. Enumerable.Range(0, countries.Length).GroupBy(i => authority[i]).Select(g => g.ToArray())];
        }
        if (opening.Constitution is { Federations.Length: > 0 } changes)
        {
            authority = [.. authority];
            foreach (var federation in changes.Federations)
                foreach (var member in federation.Members)
                    authority[_index[member]] = federation.Id;
            groups = [.. Enumerable.Range(0, countries.Length).GroupBy(i => authority[i]).Select(g => g.ToArray())];
            agreements = (Preference[,])agreements.Clone();
            // A federal government keeps only preferences shared by all its members.
            foreach (var group in groups.Where(g => authority[g[0]] != _authority[g[0]]))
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
            // Decisions are joint within a customs union, with equal votes of its governments.
            var pressure = group.Average(i => TradeDiplomacy.Pressure(countries[i]));
            var sameAnchor = group.All(i => _anchors[i] == _anchors[group[0]]);
            var baseline = sameAnchor ? _anchors[group[0]] : null;
            var freedom = group.Average(i => countries[i].Institutions?.Practice.Axes.Economic.Trade ?? 60);
            var estimated = .015 + .16 * (1 - freedom / 100);
            var industrial = group.Average(i => _anchors[i]?.Manufactures?.Rate ?? estimated);
            var primary = group.Average(i => _anchors[i]?.Primary?.Rate ?? estimated * 1.15);
            var previous = group.Average(i => countries[i].EconomyReport?.Customs?.PolicyAdjustment ?? 0);
            var adjustment = previous;
            if (date.Month is 1 or 7 && group.All(i => countries[i].EconomyReport != null))
            {
                var target = Math.Clamp((pressure - .48) * .10, -.025, .055);
                adjustment += Math.Clamp(target - previous, -.01, .01);
            }
            foreach (var i in group)
            {
                pressures[i] = pressure;
                reports[i] = new(authority[i], industrial, primary, baseline?.Manufactures?.Year,
                    baseline?.Primary?.Year, adjustment, []);
            }
        }
        var disputes = TradeDiplomacy.Review(opening, date, events, _index, authority, pressures, _seed);
        var bySide = disputes.SelectMany(d => new[] { (authority[_index[d.Initiator]], d),
            (authority[_index[d.Respondent]], d) }).ToLookup(p => p.Item1, p => p.d);
        for (int i = 0; i < countries.Length; i++)
            reports[i] = reports[i] with { Disputes = [.. bySide[authority[i]]] };
        return new(reports, agreements, disputes, _index);
    }
}

internal sealed class CustomsMonth
{
    private readonly CustomsUnion.Preference[,] _agreements;
    private readonly Dictionary<(string, string), (string Sector, double Rate)> _additional = [];
    public CustomsReport[] Reports { get; }

    internal CustomsMonth(CustomsReport[] reports, CustomsUnion.Preference[,] agreements,
        List<TariffDispute> disputes, Dictionary<string, int> index)
    {
        Reports = reports;
        _agreements = agreements;
        foreach (var d in disputes)
        {
            var a = reports[index[d.Initiator]].Authority;
            var b = reports[index[d.Respondent]].Authority;
            _additional[(a, b)] = (d.Sector, d.Surcharge);
            _additional[(b, a)] = (d.CounterSector, d.CounterDuty);
        }
    }

    public (IndustrialDuties Rates, string? Agreement) Quote(int buyer, int seller)
    {
        var report = Reports[buyer];
        if (report.Authority == Reports[seller].Authority) return (default, report.Authority);
        var deal = _agreements[buyer, seller];
        var penalty = _additional.GetValueOrDefault((report.Authority, Reports[seller].Authority));
        var rate = Math.Max(0, report.Manufactures + report.PolicyAdjustment) * (1 - deal.IndustrialReduction);
        double Sector(string name, double weight) =>
            Math.Min(1, rate * weight + (penalty.Sector == name ? penalty.Rate : 0));
        // Weighted coefficients preserve the MFN anchor at the reference mix.
        return (new(Sector("Machinery", .9), Sector("Electronics", .75), Sector("Metals", 1.35),
            Sector("Vehicles", 1.45)), deal.Name);
    }

    public double Primary(int buyer, int seller, bool energy)
    {
        var r = Reports[buyer];
        if (r.Authority == Reports[seller].Authority) return 0;
        return Math.Clamp((r.Primary + r.PolicyAdjustment) * (energy ? .55 : 1.45) *
            (1 - _agreements[buyer, seller].PrimaryReduction), 0, 1);
    }
}
