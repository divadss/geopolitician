using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Reconcile international payments once, just before the external accounts close.
    private WorldState Aftermath(WorldState previous, WorldState world)
    {
        if (world.Security is not { Stations: { } registry } security) return world;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var disputes = security.Disputes.ToBuilder();
        var fees = new Dictionary<string, double>();
        var aid = new Dictionary<string, double>();
        var payments = new Dictionary<string, double>();
        var events = world.Events.ToBuilder();
        static void Transfer(Dictionary<string, double> book, string from, string to, double value)
        {
            book[from] = book.GetValueOrDefault(from) - value;
            book[to] = book.GetValueOrDefault(to) + value;
        }
        foreach (var p in registry.Agreements) Transfer(fees, p.Guest, p.Host, p.FeeUsd);
        var charged = new HashSet<string>();
        foreach (var (i, episode) in security.Disputes.Index())
        {
            var d = episode;
            if (d.Chronicle is { LastContact: { } last } report && last > previous.Date.AddMonths(-1) &&
                (d.PeaceOn == null || d.PeaceOn > previous.Date.AddMonths(-1)))
            {
                var damage = 0d;
                foreach (var region in d.Battles.Select(b => b.RegionId).Where(charged.Add))
                {
                    var index = _regionIndex[region];
                    var capital = world.Regions[index].Accounts?.ConflictCapitalLoss ?? 0;
                    damage += capital / world.Currencies[_countryCurrencies[_regionCountries[index]]].UnitsPerDollar;
                }
                disputes[i] = d = d with { Chronicle = report with { CapitalLossUsd = report.CapitalLossUsd + damage } };
            }
            if (d.Chronicle is not { Agreement: { } settlement } h || d.PeaceOn is not { } peace) continue;
            var months = (world.Date.Year - peace.Year) * 12 + world.Date.Month - peace.Month;
            var paid = 0d;
            if (settlement.Payer is { } payer && settlement.PaidUsd < settlement.ReparationsUsd &&
                countries[payer].Budget?.PaymentArrears is not > 0)
            {
                paid = Math.Min(.002 * (countries[payer].Development?.Observation.NominalOutputUsd ?? 0),
                    Math.Min(settlement.ReparationsUsd / 60, settlement.ReparationsUsd - settlement.PaidUsd));
                Transfer(payments, payer, payer == d.SideA ? d.SideB : d.SideA, paid);
            }
            if (months is >= 1 and <= 48 && h.Days > 0)
            {
                var recipient = d.SideA == settlement.Payer ? d.SideB : d.SideA;
                var donor = d.Politics?.Responses.FirstOrDefault(x => x.Mediation > 0 && x.CountryId != recipient
                    && countries.ContainsKey(x.CountryId))?.CountryId;
                if (donor != null)
                    Transfer(aid, donor, recipient, Math.Min(.0001 * (countries[donor].Development?.Observation.NominalOutputUsd ?? 0),
                        .001 * (countries[recipient].Development?.Observation.NominalOutputUsd ?? 0)));
            }
            var grievance = h.Grievance * (settlement.Observers ? .979 : .989);
            disputes[i] = d with
            {
                Chronicle = h with
                {
                    Grievance = grievance,
                    Agreement = settlement with
                    {
                        PaidUsd = settlement.PaidUsd + paid,
                        Recognition = Math.Min(100, settlement.Recognition + (settlement.Observers ? .6 : .3))
                    }
                }
            };
        }
        var death = (security.VitalBalances ?? []).GroupBy(x => _regionCountries[_regionIndex[x.RegionId]])
            .ToDictionary(g => g.Key, g => g.Sum(x => x.IndirectDeaths));
        var units = security.Defense.Select(f =>
        {
            var id = f.CountryId;
            var old = f.Burden;
            var population = Math.Max(1L, countries[id].Development?.Observation.Population ?? 0);
            var active = (f.Service?.ActiveDays ?? 0) / 31d;
            var displacement = Math.Min(1, (f.Service?.Displaced ?? 0) * 20d / population);
            var trauma = Math.Clamp((old?.Trauma ?? 0) * .985 + .022 * active + .022 * displacement, 0, 1);
            var protests = Math.Clamp((old?.Protests ?? 0) * .84 + active * (f.Service?.Weariness ?? 0) * .002, 0, 1);
            var recovery = Math.Clamp((old?.Recovery ?? 0) * .982 + .03 * active + .015 * displacement -
                Math.Max(0, aid.GetValueOrDefault(id) + payments.GetValueOrDefault(id)) / Math.Max(.001, countries[id].Development?.Observation.NominalOutputUsd ?? 0), 0, 1);
            var losses = (security.ServiceLosses ?? []).Where(l => l.CountryId == id).ToArray();
            var care = losses.Sum(x => x.Recovering ?? 0);
            var disabled = (int)(losses.Sum(x => x.ReturnedToCivilianLife ?? 0) * .3);
            var idx = _countryIndex[id];
            var debt = Math.Max(0, countries[id].Debt - previous.Countries[idx].Debt);
            var quote = world.Currencies[_countryCurrencies[idx]].UnitsPerDollar;
            var attributed = Math.Min((f.Service?.ExtraCost ?? 0), debt) / quote;
            if (protests >= .35 && old?.Protests is not >= .35)
                events.Add(new($"{world.Date:yyyyMMdd}/protest/{id}", "peace_protests", world.Date, id, null,
                    "Anti-war protests", "Public opposition to the conflict grew.", null));
            return f with
            {
                Burden = new(trauma, protests, Math.Min(.25, .15 * recovery + .08 * displacement), recovery,
                care / 20, care / 30, disabled, death.GetValueOrDefault(idx), aid.GetValueOrDefault(id), payments.GetValueOrDefault(id),
                fees.GetValueOrDefault(id), (old?.EmergencyDebtUsd ?? 0) + attributed)
            };
        }).ToImmutableArray();
        return world with { Security = security with { Defense = units, Disputes = disputes.ToImmutable() }, Events = events.ToImmutable() };
    }
}
