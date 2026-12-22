using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class InternationalReview
{
    internal static DiplomaticChannel? Channel(string a, string b, DiplomaticChannel? last, bool war,
        double attitude, bool exposed, bool trade)
    {
        var months = (last?.Months ?? 0) + 1;
        var quiet = !war && !exposed && attitude > -40 ? (last?.Quiet ?? 0) + 1 : 0;
        var stage = last?.Stage;
        if (war || attitude <= -85) stage = "severed";
        else if (stage == "severed" && quiet >= 6) stage = "talks";
        else if (stage == "talks" && quiet >= 12 && (trade || attitude > -10)) stage = "restored";
        else if (stage != "severed" && (attitude <= -60 || exposed)) stage = "recalled";
        else if (stage == "recalled" && quiet >= 4) stage = "restored";
        else if (stage == "restored" && months > 12) stage = null;
        return stage == null ? null : new(a, b, stage, stage == last?.Stage ? months : 1, quiet);
    }

    private ImmutableArray<DiplomaticChannel> Diplomacy()
    {
        var previous = (old?.Channels ?? []).ToDictionary(c => Key(c.A, c.B));
        var active = geo.Rivalries.Where(r => r.HybridMonths > 0 && Live(r.Target) && Live(r.Actor)).ToArray();
        var exposed = active.Where(r => r.Exposed).Select(r => Key(r.Actor, r.Target)).ToHashSet();
        foreach (var r in geo.Rivalries.Where(r => Live(r.Target) && Live(r.Actor) &&
            (r.HybridMonths > 0 || r.Pressure >= 3 && !War(r.Actor, r.Target))))
        {
            var id = r.Target;
            var target = countries[id];
            var power = Unit(r.Pressure / 65);
            var bias = (policies[r.Actor].Orientation - policies[id].Orientation) / 100;
            var weight = target.NextElection <= date.AddMonths(4) ? 10 : 4;
            if (r.HybridMonths > 0 || r.Pressure >= 10 && target.NextElection <= date.AddMonths(4))
            {
                effects[id] = Effect(id) with
                {
                    Influence = Math.Clamp(Effect(id).Influence +
                    weight * bias * power * (r.Exposed ? -.4 : 1), -12, 12)
                };
                Shock(id, 0, power * (r.Exposed ? 1 : 2));
            }
            if (Draw("service-incident", r.Actor + "/" + id) >= (r.HybridMonths > 0 ? .02 : .003) * power) continue;
            var nature = Draw("service-impact", id);
            var type = nature < .55 ? "digital_failure" : nature < .85 ? "utility_failure" : "cable_failure";
            Shock(id, (.008 + .022 * power) * (1 - .5 * Unit((target.Society?.Administration ?? 50) / 100)), 3);
            // Attribution is separate from the economic loss. Unknown actors are never published.
            var known = r.Exposed && Draw("attribution", r.Actor + "/" + id) < .7;
            News(type, id, type switch
            {
                "digital_failure" => "Cyber incident",
                "utility_failure" => "Infrastructure outage",
                _ => "Data connection damaged"
            },
                known ? "Investigators attributed the disruption to a foreign government." : "The cause of the disruption remains unclear.",
                known ? r.Actor : null);
            if (known) Incident(id, r.Actor, hubs[id], "Attributed disruption", 15);
        }
        // Major service outages may have no identifiable state sponsor.
        // Count only extensive incidents, weighted by exposure and resilience.
        foreach (var target in countries.Values.Where(c => Live(c.Id)))
        {
            var id = target.Id;
            var size = Math.Min(1, Math.Sqrt(population[id] / 50_000_000));
            var resilience = Unit((target.Society?.Administration ?? 50) / 100);
            if (Draw("service-outage", id) >= .0015 * size * (1 - .5 * resilience)) continue;
            var nature = Draw("outage-kind", id);
            var type = nature < .45 ? "digital_failure" : nature < .9 ? "utility_failure" : "cable_failure";
            Shock(id, .012 * (1 - .5 * resilience), 2);
            News(type, id, type switch
            {
                "digital_failure" => "Cyber incident",
                "utility_failure" => "Infrastructure outage",
                _ => "Data connection damaged"
            }, "The cause of the disruption remains unclear.");
        }
        var result = ImmutableArray.CreateBuilder<DiplomaticChannel>();
        var pairs = security.Disputes.Where(d => d.DomesticOpposition == null && d.SideA != d.SideB &&
            Live(d.SideA) && Live(d.SideB)).GroupBy(d => Key(d.SideA, d.SideB)).ToDictionary(g => g.Key,
                g => g.MinBy(d => Math.Min(d.AttitudeA, d.AttitudeB))!);
        var candidates = pairs.Values.Select(d => (A: d.SideA, B: d.SideB))
            .Concat(previous.Values.Select(c => (c.A, c.B))).Concat(active.Select(r => (A: r.Actor, B: r.Target)))
            .DistinctBy(x => Key(x.A, x.B));
        foreach (var (a, b) in candidates)
        {
            if (!Live(a) || !Live(b)) continue;
            var key = Key(a, b);
            var prior = previous.GetValueOrDefault(key);
            var score = pairs.TryGetValue(key, out var d) ? Math.Min(d.AttitudeA, d.AttitudeB) : Opinion(a, b);
            if (prior == null && score > -60 && !exposed.Contains(key) && !War(a, b)) continue;
            var trade = countries[a].EconomyReport?.Suppliers.Any(s => s.Supplier == b && s.DeliveredUsd > 0) == true;
            var current = Channel(a, b, prior, War(a, b), score, exposed.Contains(key), trade);
            if (current == null) continue;
            result.Add(current);
            if (current.Stage == prior?.Stage) continue;
            News("diplomatic_" + current.Stage, a, current.Stage switch
            {
                "severed" => "Diplomatic relations severed",
                "talks" => "Normalisation talks",
                "restored" => "Diplomatic ties restored",
                _ => "Ambassador recalled"
            }, current.Stage == "restored" ? "Direct contacts and trade cooperation are resuming." :
                "The terms for direct talks and cross-border trade have changed.", b);
            shifts[key] = current.Stage switch { "restored" => 5, "talks" => 2, _ => -2 };
        }
        return result.ToImmutable();
    }

    private ImmutableArray<PaymentArea> Payments(ImmutableArray<DiplomaticChannel> channels)
    {
        var result = ImmutableArray.CreateBuilder<PaymentArea>();
        var strained = channels.Where(c => c.Stage != "restored").SelectMany(c => new[] { c.A, c.B }).ToHashSet();
        foreach (var leader in policies.Values.Where(p => p.MajorPower && Live(p.Country)))
        {
            var id = leader.Country;
            var prior = old?.Areas.FirstOrDefault(b => b.Anchor == id);
            var eligible = policies.Values.Where(p => !p.MajorPower && p.Partner == id && Live(p.Country) &&
                p.Influence >= 40 && !War(id, p.Country) && Opinion(id, p.Country) >= 5).Select(p => p.Country)
                .Order(StringComparer.Ordinal).Prepend(id).ToImmutableArray();
            if (eligible.Length < 3 || prior == null && (date.Month != 1 ||
                !eligible.Any(strained.Contains) && Draw("clearing-union", id) > .08)) continue;
            var target = .09 + .5 * eligible.Count(strained.Contains) / eligible.Length;
            var share = .92 * (prior?.SettlementShare ?? 0) + .08 * target;
            result.Add(new(id, eligible, share));
            if (prior == null) News("payment_area", id, "New economic bloc",
                "Members are settling part of their trade in local currencies.");
            foreach (var member in eligible)
            {
                var e = Effect(member);
                effects[member] = e with { AlternativePayments = share };
            }
        }
        foreach (var area in old?.Areas ?? [])
            if (Live(area.Anchor) && !result.Any(b => b.Anchor == area.Anchor))
                News("payment_exit", area.Anchor, "Payment union dissolved", "Falling support ended the joint payment arrangement.");
        return result.ToImmutable();
    }

    private void Finance(ImmutableArray<PaymentArea> areas, ImmutableArray<DiplomaticChannel> channels,
        ImmutableArray<ChipCapacity> chips)
    {
        var restrictions = security.Disputes.Where(d => d.PeaceOn == null && d.WarSince != null)
            .SelectMany(d => d.Politics?.Responses ?? []).Where(r => r.Decision == "Economic sanctions")
            .ToLookup(r => r.Partner, r => r.CountryId);
        var mandates = (world.Organizations?.Actions ?? []).Where(a => a.Decision == "Investment sanctions")
            .Select(a => a.Country).ToHashSet();
        var embargo = channels.Where(c => c.Stage == "severed").SelectMany(c => new[] { (c.A, c.B), (c.B, c.A) })
            .ToLookup(x => x.Item1, x => x.Item2);
        var creditors = countries.Values.SelectMany(c => (c.Progress?.Finance.Programs ?? [])
            .Where(p => p.Organization == null && p.OutstandingUsd > 0).Select(p => (c.Id, p.Recipient, p.OutstandingUsd)))
            .ToLookup(p => p.Recipient);
        var blocked = new Dictionary<string, double>();
        foreach (var c in countries.Values.Where(c => Live(c.Id)))
        {
            var direct = restrictions[c.Id].Distinct().Count();
            var major = embargo[c.Id].Count(id => policies[id].MajorPower);
            var intensity = Math.Min(.82, (mandates.Contains(c.Id) ? .45 : 0) + .12 * direct + .18 * major);
            if (c.Politics?.Direction is { Capture: > .32, Pressure: > .2 } d)
            {
                var critics = countries.Values.Count(m => m.Id != c.Id && policies.GetValueOrDefault(m.Id)?.MajorPower == true &&
                    m.Institutions?.Practice.Axes.CivilLiberties > 65 && Opinion(m.Id, c.Id) < -15);
                intensity = Math.Min(.82, intensity + Math.Min(.36, .12 * critics * d.Capture));
            }
            if (intensity > 0) blocked[c.Id] = intensity;
        }
        // An expedition overseas does not close domestic factories. Local fighting and export
        // controls affect supply, while importers differ in demand for advanced components.
        var affected = security.Disputes.Where(d => d.PeaceOn == null && d.WarSince != null)
            .SelectMany(d => d.Battles).Where(b => b.ActiveDays > 0 && b.ClosedOn == null)
            .Select(b => owners.GetValueOrDefault(b.RegionId)).ToHashSet();
        var advanced = Math.Max(.0001, chips.Sum(p => p.Share * p.Advanced));
        var suppliers = chips.ToDictionary(p => p.Country);
        var disruptions = chips.ToDictionary(p => p.Country, p => Unit(Effect(p.Country).Disruption +
            Effect(p.Country).Restrictions * .4 + (affected.Contains(p.Country) ? .65 : 0)));
        foreach (var c in countries.Values.ToArray())
        {
            var id = c.Id;
            if (c.EconomyReport is not { } economy || !Live(id)) continue;
            var loan = creditors[id].DefaultIfEmpty().MaxBy(p => p.OutstandingUsd);
            if (loan.OutstandingUsd > 0 && Live(loan.Id))
                effects[id] = Effect(id) with
                {
                    Creditor = loan.Id,
                    CreditLeverage = Unit(loan.OutstandingUsd /
                    Math.Max(.01, 2 * (c.Development?.Observation.NominalOutputUsd ?? 0)))
                };
            var accounts = economy.External;
            var turnover = economy.Suppliers.Sum(s => s.DeliveredUsd);
            var outside = economy.Suppliers.Where(s => !War(id, s.Supplier) && !restrictions[id].Contains(s.Supplier))
                .Sum(s => s.DeliveredUsd) / Math.Max(.01, turnover);
            var secondary = economy.Suppliers.Sum(s => blocked.GetValueOrDefault(s.Supplier) * s.DeliveredUsd) /
                Math.Max(.01, turnover);
            var alternative = areas.FirstOrDefault(b => b.Members.Contains(id));
            var bypass = .18 * outside + (alternative?.SettlementShare ?? 0);
            var direct = blocked.GetValueOrDefault(id);
            var block = Unit(direct * (1 - bypass) + .18 * secondary);
            var prior = c.Exposure?.PaymentBlock ?? 0;
            if (block > .001) effects[id] = Effect(id) with { PaymentBlock = block };
            var freeze = direct >= .35;
            var frozen = freeze ? accounts.FrozenUsd ?? Math.Max(0, accounts.ReservesUsd - accounts.DrawingRightsUsd) *
                Math.Min(.55, direct * .65) : 0;
            if (frozen > 0 || accounts.FrozenUsd != null)
                countries[id] = c with { EconomyReport = economy with { External = accounts with { FrozenUsd = frozen > 0 ? frozen : null } } };
            if ((frozen > 0) != (accounts.FrozenUsd > 0))
                News(frozen > 0 ? "assets_frozen" : "assets_released", id, frozen > 0 ? "Reserves frozen" : "Reserves released",
                    frozen > 0 ? "Part of the foreign reserve stock is unavailable for payments." : "The central bank regained access to its reserves.");
            if (block >= .08 && prior < .08)
                News("payment_controls", id, direct > 0 ? "International payment restrictions" : "Secondary sanctions",
                    "Restricted payment access has made imports and investment more expensive.");
            var digital = DigitalDemand(c.Development);
            var leading = .7 * (digital - .5);
            double Weight(ChipCapacity p) => p.Share * (1 - leading + leading * p.Advanced / advanced);
            var chipRisk = chips.Sum(p => Weight(p) * disruptions[p.Country]);
            // Trade controls cannot deny the same disrupted capacity twice.
            var denied = embargo[id].Concat(restrictions[id]).Distinct().Where(suppliers.ContainsKey)
                .Sum(hub => Weight(suppliers[hub]) * (1 - disruptions[hub]));
            var shortage = (c.Progress?.Minerals ?? []).Where(m => m.Mineral == "Rare earths" && m.Demand > 0)
                .Sum(m => Unit(1 - m.Used / m.Demand));
            var sensitive = economy.Industries.Where(b => b.Name is "Electronics" or "Vehicles" or "Machinery" or "IT and communications")
                .Sum(b => b.ValueAdded) / Math.Max(.001, economy.Industries.Sum(b => b.ValueAdded));
            var dependence = digital * (.25 + .75 * Unit(sensitive / .24));
            var gap = Unit(.65 * (c.Exposure?.TechnologyGap ?? 0) + .35 * dependence * Unit(chipRisk + denied + .25 * shortage * block));
            if (gap > .005) effects[id] = Effect(id) with { TechnologyGap = gap };
            if (gap >= .12 && !(c.Exposure?.TechnologyGap >= .12))
                News("chip_shortage", id, "Semiconductor shortage", "Restricted technology supplies are slowing industrial production.");
        }
    }
}
