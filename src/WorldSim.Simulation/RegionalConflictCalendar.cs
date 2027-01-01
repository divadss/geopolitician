using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Cross-border issues are reviewed before the monthly crisis ballot. The state stores
// incidents that have already happened, not scheduled wars or future interventions.
internal sealed class RegionalConflictCalendar(Scenario scenario, Func<DateOnly, CalibrationParameters>? tuning = null)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly (string Left, string Right, string From, string To)[] _communities =
        SecuritySimulation.LandBorders(scenario);
    private static readonly ArmedOrganization[] Opening =
    [
        new("hezbollah", "Hezbollah", "LBN", "LB-JA", "ISR", 58, 45, "IRN", 0, 0, null),
        new("hamas", "Hamas", "PSX", "PS-GZZ", "ISR", 42, 33, "IRN", 0, 0, null),
        new("al-qaeda", "Al-Qaeda", "AFG", "AF-KAN", "USA", 53, 12, null, 0, 0, null),
        new("ltte", "Tamil Tigers", "LKA", "LK-41", "LKA", 64, 46, null, 0, 0, null),
        new("pkk", "PKK", "TUR", "TR-21", "TUR", 38, 29, null, 0, 0, null),
        new("polisario", "Polisario Front", "SAH", "SAH", "MAR", 55, 60, "DZA", 0, 0, null)
    ];

    // A region may be disputed by more than one pair of countries. A local
    // fight belongs to its actual opponents, including in a wider coalition.
    internal static double? FieldControl(ConflictArea area, IEnumerable<DisputeState> wars, DateOnly date, double baseline)
    {
        BattleState? latest = null;
        var firstOnLeft = false;
        foreach (var war in wars)
        {
            if (!war.Opposes(area.First, area.Second, date)) continue;
            foreach (var battle in war.Battles)
            {
                if (battle.RegionId != area.Region || battle.ActiveDays == 0 || battle.OpenedOn > date ||
                    latest != null && latest.OpenedOn > battle.OpenedOn) continue;
                var left = battle.LocalParties?.SideA ?? war.SideA;
                var right = battle.LocalParties?.SideB ?? war.SideB;
                if (!(left == area.First && right == area.Second || left == area.Second && right == area.First)) continue;
                latest = battle;
                firstOnLeft = left == area.First;
            }
        }
        if (latest == null) return null;
        return latest.Line is { } line ? 100 * (firstOnLeft ? line.ControlA : line.ControlB) :
            Math.Clamp(baseline + (firstOnLeft ? 1 : -1) * latest.Score, 0, 100);
    }

    internal GeopoliticalState Review(GeopoliticalState current, SecurityState state,
        Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces, DateOnly date,
        TerritorialOrder order, Dictionary<string, RegionState>? local, Dictionary<string, DisputeState> disputes,
        Func<string, string, double> opinion, Func<string, string, bool> allied,
        ImmutableArray<WorldEvent>.Builder events, WarOpposition? opposition = null)
    {
        opposition ??= new(state, date);
        var wars = state.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null && w.DomesticOpposition == null).ToArray();
        var riskScale = CalibrationParameters.AtClose(tuning, date, scenario.Start).RegionalIncidentRisk;
        var old = state.Geopolitics;
        var policies = current.Policies.ToDictionary(p => p.Country);
        var incidents = (old?.Incidents ?? []).Where(i => date.DayNumber - i.On.DayNumber < 365 && i.Pressure > 2)
            .Select(i => i with { Pressure = .84 * i.Pressure }).ToList();
        var areas = ImmutableArray.CreateBuilder<LocalDispute>();
        var indexed = (old?.Areas ?? []).ToDictionary(a => (a.First, a.Second, a.Region));
        double Draw(string key, string area) => RandomEventCalendar.Sample(scenario.EventSeed, date, key, area);
        bool Live(string a, string b) => policies.ContainsKey(a) && policies.ContainsKey(b);
        void Record(string a, string b, string region, string cause, double pressure, string? organization = null)
        {
            if (incidents.Any(i => i.First == a && i.Second == b && i.Cause == cause && i.Region == region &&
                date.DayNumber - i.On.DayNumber < 90)) return;
            incidents.Add(new(a, b, region, cause, date, pressure, organization));
            events.Add(new($"{date:yyyyMMdd}/incident/{a}/{b}/{region}/{cause}", "regional_incident", date,
                a, region, cause, organization ?? "Diplomatic consultations opened", null, PartnerCountryId: b));
        }

        foreach (var area in ConflictArea.World2000)
        {
            var a = area.First;
            var b = area.Second;
            if (!Live(a, b) || !_owners.TryGetValue(area.Region, out var owner) || owner != a && owner != b ||
                (state.Administration ?? []).Any(t => t.RegionId == area.Region && t.Sovereign == t.Administrator)) continue;
            var prior = indexed.GetValueOrDefault((a, b, area.Region));
            var d = disputes.GetValueOrDefault(area.Pair);
            var active = opposition.Since(a, b) != null;
            var hostility = Math.Max(0, -Math.Min(opinion(a, b), opinion(b, a)));
            var exclusion = Exclusion(countries[owner], local?.GetValueOrDefault(area.Region));
            var religious = area.Kind == "Community" ? CommunityPressure(countries[owner],
                countries[owner == a ? b : a], local?.GetValueOrDefault(area.Region)?.Faith, exclusion) : 0;
            var demand = area.Kind switch
            {
                "Water" => Math.Max(WaterStress(a, area, local), WaterStress(b, area, local)),
                "Resources" or "EEZ" => Math.Clamp(1 - Math.Min(countries[a].Development?.Observation.EnergyCoverage ?? 1,
                    countries[b].Development?.Observation.EnergyCoverage ?? 1), 0, 1),
                "Community" => Math.Min(1, exclusion + religious),
                _ => 0
            };
            var level = allied(a, b) ? 0 : Math.Clamp(.45 * hostility + .3 * area.Salience + 65 * demand, 0, 100);
            var tension = prior == null ? level : .75 * prior.Tension + .25 * level;
            var baseline = area.OpeningControl ?? (area.Maritime ? 50 : owner == a ? 100 : 0);
            var control = prior?.FirstControl ?? baseline;
            if (active && area.Share < 1)
            {
                control = FieldControl(area, wars, date, baseline) ?? control;
                if (area.Maritime && d?.Campaign is { MaritimeDays: > 0 } c && d.Opposes(a, b, date))
                {
                    var balance = Naval(a) - Naval(b);
                    control = Math.Clamp(50 + Math.Sign(balance) * Math.Min(45, c.MaritimeDays * .4), 5, 95);
                }
            }
            areas.Add(new(a, b, area.Name, area.Region, area.Kind, area.Share, control, tension, date));
            if (active || date == scenario.Start || allied(a, b) || tension < 24 ||
                Draw("regional-incident", area.Pair + area.Region) >= .00045 * riskScale * tension) continue;
            var cause = area.Kind switch
            {
                "Water" => "Shared river dispute",
                "Resources" => "Resource dispute",
                "EEZ" => "Maritime boundary incident",
                "Access" => "Regional security dispute",
                "Community" when religious > 0 && Draw("minority-rights", area.Pair + area.Region) < religious / demand
                    => "Religious minority rights",
                "Community" => "Cross-border community tensions",
                _ => "Border incident"
            };
            Record(a, b, area.Region, cause, 8 + .34 * tension);
        }
        // This review is independent of the primary territorial/water/resource
        // dispute. Select the most exposed district once per directed pair.
        if (date > scenario.Start && local != null)
        {
            var jurisdiction = (state.Administration ?? []).ToDictionary(x => x.RegionId, x => x.AccountingAuthority);
            var hotspots = new Dictionary<(string Host, string Partner), (string Region, double Level)>();
            var language = new Dictionary<(string Host, string Partner), (string Region, double Level)>();
            foreach (var edge in _communities)
            {
                var a = jurisdiction.GetValueOrDefault(edge.From, edge.Left);
                var b = jurisdiction.GetValueOrDefault(edge.To, edge.Right);
                if (a == b || !Live(a, b) || !local.TryGetValue(edge.From, out var r)) continue;
                var tension = MinorityPressure(countries[a], countries[b], r.Communities);
                if (tension > language.GetValueOrDefault((a, b)).Level)
                    language[(a, b)] = (edge.From, tension);
                if (r.Faith == null ||
                    countries[a].Faith is not { Freedom: < 55 }) continue;
                var pressure = CommunityPressure(countries[a], countries[b], r.Faith, Exclusion(countries[a], r));
                if (pressure > hotspots.GetValueOrDefault((a, b)).Level)
                    hotspots[(a, b)] = (edge.From, pressure);
            }
            foreach (var ((a, b), (region, level)) in language)
                if (!allied(a, b) && opposition.Since(a, b) == null &&
                    Draw("minority-rights", a + "/" + b) < .35 * level * riskScale)
                    Record(b, a, region, "Práva národnostních menšin", Math.Min(28, 6 + 60 * level));
            foreach (var ((a, b), (region, level)) in hotspots)
            {
                if (allied(a, b) || opposition.Since(a, b) != null ||
                    Draw("community-rights", a + "/" + b) >= .42 * level * riskScale) continue;
                var sacred = FaithPopulation.Shrine(region) != null && local[region].Faith!.Tension > 35;
                Record(b, a, region, sacred ? "Access to holy sites" : "Religious minority rights",
                    Math.Min(30, 8 + 75 * level));
            }
            foreach (var control in state.Administration ?? [])
            {
                if (control.RecognizedTerritory == control.Administrator ||
                    !Live(control.RecognizedTerritory, control.Administrator) ||
                    FaithPopulation.Shrine(control.RegionId) == null ||
                    local.GetValueOrDefault(control.RegionId)?.Faith is not { Tension: > 32 } f ||
                    Draw("pilgrimage", control.RegionId) >= .001 * f.Tension * riskScale) continue;
                Record(control.RecognizedTerritory, control.Administrator, control.RegionId, "Access to holy sites", 14);
            }
        }
        foreach (var d in disputes.Values)
        {
            if (!Live(d.SideA, d.SideB) || allied(d.SideA, d.SideB) ||
                date == scenario.Start || Math.Min(d.AttitudeA, d.AttitudeB) > -15 ||
                d.Id.StartsWith("opinion-", StringComparison.Ordinal) || !d.Id.StartsWith("relations-", StringComparison.Ordinal) ||
                Draw("border-incident", d.Id) >= .004 * riskScale || opposition.Since(d.SideA, d.SideB) != null) continue;
            var region = _borders.GetValueOrDefault(BilateralDiplomacy.Key(d.SideA, d.SideB));
            if (region != null) Record(d.SideA, d.SideB, region, "Border incident", 18);
        }

        var groups = (old?.Organizations ?? []).ToDictionary(g => g.Id);
        if (old == null || old.Organizations.IsDefaultOrEmpty && old.ReviewedOn == scenario.Start)
            foreach (var starting in Opening) groups.TryAdd(starting.Id, starting);
        foreach (var m in order.Movements.Where(m => m.Phase == "Insurgency"))
            groups.TryAdd("local-" + m.Region, new("local-" + m.Region, m.Name, m.Parent, m.Region,
                m.Parent, m.Control, m.Support, null, 0, 0, null));
        var actors = ImmutableArray.CreateBuilder<ArmedOrganization>();
        foreach (var g in groups.Values.OrderBy(g => g.Id, StringComparer.Ordinal))
        {
            if (!Live(g.Host, g.Rival) || _owners.GetValueOrDefault(g.Region) != g.Host ||
                (state.Administration ?? []).Any(t => t.RegionId == g.Region && t.Administrator != g.Host)) continue;
            var host = countries[g.Host];
            var exclusion = Exclusion(host, local?.GetValueOrDefault(g.Region));
            var peace = order.Movements.Any(m => m.Region == g.Region &&
                m.Phase is "Peace agreement" or "Disarming" or "Reintegrated");
            var safety = host.Safety?.SenseOfSafety ?? 50;
            var support = Math.Clamp(g.Support + (exclusion - .25) * .8 - (peace ? 3 : 0), 0, 100);
            var strength = date == scenario.Start ? g.Strength : Math.Clamp(g.Strength +
                .016 * (support - safety) + Math.Min(.85, g.FundingUsd * 2) - (peace ? 4 : 0), 0, 100);
            if (strength < 3 && g.QuietMonths > 12) continue;
            // A missing opening budget or a temporary deficit suspends payments,
            // not the political relationship. A new patron must be able to pay.
            bool Eligible(string id) => id != g.Rival && id != g.Host && Live(id, g.Host) && !allied(id, g.Rival);
            var sponsor = peace ? null : g.Patron != null && Eligible(g.Patron) && opinion(g.Patron, g.Rival) < 25
                ? g.Patron : policies.Values.Where(p => p.MajorPower && p.Revisionism > 50 && Eligible(p.Country) &&
                    opinion(p.Country, g.Rival) < -35 && countries[p.Country].Budget?.Cash > 0 &&
                    opinion(p.Country, g.Host) >= 0).OrderBy(p => opinion(p.Country, g.Rival)).FirstOrDefault()?.Country;
            var attack = date > scenario.Start && strength > 20 && !peace && g.QuietMonths >= 2 &&
                Draw("armed-incident", g.Id) < .00042 * riskScale * strength * Math.Clamp((120 - safety) / 70, .4, 1.5);
            if (attack)
            {
                Record(g.Rival, g.Host, g.Region, "Terrorist incident", 18 + .4 * strength, g.Name);
                if (g.FundingUsd > 0 && g.Patron is { } payer && Live(g.Rival, payer))
                    Record(g.Rival, payer, g.Region, "Proxy conflict", 12 + .25 * strength, g.Name);
            }
            actors.Add(g with
            {
                Strength = strength,
                Support = support,
                Patron = sponsor,
                FundingUsd = 0,
                QuietMonths = attack ? 0 : g.QuietMonths + 1,
                LastIncident = attack ? date : g.LastIncident
            });
        }

        var protection = ImmutableArray.CreateBuilder<ProtectionCrisis>();
        foreach (var d in state.Disputes.Where(d => d.DomesticOpposition != null && d.WarSince != null &&
            d.PeaceOn == null && d.Chronicle is { CivilDeaths: >= 50, Days: >= 30 }))
        {
            var id = d.SideA;
            if (!policies.ContainsKey(id)) continue;
            var region = d.Battles.MaxBy(b => b.ActiveDays)?.RegionId;
            if (region == null) continue;
            var prior = old?.Protection.FirstOrDefault(p => p.Country == id && p.Region == region);
            var deaths = d.Chronicle!.CivilDeaths;
            if (deaths <= (prior?.CivilianDeaths ?? 0) && d.Chronicle.QuietDays >= 60) continue;
            var months = (prior?.Months ?? 0) + 1;
            var targeted = order.Movements.Any(m => m.Region == region && m.Identity >= .50) &&
                countries[id].Institutions?.Practice.Axes.CivilLiberties < 20;
            // Civilian losses alone cannot establish targeted intent. This separate,
            // fictional policy event requires prolonged persecution and fresh harm.
            var deliberate = prior?.Stage == "Genocidal campaign" ||
                targeted && months >= 6 && deaths > (prior?.CivilianDeaths ?? 0) && deaths >= 500 &&
                Draw("persecution-policy", region) < .025;
            var stage = deliberate ? "Genocidal campaign" : targeted ? "Targeted persecution" : "Civilian protection crisis";
            var responder = prior?.Intervening;
            if (months >= 3 && responder == null && (deliberate || deaths >= 250))
                responder = policies.Values.Where(p => p.MajorPower && p.Country != id && !allied(id, p.Country) &&
                    p.Orientation >= 45 && countries[p.Country].GovernmentSupport >= 50 &&
                    forces.GetValueOrDefault(p.Country)?.Governance?.CanAuthorize != false)
                    .OrderByDescending(p => p.Orientation).FirstOrDefault()?.Country;
            if (stage != prior?.Stage)
                events.Add(new($"{date:yyyyMMdd}/protection/{region}", "protection_crisis", date, id,
                    region, stage, "Civilian protection review", null));
            if (responder != null) Record(responder, id, region, "Humanitarian intervention", deliberate ? 65 : 35);
            protection.Add(new(id, region, months, stage, responder, prior?.Since ?? date, deaths));
        }
        return current with
        {
            Areas = areas.ToImmutable(),
            Incidents = [.. incidents],
            Organizations = actors.ToImmutable(),
            Protection = protection.ToImmutable()
        };

        double Naval(string id) => forces.GetValueOrDefault(id)?.Composition?.Services
            .FirstOrDefault(s => s.Plan.Branch == MilitaryBranch.Navy)?.Plan.SurfaceFleet ?? 0;
    }

    internal double WaterStress(string country, ConflictArea basin, IReadOnlyDictionary<string, RegionState>? local)
    {
        if (local == null) return 0;
        double weighted = 0, fields = 0;
        foreach (var id in basin.Basin)
        {
            if (_owners.GetValueOrDefault(id) != country || !local.TryGetValue(id, out var region)) continue;
            var area = region.RuralLand?.Land.Fields ?? 0;
            if (area <= 0) continue;
            weighted += area * BasinPressure(country, region);
            fields += area;
        }
        return fields > 0 ? weighted / fields : 0;
    }

    // A trade disruption alone is not a river dispute. Food shortages and
    // lost harvests amplify actual stress on farming. Both are already shares.
    internal static double BasinPressure(string country, RegionState? region)
    {
        if (region == null) return 0;
        var rain = region.Community?.DroughtStress ?? 0;
        var rationing = region.Community?.Resilience?.IrrigationShortage ?? 0;
        var stress = Math.Max(rain, Math.Max(region.RuralLand?.Land.FarmWaterStress ?? 0,
            rationing * IrrigationModel.Coverage(region, country)));
        var shortage = Math.Max(0, 1 - (region.Accounts?.StapleCoverage ?? 1));
        var lost = region.Accounts?.Food?.LastHarvestLoss ?? 0;
        var exposure = IrrigationModel.FarmWater(country) ?? .5;
        return Math.Clamp(exposure * stress * (1 + Math.Min(1, 2 * shortage + lost)), 0, 1);
    }

    internal static double MinorityPressure(CountryState host, CountryState partner, CommunityDistrict? d)
    {
        if (d is not { Exclusion: > 10, Grievance: > 14 } || host.Communities is not { } home ||
            partner.Communities is not { } abroad) return 0;
        var majority = home.Nationalities.Leading().Name;
        double tie = 0;
        foreach (var x in d.Nationalities)
            if (x.Name != PopulationGroups.Other && x.Name != majority)
                tie += x.Share * Math.Min(1, 4 * abroad.Nationalities.Share(x.Name));
        var diaspora = partner.Progress?.Diaspora.Any(x => x.Host == host.Id && x.Residents > 0) == true
            ? abroad.DiasporaVoice : 0;
        return Math.Clamp(tie * (d.Grievance - 14) / 100 * (1 + .01 * diaspora), 0, .6);
    }

    // Shared faith alone is neutral. Only exclusion under restricted civil rights
    // can mobilize a community with a substantial constituency across the border.
    internal static double CommunityPressure(CountryState host, CountryState other, FaithDistrict? local, double exclusion)
    {
        if (host.Faith is not { Freedom: < 55 } home || other.Faith is not { } neighbour ||
            local == null || exclusion <= 0 || local.Exclusion <= 0) return 0;
        var link = 0d;
        for (var k = 0; k < Beliefs.None; k++)
        {
            if (!Beliefs.Recognizable(k) || home.Shares[k] >= .5 || local.Shares[k] < .01 ||
                neighbour.Shares[k] < .15 || Beliefs.Covered(k, Beliefs.Official(home.Law.Established))) continue;
            link += Math.Min(local.Shares[k], neighbour.Shares[k]);
        }
        return Math.Min(.28, 2 * link) * exclusion * (1 - home.Freedom / 55) *
            Math.Min(1, local.Exclusion / 25) * (.5 + neighbour.Law.Protection / 200d);
    }

    private static double Exclusion(CountryState host, RegionState? region)
    {
        var rules = host.Institutions?.Practice.Axes;
        var deprivation = Math.Max(0, 60 - (region?.Satisfaction ?? 60));
        return Math.Clamp((deprivation + .4 * Math.Max(0, 50 - (rules?.CivilLiberties ?? 50))) *
            (1 - (rules?.Decentralization ?? 50) / 120) / 50, 0, 1);
    }

    private readonly Dictionary<string, string> _borders = Borders(scenario);
    private static Dictionary<string, string> Borders(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        var output = new Dictionary<string, string>();
        foreach (var link in scenario.Security?.FormationNetwork?.Links ?? [])
            if (!link.SeaCrossing && owners.TryGetValue(link.From, out var a) && owners.TryGetValue(link.To, out var b) && a != b)
                output.TryAdd(BilateralDiplomacy.Key(a, b), link.From);
        return output;
    }
}
