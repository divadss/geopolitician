using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class Livelihoods
{
    private sealed record Baseline(Dictionary<string, double> SelfEmployment,
        Dictionary<string, Dictionary<string, double>> OpeningInvestors);

    private static readonly Baseline Opening = Load();

    private static Baseline Load()
    {
        using var file = typeof(Livelihoods).Assembly.GetManifestResourceStream("livelihoods-2000.json");
        var data = JsonSerializer.Deserialize<Baseline>(file!, JsonSerializerOptions.Web)!;
        if (data.SelfEmployment.Values.Any(x => x is < 0 or > 1)
            || data.OpeningInvestors.Any(x => x.Value.ContainsKey(x.Key) || x.Value.Values.Sum() > .6
                || x.Value.Values.Any(y => y <= 0)))
            throw new InvalidDataException("Invalid livelihood baseline.");
        return data;
    }

    // Self-employment is a proxy for exposure, not a count of informal workers.
    // Time-related underemployment includes only a fraction of unused hours.
    internal static (double Informal, double ShortHours) Employment(CountryState country,
        LabourMarket labour, double hours, double worked)
    {
        var employed = Math.Max(0, labour.Workforce - labour.Unemployed);
        var education = country.Development!.Education;
        var self = Opening.SelfEmployment.GetValueOrDefault(country.Id, .08 + .60 * (1 - education));
        var informal = Math.Clamp(.74 * self + .45 * MarketDynamics.Informality(country)
            + .18 * (1 - education) - .08, .025, .94);
        var disruption = country.Progress?.FarmDisruption ?? 0;
        informal += (1 - informal) * .68 * disruption;
        var slack = hours > 0 ? Math.Clamp(.86 - worked / hours, 0, .86) : 0;
        var shortHours = Math.Clamp(.018 + .21 * disruption + .085 * informal + slack * .38
            + .08 * labour.LongTerm / Math.Max(1, labour.Workforce), 0, .45);
        return (employed * informal, employed * shortHours);
    }

    // Existing foreign-controlled production is estimated at opening. New ownership
    // comes from the previous close's actual FDI stock, not this month's commitments.
    internal static Dictionary<string, double> Owners(CountryState country, double outputUsd, DateOnly month)
    {
        var stakes = new Dictionary<string, double>();
        if (Opening.OpeningInvestors.TryGetValue(country.Id, out var initial))
        {
            var survival = Math.Pow(.996, Math.Max(0, 12 * (month.Year - 2000) + month.Month - 1));
            foreach (var (owner, share) in initial) stakes[owner] = share * survival;
        }
        foreach (var link in country.Progress?.Finance.Investors ?? [])
            if (link.CapitalUsd > 0 && outputUsd > 0)
                stakes[link.Partner] = stakes.GetValueOrDefault(link.Partner) + link.CapitalUsd / (30 * outputUsd);
        return stakes;
    }

    // Allocate only booked services. Port handling and passage tolls are already
    // measured in the maritime ledger. Unshipped cargo earns no revenue.
    internal static void Transit(MaritimeMonth sea, Action<string, string, double, double> service)
    {
        var ports = sea.Ports.ToDictionary(p => p.TerminalId);
        var passages = sea.Passages.ToDictionary(p => p.Id);
        foreach (var shipment in sea.Shipments)
        {
            if (!ports.TryGetValue(shipment.From, out var origin) ||
                !ports.TryGetValue(shipment.To, out var destination)) continue;
            var buyer = shipment.Buyer ?? destination.CountryId;
            // A transit port provides a service to the inland consignee.
            // A deferred discharge earns only its share of destination
            // handling. No new loading fee or canal reservation is due.
            var arrived = shipment.ArrivedUsd ?? shipment.ValueUsd;
            if (arrived > 0 && destination.Handled > 0 && destination.CountryId != buyer)
                service(destination.CountryId, buyer, arrived, destination.ReceiptsUsd * (arrived / 10) / destination.Handled);
            var rebooked = shipment.RebookedFrom != null;
            var booked = rebooked ? shipment.DivertedUsd : shipment.ValueUsd;
            var slots = rebooked ? booked / 10 : shipment.Slots;
            if (slots <= 0 || booked <= 0) continue;
            var loaded = !rebooked && origin.Handled > 0 && origin.CountryId != buyer;
            if (loaded) service(origin.CountryId, buyer, booked, origin.ReceiptsUsd * slots / origin.Handled);
            for (var i = shipment.RebookedFrom ?? 0; i < shipment.Via.Length; i++)
            {
                var route = shipment.Via[i];
                if (!passages.TryGetValue(route, out var p) || p.Used <= 0 || p.FeesUsd <= 0) continue;
                // Old invoices predate recording the authority at the time of booking.
                var operatorId = p.Channel?.Operator ?? route switch { "Suez" => "EGY", "Panama" => "PAN", _ => null };
                if (operatorId == null) continue;
                // Do not count the same cargo twice at a port and its own canal.
                service(operatorId, buyer, loaded && operatorId == origin.CountryId ? 0 : booked,
                    slots * (p.Channel?.Fee ?? p.FeesUsd / p.Used) * (p.Channel?.Policy == "expandPassage" ? .75 : 1));
            }
        }
    }
}
