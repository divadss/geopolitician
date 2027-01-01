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
        foreach (var client in world.Countries)
            if (client.Settlement is { Kind: CampaignAims.Puppet } settlement && countries.ContainsKey(settlement.Sponsor) &&
                client.Budget?.PaymentArrears is not > 0)
                Transfer(payments, client.Id, settlement.Sponsor, .005 * Math.Max(0, client.Development?.Observation.NominalOutputUsd ?? 0));
        foreach (var p in registry.Agreements) Transfer(fees, p.Guest, p.Host, p.FeeUsd);
        // Only pay commitments already in force during the month being settled.
        var sent = new Dictionary<string, double>();
        var received = new Dictionary<string, double>();
        var funded = new HashSet<(string Campaign, string Country)>();
        foreach (var conflict in previous.Security?.Disputes ?? [])
        {
            if (conflict.PeaceOn != null || conflict.WarSince == null) continue;
            foreach (var response in (conflict.Councils ?? []).Where(c => c.Activated).SelectMany(c => c.Decisions))
            {
                if (response.Decision is not (CollectiveDefense.Relief or CollectiveDefense.Finance)) continue;
                var from = response.CountryId;
                var to = response.Partner;
                if (conflict.Campaign != null && !funded.Add((conflict.Campaign.Id, from))) continue;
                var donor = countries[from];
                if (donor.Budget?.PaymentArrears > 0 || donor.Institutions?.HasState == false ||
                    countries[to].Institutions?.HasState == false) continue;
                var output = donor.Development?.Observation.NominalOutputUsd ?? 0;
                var need = countries[to].Development?.Observation.NominalOutputUsd ?? 0;
                var grant = Math.Min(output * (response.Decision == CollectiveDefense.Relief ? .0001 : .0003),
                    Math.Min(.001 * output - sent.GetValueOrDefault(from), .01 * need - received.GetValueOrDefault(to)));
                if (grant <= 0) continue;
                Transfer(aid, from, to, grant);
                sent[from] = sent.GetValueOrDefault(from) + grant;
                received[to] = received.GetValueOrDefault(to) + grant;
            }
        }
        // Divide each regional write-off among its recorded conflicts exactly once,
        // including campaigns without any local battle object.
        var causes = new Dictionary<string, HashSet<string>>();
        void Record(string region, string dispute)
        {
            if (!causes.TryGetValue(region, out var ids)) causes[region] = ids = [];
            ids.Add(dispute);
        }
        foreach (var impact in previous.Security?.CivilianImpacts ?? [])
            foreach (var notice in impact.Reports ?? []) Record(impact.RegionId, notice.DisputeId);
        foreach (var dispute in security.Disputes)
            if (dispute.Chronicle?.LastContact >= new DateOnly(previous.Date.Year, previous.Date.Month, 1))
                foreach (var b in dispute.Battles.Where(b => b.ClosedOn == null || b.ClosedOn >= world.Date.AddMonths(-1)))
                    Record(b.RegionId, dispute.Id);
        var charges = new Dictionary<string, double>();
        foreach (var (region, ids) in causes)
        {
            var index = _regionIndex[region];
            var loss = world.Regions[index].Accounts?.ConflictCapitalLoss ?? 0;
            var share = loss / world.Currencies[_regionCurrencies[index]].UnitsPerDollar / ids.Count;
            foreach (var id in ids) charges[id] = charges.GetValueOrDefault(id) + share;
        }
        foreach (var (i, episode) in security.Disputes.Index())
        {
            var d = episode;
            if (d.Chronicle is { } report && charges.TryGetValue(d.Id, out var damage))
            {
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
                var recipient = d.Initiator != null ? (d.SideA == d.Initiator ? d.SideB : d.SideA) :
                    d.SideA == settlement.Payer ? d.SideB : d.SideA;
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
            var missing = losses.Sum(x => x.Missing);
            var captive = losses.Sum(x => x.Captive);
            var disabled = losses.Sum(x => x.Disabled);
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
                missing, captive, disabled, death.GetValueOrDefault(idx), aid.GetValueOrDefault(id), payments.GetValueOrDefault(id),
                fees.GetValueOrDefault(id), (old?.EmergencyDebtUsd ?? 0) + attributed)
            };
        }).ToImmutableArray();
        return world with { Security = security with { Defense = units, Disputes = disputes.ToImmutable() }, Events = events.ToImmutable() };
    }
}
