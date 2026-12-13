using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class TradeDiplomacy
{
    // Government programme and observable domestic pressures only. High inflation
    // and reliance on imported inputs work against a protectionist response.
    internal static double Pressure(CountryState country)
    {
        var trade = country.Institutions?.Practice.Axes.Economic.Trade ?? 60;
        var mandate = trade;
        if (country.Politics is { } politics && country.Assembly is { Cabinet.Count: > 0 } chamber)
        {
            double seats = 0, openness = 0;
            foreach (var party in politics.Parties.Where(p => chamber.Cabinet.Contains(p.Id)))
            {
                var votes = Math.Max(1, chamber.Seats.GetValueOrDefault(party.Id));
                seats += votes;
                openness += votes * (.65 * party.Program.Openness + .35 * party.Program.Integration);
            }
            if (seats > 0) mandate = openness / seats;
        }
        else if (country.Politics is { } executive)
        {
            var leader = country.ExecutiveCycle?.Officeholder.PartyId ?? country.LegislativeWinner?.PartyId;
            var ruling = executive.Parties.FirstOrDefault(p => p.Id == leader) ?? executive.Parties.MaxBy(p => p.Base);
            if (ruling != null) mandate = .65 * ruling.Program.Openness + .35 * ruling.Program.Integration;
        }
        if (country.EconomyReport is not { } economy) return 1 - trade / 100;
        var labour = economy.Labour;
        var unemployment = labour.Unemployed / Math.Max(1, labour.Workforce);
        var deficit = -economy.External.TradeUsd / Math.Max(.001, country.Development?.Observation.NominalOutputUsd ?? 0);
        return Math.Clamp(.1 - .09 * country.Effect("Trade") + .26 * (1 - trade / 100) + .32 * (1 - mandate / 100) +
            1.15 * unemployment + Math.Clamp(deficit, -.1, .2) + .15 * (1 - country.GovernmentSupport / 100)
            - Math.Clamp((economy.Inflation ?? 0) - .03, 0, .25) - .3 * (1 - (country.Development?.InputCoverage ?? 1)), 0, 1);
    }

    private static readonly string[] Sectors = ["Machinery", "Vehicles", "Electronics", "Metals"];

    internal static List<TariffDispute> Review(WorldState opening, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        Dictionary<string, int> index, string[] authority, double[] pressures, int seed)
    {
        var countries = opening.Countries;
        var result = new List<TariffDispute>();
        var occupied = new HashSet<(string, string)>();
        var counts = new Dictionary<string, int>();
        var previous = countries.SelectMany(c => c.EconomyReport?.Customs?.Disputes ?? [])
            .DistinctBy(d => d.EventId).OrderBy(d => d.EventId, StringComparer.Ordinal);
        foreach (var d in previous)
        {
            var age = Months(d.Updated, date);
            if (d.Stage == "Settled" && age >= 12) continue;
            var a = index[d.Initiator];
            var b = index[d.Respondent];
            if (authority[a] == authority[b]) continue;
            if (d.Stage == "Settled" || age < 3) { Keep(d); continue; }
            var trust = (Trust(a, b) + Trust(b, a)) / 2;
            var draw = RandomEventCalendar.Sample(seed, date, "tariff-round", d.EventId);
            var revised = Advance(d, date, pressures[a], pressures[b], trust, draw);
            Publish(revised, d.EventId);
        }

        // Review last month's settled imports. A dispute survives diversion away
        // from the targeted exporter, even when the reverse contract never existed.
        if (date.Month is not (1 or 4 or 7 or 10)) return result;
        foreach (var a in Enumerable.Range(0, countries.Length).OrderByDescending(i => pressures[i])
            .ThenBy(i => countries[i].Id, StringComparer.Ordinal))
        {
            var buyer = countries[a];
            if (buyer.Institutions?.HasState != true || buyer.EconomyReport is not { } economy ||
                counts.GetValueOrDefault(authority[a]) >= 2 || pressures[a] < .45) continue;
            var imports = economy.Suppliers.Sum(s => s.DeliveredUsd);
            if (imports <= 0) continue;
            foreach (var supplier in economy.Suppliers.OrderByDescending(s => s.DeliveredUsd))
            {
                var b = index[supplier.Supplier];
                if (authority[a] == authority[b] || occupied.Contains((authority[a], authority[b])) ||
                    counts.GetValueOrDefault(authority[b]) >= 2 || countries[b].Institutions?.HasState != true) continue;
                var share = supplier.DeliveredUsd / imports;
                if (share < .15) break;
                var reverse = countries[b].EconomyReport?.Suppliers.FirstOrDefault(c => c.Supplier == buyer.Id);
                var imbalance = Math.Max(0, (supplier.DeliveredUsd - (reverse?.DeliveredUsd ?? 0)) / imports);
                var trust = Trust(a, b);
                var risk = (pressures[a] - .44) * (.04 + .14 * imbalance) * (1.25 - trust) *
                    (supplier.Agreement is null ? 1 : .15);
                var key = buyer.Id + "/" + supplier.Supplier;
                if (RandomEventCalendar.Sample(seed, date, "trade-friction", key) >= risk) continue;
                string Target(int i) => countries[i].EconomyReport?.Industries.Where(x => Sectors.Contains(x.Name))
                    .OrderByDescending(x => x.Workers).FirstOrDefault()?.Name ?? "Machinery";
                var sector = Target(a);
                var reason = FormattableString.Invariant(
                    $"The government imposed a surcharge on {sector.ToLowerInvariant()}. {supplier.Supplier} supplied {share:P1} of industrial imports. Domestic jobs and the cabinet's trade policy informed the decision.");
                Publish(new(buyer.Id, supplier.Supplier, sector, Target(b), "Imposed", 1, .10, 0, date, date, "", reason), null);
                break;
            }
        }
        return result;

        double Trust(int a, int b) => (countries[a].Society?.Relations
            .FirstOrDefault(m => m.Partner == countries[b].Id)?.Trust ?? 50) / 100;
        void Keep(TariffDispute item)
        {
            result.Add(item);
            var a = authority[index[item.Initiator]];
            var b = authority[index[item.Respondent]];
            occupied.Add((a, b));
            occupied.Add((b, a));
            if (item.Stage == "Settled") return;
            counts[a] = counts.GetValueOrDefault(a) + 1;
            counts[b] = counts.GetValueOrDefault(b) + 1;
        }
        void Publish(TariffDispute item, string? cause)
        {
            var id = FormattableString.Invariant($"{date:yyyyMMdd}/tariff/{item.Initiator}/{item.Respondent}");
            var reply = item.Stage == "Retaliation";
            events.Add(new(id, "tariff_dispute", date, reply ? item.Respondent : item.Initiator, null,
                $"Tariff dispute · {item.Stage}", item.Reason, cause, PartnerCountryId: reply ? item.Initiator : item.Respondent));
            Keep(item with { EventId = id });
        }
    }

    private static int Months(DateOnly from, DateOnly to) => (to.Year - from.Year) * 12 + to.Month - from.Month;

    internal static TariffDispute Advance(TariffDispute prior, DateOnly date, double first, double second, double trust, double draw)
    {
        var age = Months(prior.Started, date);
        var willingness = .28 + .45 * trust - .40 * (first + second) / 2 + age / 45d;
        var a = prior.Surcharge;
        var b = prior.CounterDuty;
        TariffDispute Step(string stage, string reason) => prior with
        {
            Updated = date,
            Round = prior.Round + 1,
            Surcharge = a,
            CounterDuty = b,
            Stage = stage,
            Reason = reason
        };
        if (prior.Stage == "Truce" || prior.Stage == "Talks" && (draw < willingness + .25 || age >= 30))
        {
            a = Math.Round(Math.Max(0, a - .15), 3);
            b = Math.Round(Math.Max(0, b - .15), 3);
            return a == 0 && b == 0
                ? Step("Settled", "Both sides removed the remaining surcharges. Normal trade terms apply.")
                : Step("Truce", "Both governments accepted phased reductions and cut the outstanding surcharges.");
        }
        if (prior.Stage == "Imposed" && draw < .35 + .55 * second - .25 * trust)
        {
            b = .10;
            return Step("Retaliation", $"The partner introduced a 10% duty on {prior.CounterSector.ToLowerInvariant()} in response.");
        }
        if (prior.Stage != "Talks" && (draw < willingness || age >= 27 || prior.Stage == "Imposed"))
            return Step("Talks", "The governments opened negotiations over import costs. Existing surcharges remain in place.");
        if (a <= b) a = Math.Min(.5, a + .1);
        else b = Math.Min(.5, b + .1);
        return Step("Escalation", FormattableString.Invariant(
            $"No deal was reached. The two surcharges now stand at {a:P0} and {b:P0}."));
    }
}
