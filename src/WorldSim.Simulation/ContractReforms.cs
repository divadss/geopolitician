using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A voluntary transfer of powers is independent of the emergency suspension of public offices.
internal static class ContractReforms
{
    internal const double Minimal = .65;
    private const double PollThreshold = .85;

    internal static Manifesto Platform(Manifesto source, bool stateless) => source with
    {
        StateScope = stateless ? 0 : 16,
        Market = stateless ? 98 : 88,
        Taxes = stateless ? 0 : 16,
        Welfare = stateless ? 10 : 24,
        Liberties = 91,
        Devolution = stateless ? 98 : 84,
        Defence = stateless ? 20 : 43
    };

    internal static double Share(CountryState? c, string region)
    {
        var s = c?.Institutions;
        if (s == null || s.SuspendedPractice != null) return 0;
        return Math.Max(s.ContractReform?.Progress ?? 0, s.RegionalContracts?.GetValueOrDefault(region)?.Progress ?? 0);
    }

    internal static double IncomeFactor(CountryState? c, string region)
    {
        if (c?.Institutions?.HasState == false) return 0;
        // The national reduction is already incorporated in the published income tax rate.
        var national = c?.Institutions?.ContractReform?.Progress ?? 0;
        return (1 - Share(c, region)) / Math.Max(.00001, 1 - national);
    }

    private static bool Advocate(PoliticalParty p) => p.Admitted &&
        p.Program is { StateScope: <= 20, Liberties: >= 60, Market: >= 70 };

    internal static WorldState Close(WorldState world, int seed)
    {
        var events = world.Events.ToBuilder();
        var countries = world.Countries.ToBuilder();
        for (var i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            if (c.Institutions is not { HasState: true } s || c.Politics is not { } life ||
                s.ContractReform == null && s.RegionalContracts == null && !life.Parties.Any(Advocate)) continue;
            countries[i] = Review(c, world.Date, seed, events);
        }
        return world with { Countries = countries.MoveToImmutable(), Events = events.ToImmutable() };
    }

    internal static CountryState Review(CountryState c, DateOnly date, int seed, ImmutableArray<WorldEvent>.Builder events)
    {
        if (c.Institutions is not { HasState: true, SuspendedPractice: null } s || c.Politics is not { } life)
            return c;
        var a = s.Practice.Axes;
        var assembly = c.Assembly;
        var lead = life.Parties.FirstOrDefault(p => p.Id == PoliticalMonth.IncumbentId(c));
        var authorized = assembly is { Caretaker: false, Pending: null, Provisional: false, ConfidenceLostOn: null }
            && s.Transition == null && s.Government is not { Suspended: true } && s.Government?.Programme == null
            && a.Competition >= 45 && a.CivilLiberties >= 45 && c.ElectionCycle?.ReviewOn == null;
        var administration = c.Society?.Administration ?? 0;
        var labour = life.Power.Blocs.Where(b => b.Name is "Trade unions" or "Civil service" or "Bureaucracy")
            .Sum(b => b.Influence * (1 - b.Loyalty / 100));
        var staff = (c.Budget?.PublicConsumption ?? 0) / Math.Max(.001, c.Budget?.Revenue ?? 0);
        var opposition = Math.Clamp(10 + 22 * Math.Min(1, staff) + .55 * labour +
            (life.Power.Lobby == "Trade unions" ? 14 : 0) + Math.Min(22, (s.Government?.StrikeMonths ?? 0) * 7) +
            .3 * (s.Government?.Protest ?? 0) + .2 * life.Power.Patronage, 0, 100);
        var billsPaid = c.Budget is { PaymentArrears: <= 0, Revenue: > 0 };
        var delegates = life.Parties.Where(Advocate).ToArray();
        bool Majority(bool abolish)
        {
            bool Backs(PoliticalParty p) => !abolish || p.Program.StateScope <= 5;
            bool Pass(IReadOnlyDictionary<string, int> seats) =>
                delegates.Where(Backs).Sum(p => seats.GetValueOrDefault(p.Id)) > seats.Values.Sum() / 2;
            return assembly != null && Pass(assembly.Seats) && (life.Senate is not { Count: > 0 } upper || Pass(upper));
        }

        ContractReform? Advance(ContractReform? prior, Constituency? district, bool mandate, bool abolish, double backing)
        {
            if (prior?.Reviewed >= date || prior?.Progress == 1 || prior == null && !mandate) return prior;
            var region = district?.Id;
            var support = district?.Authority ?? c.GovernmentSupport;
            var resist = Math.Clamp(opposition + .2 * (50 - support), 0, 100);
            var ready = authorized && mandate && billsPaid && administration >= 35 && support >= 45 && resist < 65;
            if (prior == null && !ready) return null;
            var r = (prior ?? new ContractReform(date, date, "", 0, resist, c.IncomeTaxRate)) with
            { Reviewed = date, Opposition = resist };
            void Report(string title, double? result = null) =>
                events.Add(new($"{date:yyyyMMdd}/contract/{c.Id}/{region ?? "national"}/{title}", "institutional_reform",
                    date, c.Id, region, title, result.HasValue ? FormattableString.Invariant($"{result:F1}%") : title, null));
            if (r.RetryAfter > date) return r;
            if (!ready || !abolish && r.Progress > Minimal)
            {
                if (prior?.Stage != "Reform suspended") Report("Reform suspended");
                return r with { Stage = "Reform suspended", Poll = null };
            }
            if (r.Poll is { } poll)
            {
                if (date < poll) return r;
                var fluctuation = RandomEventCalendar.Sample(seed, date, "contract referendum", c.Id + "/" + region);
                var yes = Math.Clamp(.52 * backing + .24 * support + .12 * life.Trust + .12 * administration
                    - .26 * resist + 8 * (fluctuation - .5), 0, 100);
                if (yes <= 50)
                {
                    Report("Contract referendum rejected", yes);
                    return r with { Stage = "Contract referendum rejected", Yes = yes, Poll = null, RetryAfter = date.AddMonths(24) };
                }
                Report("Contract referendum approved", yes);
                return r with { Stage = "Contractual providers", Progress = 1, Poll = null, Yes = yes, RetryAfter = null };
            }
            // Retain a core state for at least six months. A limited-state party stops here.
            var limit = abolish && r.MinimalSince?.AddMonths(6) <= date ? PollThreshold : Minimal;
            var step = .035 * administration / 75 * (1 - resist / 100);
            var progress = Math.Min(limit, r.Progress + step);
            var minimal = progress >= Minimal;
            var next = r with
            {
                Progress = progress,
                Stage = minimal ? "Minarchism" : "Devolution",
                MinimalSince = minimal ? r.MinimalSince ?? date : null
            };
            if (prior == null) Report("Transfer of public services begins");
            if (minimal && r.MinimalSince == null) Report("Minarchism");
            if (progress >= PollThreshold)
            {
                Report("Contract referendum scheduled");
                next = next with { Poll = date.AddMonths(3), Stage = "Referendum pending", RetryAfter = null };
            }
            return next;
        }

        var national = authorized && lead != null && Advocate(lead) && Majority(false);
        // A mandate to sell state assets does not authorize selling cooperatives or commons.
        static bool CanTransfer(InstitutionRules rules) =>
            rules.Ownership.Industry.Private + rules.Ownership.Industry.Public >= .6 &&
            rules.Ownership.Services.Private + rules.Ownership.Services.Public >= .6 &&
            rules.Financing.Fees + rules.Financing.Voluntary + rules.Financing.Tax >= .6;
        var full = national && lead!.Program.StateScope <= 5 && Majority(true) &&
            CanTransfer(s.Laws) && CanTransfer(s.Practice);
        var reform = Advance(s.ContractReform, null, national, full,
            delegates.Where(p => p.Program.StateScope <= 5).Sum(p => p.Support));
        var areas = s.RegionalContracts?.ToDictionary() ?? [];
        // A change of regional administration does not carry the former country's delegation with it.
        foreach (var id in areas.Keys.Where(id => !life.Regions.Any(r => r.Id == id)).ToArray()) areas.Remove(id);
        foreach (var district in life.Regions)
        {
            var local = delegates.FirstOrDefault(p => p.Name == district.Council);
            var backing = 0d;
            for (var i = 0; i < Math.Min(life.Parties.Length, district.Support.Length); i++)
                if (Advocate(life.Parties[i]) && life.Parties[i].Program.StateScope <= 5) backing += district.Support[i];
            var regional = authorized && local != null && life.Regions.Length > 1 && a.Decentralization >= 60;
            var path = Advance(areas.GetValueOrDefault(district.Id), district, regional,
                regional && local!.Program.StateScope <= 5, backing);
            if (path != null) areas[district.Id] = path;
        }
        if (areas.Count > 0 || s.RegionalContracts != null)
            s = s with { RegionalContracts = areas.Count > 0 ? areas : null };
        if (reform == null || reform == s.ContractReform) return c with { Institutions = s };
        var delta = reform.Progress - (s.ContractReform?.Progress ?? 0);
        s = s with { ContractReform = reform };
        var rate = Math.Min(c.IncomeTaxRate, reform.StartingTax * (1 - reform.Progress));
        if (delta <= 0) return c with
        {
            Institutions = s,
            IncomeTaxRate = reform.Stage is "Minarchism" or "Referendum pending" ? rate : c.IncomeTaxRate
        };
        var finished = reform.Progress == 1;
        s = s with
        {
            Practice = Transfer(s.Practice, reform.Progress, delta),
            Laws = Transfer(s.Laws, reform.Progress, delta),
            Arrangement = finished ? "Anarcho-capitalism" : reform.Progress >= Minimal ? "Minarchism" : s.Arrangement,
            Since = finished ? date : s.Since,
            RegionalContracts = finished ? null : s.RegionalContracts
        };
        return c with
        {
            Institutions = s,
            IncomeTaxRate = rate,
            Politics = finished ? null : life,
            NextElection = finished ? DateOnly.MaxValue : c.NextElection,
            ElectionCycle = finished ? null : c.ElectionCycle,
            ExecutiveCycle = finished ? null : c.ExecutiveCycle,
            Assembly = finished ? null : c.Assembly,
            LegislativeWinner = finished ? null : c.LegislativeWinner,
            ParliamentaryOffices = finished ? null : c.ParliamentaryOffices,
            NationalOffice = finished ? null : c.NationalOffice
        };
    }

    private static InstitutionRules Transfer(InstitutionRules rules, double progress, double delta)
    {
        var fraction = progress == 1 ? 1 : Math.Min(1, delta / (1 - progress + delta));
        OwnershipShares Privatize(OwnershipShares shares)
        {
            var sale = shares.Public * fraction;
            return shares with { Private = shares.Private + sale, Public = shares.Public - sale };
        }
        var f = rules.Financing;
        var transfer = f.Tax * fraction;
        return rules with
        {
            Authority = progress == 1 ? InstitutionRules.Contract : rules.Authority,
            Ownership = new(Privatize(rules.Ownership.Industry), Privatize(rules.Ownership.Services)),
            Financing = f with { Tax = f.Tax - transfer, Fees = f.Fees + transfer * .75, Voluntary = f.Voluntary + transfer * .25 },
            ProviderChoice = Math.Max(rules.ProviderChoice, 85 * progress),
            Axes = rules.Axes with
            {
                Decentralization = Math.Max(rules.Axes.Decentralization, 90 * progress),
                MarketCoordination = Math.Max(rules.Axes.MarketCoordination, 85 * progress)
            }
        };
    }
}
