using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class ConflictCalendar(Scenario scenario, SecurityDefinition rules)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly HashSet<string> _nuclear = (rules.NuclearReserves ?? []).Where(r => r.GameUnits > 0)
        .Select(r => r.CountryId).Concat((scenario.History?.NuclearPolicies ?? new Dictionary<string, NuclearPolicy>())
            .Where(p => p.Value.Warheads is { Count: > 0 })
            .Select(p => p.Key)).ToHashSet();
    private readonly Dictionary<string, double> _trade = TradeExposure(scenario);

    private static Dictionary<string, double> TradeExposure(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        var rates = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var economies = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.Sum(r => r.MonthlyOutputMillions) / rates[c.CurrencyId]);
        var weights = new Dictionary<string, double>();
        foreach (var link in scenario.IndustrialTrade)
        {
            if (!owners.TryGetValue(link.FromRegionId, out var a) || !owners.TryGetValue(link.ToRegionId, out var b) || a == b) continue;
            var pair = BilateralDiplomacy.Key(a, b);
            var mutual = link.MonthlyValueUsdMillions / Math.Max(1, Math.Sqrt(economies[a] * economies[b]));
            weights[pair] = Math.Min(1, weights.GetValueOrDefault(pair) + 35 * mutual);
        }
        return weights;
    }

    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(c => c.Id);
    private readonly Dictionary<string, DisputeDefinition> _definitions = rules.Disputes.ToDictionary(d => d.Id);
    private readonly ILookup<string, FoodAidOffer> _aid = (rules.FoodAid ?? []).Where(a => a.ActiveDisputeId != null)
        .ToLookup(a => a.ActiveDisputeId!);

    private double Draw(string key, DateOnly date, string purpose)
    {
        var keyBytes = Encoding.UTF8.GetBytes(FormattableString.Invariant($"{scenario.EventSeed}:{key}:{date.DayNumber}:{purpose}"));
        var hash = SHA256.HashData(keyBytes);
        return (hash[0] * 256 + hash[1]) / 65536d;
    }

    // Compare the affected region with the rest of the country. Small regions cannot
    // dominate the benchmark, and a national downturn alone cannot create a regional gap.
    internal static double Strain(CountryDefinition country, string regionId, IReadOnlyDictionary<string, RegionState> observations)
    {
        var local = observations[regionId];
        double weight = 0, satisfaction = 0, jobs = 0;
        foreach (var region in country.Regions)
        {
            if (region.Id == regionId) continue;
            var state = observations[region.Id];
            weight += region.Population;
            satisfaction += state.Satisfaction * region.Population;
            jobs += state.Employment * region.Population;
        }
        if (weight <= 0) return 0;
        var gap = Math.Max(0, satisfaction / weight - local.Satisfaction) +
            50 * Math.Max(0, jobs / weight - local.Employment);
        if (local.District?.Movement is { } movement)
            gap += 24 * movement.Organization + 32 * movement.ControlLoss;
        return Math.Round(Math.Min(100, gap), 2);
    }

    public DisputeState Review(DisputeState dispute, SecurityState security, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, BilateralIssues issues, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        Dictionary<string, RegionState>? observations = null)
    {
        var a = countries[dispute.SideA];
        var b = countries[dispute.SideB];
        var domestic = dispute.DomesticOpposition is not null;
        var active = dispute.WarSince.HasValue && dispute.PeaceOn is null;
        var old = dispute.Politics;
        var previous = old?.Pressure ?? 0;
        var dormant = dispute.PeaceOn is { } peace && date.DayNumber - peace.DayNumber < 365;
        var grievance = Math.Max(issues.Pressure(a.Id, b.Id), issues.Pressure(b.Id, a.Id));
        if (dispute.PeaceOn != null && dispute.Chronicle is { } past)
            grievance += past.Grievance * (past.Agreement?.Autonomy == true ? .08 : .22);
        var safety = a.Safety?.SenseOfSafety ?? 60;
        var unrest = a.Development?.Pressure is { Months: >= 3, Stage: "Public protests" or "Confidence crisis" };
        if (dispute.PeaceOn.HasValue && !domestic && grievance < 12 && previous == 0)
        {
            // A stable agreement gradually restores trust. A fresh restriction interrupts recovery.
            var recovery = 0.6;
            if (dispute.Responsibility is { } episode)
                recovery *= 1 - .8 * episode.Severity * Math.Exp(-(date.DayNumber - dispute.PeaceOn.Value.DayNumber) / 1825d);
            double Reconcile(double opinion) => opinion < 0 ? Math.Min(0, opinion + recovery) : opinion;
            dispute = dispute with { AttitudeA = Reconcile(dispute.AttitudeA), AttitudeB = Reconcile(dispute.AttitudeB) };
        }
        var hostility = Math.Max(0, -Math.Min(dispute.AttitudeA, dispute.AttitudeB));
        var input = _definitions[dispute.Id];
        var local = domestic && input.Modeled && observations is not null
            ? Strain(_countries[a.Id], input.Fronts[0].RegionId, observations) : 0;
        var hunger = domestic && input.Modeled && observations != null &&
            observations.TryGetValue(input.Fronts[0].RegionId, out var affected) ? Nutrition.Risk(affected) : 0;
        unrest |= hunger > .55;
        var divided = local >= 12 && a.GovernmentSupport < 55;
        var fragile = domestic && (safety < 50 && a.GovernmentSupport < 48 || unrest && a.GovernmentSupport < 45);
        var recurrent = dispute.PeaceOn.HasValue;
        var regional = issues.Incident(a.Id, b.Id);
        var localThreat = regional?.Pressure >= 12;
        var frontier = domestic ? null : issues.Frontier(a.Id, b.Id);
        var unstable = a.Politics?.Power is { Stability: < 38 } or { Legitimacy: < 32 };
        var breakdown = a.Politics?.Direction?.Breakdown ?? 0;
        var tension = domestic ? breakdown > .12 || (fragile || divided) && (unstable || unrest || divided && safety < 45 || localThreat) :
            localThreat || hostility >= (recurrent ? 48 : 40) || grievance >= 22 && hostility >= 20;
        var chance = recurrent ? .004 / (1 + (dispute.EarlierWars?.Length ?? 0)) : domestic ? .0025 : .0065;
        // A near miss is a diplomatic incident. A repeated incursion
        // amid hostility may open a crisis, still subject to the normal
        // consultation, authorization, deterrence and access checks.
        if (frontier is { Incidents: >= 2 } && hostility >= 15)
        {
            tension = true;
            chance += Math.Min(.07, frontier.Pressure * .001);
        }
        if (localThreat) chance += Math.Min(.15, regional!.Pressure * .0017);
        var mutualDeterrent = !domestic && NuclearDiplomacy.HoldsReserve(security.NuclearAffairs, a.Id, _nuclear.Contains(a.Id)) &&
            NuclearDiplomacy.HoldsReserve(security.NuclearAffairs, b.Id, _nuclear.Contains(b.Id));
        var dependence = domestic ? 0 : _trade.GetValueOrDefault(BilateralDiplomacy.Key(a.Id, b.Id));
        if (domestic) chance += .035 * breakdown + .012 * hunger;
        else chance *= 1 + 1.25 * (a.Politics?.Direction?.Escalation ?? 0);
        if (mutualDeterrent) chance *= .35;
        chance *= 1 - .6 * dependence;
        if (dispute.PeaceOn is { } pastPeace)
        {
            var years = (date.DayNumber - pastPeace.DayNumber) / 365.25;
            var memory = Math.Exp(-years / 8);
            var burden = Math.Min(1, (dispute.Chronicle?.Days ?? 0) / 90d);
            chance *= 1 - .65 * memory * burden;
            if (dispute.Chronicle?.Agreement is { Recognition: < 50 }) chance *= 1 + .4 * memory;
        }
        var rivalry = domestic ? null : issues.Rivalry(a.Id, b.Id);
        if (rivalry is { HybridMonths: >= 3, Pressure: >= 12 })
        {
            // An ongoing campaign can rupture relations before the official score turns hostile.
            tension = true;
            chance *= 1 + Math.Min(2, rivalry.HybridMonths / 6d);
        }
        var strategy = StrategicReview.Last(a);
        if (strategy != null)
        {
            if (domestic)
            {
                var mobilized = a.Progress!.Mobilization;
                tension |= mobilized > .37 && (fragile || divided || unstable);
                if (tension) chance += .018 * mobilized + (fragile && unstable ? .005 : 0);
            }
            else if (tension)
            {
                var assertive = strategy.Doctrine == "Assertive" || StrategicReview.Last(b)?.Doctrine == "Assertive";
                chance *= 1 + .9 * Math.Max(strategy.Alert, StrategicReview.Last(b)?.Alert ?? 0)
                    + (assertive ? .6 : 0);
            }
        }
        var incident = !active && !dormant && tension &&
            forces.GetValueOrDefault(a.Id)?.ActivePersonnel > 0 && forces.GetValueOrDefault(b.Id)?.ActivePersonnel > 0 &&
            Draw(dispute.Id, date, "crisis") < chance;
        if (!active && !incident && previous <= 0) return dispute;
        var cause = old?.Cause ?? dispute.Name;
        if (incident && previous <= 0)
            cause = (divided, domestic, grievance, recurrent) switch
            {
                (_, _, _, _) when localThreat => regional!.Cause,
                (_, _, _, _) when frontier is { Incidents: >= 2 } => "Repeated cross-border fighting",
                (true, _, _, _) => "Regional disparities prompt demands for autonomy",
                (_, true, _, _) => "Domestic dispute amid weak public confidence",
                (_, _, _, _) when rivalry is { Pressure: >= 12 } => rivalry switch
                {
                    { Exposed: true } => "Foreign interference exposed",
                    { AlliancePressure: >= 25 } => "Expansion of a rival alliance",
                    { AccessLoss: >= 25 } => "Loss of foreign basing rights",
                    { Realignment: >= 20 } => "Regional political realignment",
                    _ => "Dispute over regional influence and territory"
                },
                (_, _, >= 12, _) => "Unresolved economic restrictions",
                (_, _, _, true) => "Disputed terms of the previous settlement",
                _ => "Diplomatic rupture over regional authority"
            };
        var concessions = (a.Institutions?.Practice.Axes.Decentralization ?? 50) / 100;
        var talks = domestic ? .22 + .24 * concessions : .28 + .15 * dependence + (mutualDeterrent ? .16 : 0);
        // Only a newly confirmed severe incident in an already hostile relationship
        // can shorten the normal review. It still needs authority and a feasible response.
        var acute = !domestic && incident && regional is { Pressure: >= 38 } &&
            date.DayNumber - regional.On.DayNumber is >= 0 and <= 31 && hostility >= 35;
        var pressure = active ? previous : dormant ? 0 : incident ? Math.Min(100, previous + (acute ? 78 : 45))
            : Math.Clamp(previous + (tension ? 12 - 3 * dependence - (mutualDeterrent ? 3 : 0) : -16) -
                (Draw(dispute.Id, date, "talks") < talks ? 30 : 0), 0, 100);
        var demand = acute && old?.Demand == null ? null :
            StrategicDiplomacy.Negotiate(dispute, a, b, forces, security, date, pressure,
            Draw(dispute.Id, date, "resolve"));
        if (demand != null && demand != old?.Demand)
        {
            if (demand.Status == "Accepted")
            {
                pressure = 0;
                dispute = dispute with
                {
                    AttitudeA = Math.Min(100, dispute.AttitudeA + 8),
                    AttitudeB = Math.Min(100, dispute.AttitudeB + 8),
                    LastConsultation = date
                };
            }
            else if (demand.Status == "Refused") pressure = Math.Min(100, pressure + 18 * demand.PerceivedOdds);
            Report("diplomatic_demand", demand.Request, $"{demand.Issuer} → {demand.Target} · {demand.Status}");
            if (demand.Challenged)
                events.Add(new($"{date:yyyy-MM-dd}-claim-{dispute.Id}", "claim_challenged", date, demand.Target,
                    null, "Claim disputed", demand.Request, null, PartnerCountryId: demand.Issuer));
        }
        var backing = active ? StrategicDiplomacy.Support(dispute, a, b, countries, forces) : null;
        if (backing != null && old?.Backing?.Sponsor != backing.Sponsor)
            Report("proxy_support", "Military assistance", $"{backing.Sponsor} → {backing.Recipient}");
        var age = pressure > 0 ? (old?.Months ?? 0) + 1 : 0;
        var politics = new ConflictPolitics(cause, pressure, age, dispute.ObjectiveA, dispute.ObjectiveB,
            old?.Responses ?? [], old?.Timeline ?? [], local)
        {
            Demand = demand,
            Backing = backing,
            Acute = acute,
            LastBlock = !active && pressure > 0 ? old?.LastBlock : null
        };
        if (incident && previous == 0)
        {
            politics = Mark(politics, date, cause);
            Report(domestic ? "domestic_crisis" : "international_crisis", "Governments review a new crisis", cause);
            dispute = dispute with { Decision = cause, LastConsultation = date };
        }
        else if (!active && pressure == 0 && previous > 0)
        {
            const string resolved = "Consultations reduced political pressure";
            politics = Mark(politics, date, resolved);
            Report("crisis_eased", "Crisis eases", resolved);
            dispute = dispute with { Decision = resolved };
        }
        if (active)
        {
            var responses = Responses(dispute, security, date)
                .Where(r => !politics.Responses.Any(p => p.CountryId == r.CountryId && p.Decision == r.Decision)).ToImmutableArray();
            if (!responses.IsEmpty)
            {
                politics = politics with { Responses = [.. politics.Responses.Where(p => !responses.Any(r => r.CountryId == p.CountryId)), .. responses] };
                foreach (var response in responses)
                    events.Add(new($"{date:yyyy-MM-dd}-foreign_response-{dispute.Id}-{response.CountryId}", "foreign_response",
                        date, response.CountryId, null, response.Decision, $"{dispute.Name} · {response.Basis}", null,
                        PartnerCountryId: response.Partner));
            }
            var goalA = Goal(a, forces.GetValueOrDefault(a.Id), dispute.ObjectiveA);
            var goalB = domestic ? (a.GovernmentSupport > 55 ? "Seek a settlement" : dispute.ObjectiveB)
                : Goal(b, forces.GetValueOrDefault(b.Id), dispute.ObjectiveB);
            if (dispute.Campaign is { } campaign && security.CivilConflicts?.FirstOrDefault(c =>
                c.CountryId == campaign.Defender && c.ResolvedOn == null) is { } civil)
            {
                var home = civil.TransferOn != null ? "Seek a settlement" : "Preserve civil authority";
                if (goalA != "Seek a settlement") goalA = a.Id == civil.CountryId ? home : civil.Objective;
                if (goalB != "Seek a settlement") goalB = b.Id == civil.CountryId ? home : civil.Objective;
            }
            if (goalA != old?.GoalA || goalB != old?.GoalB)
                politics = Mark(politics, date, $"{goalA} / {goalB}");
            politics = politics with { GoalA = goalA, GoalB = goalB };
        }
        return dispute with { Politics = politics };

        void Report(string type, string title, string reason) => events.Add(new($"{date:yyyy-MM-dd}-{type}-{dispute.Id}",
            type, date, dispute.SideA, null, title, reason, null, PartnerCountryId: domestic ? null : dispute.SideB));
    }

    private static string Goal(CountryState country, DefenseState? force, string objective)
    {
        var service = force?.Service;
        var debt = country.Debt / Math.Max(1, (service?.Output ?? 0) * 12);
        var responsiveness = (country.Institutions?.Practice.Axes.Competition ?? 50) / 100;
        var cost = 18 * (1 - (force?.Stores?.Availability ?? 1)) + 15 * (force?.Stores?.Administration ?? 0) +
            (service?.Weariness ?? 0) * (0.8 + 0.4 * responsiveness) + Math.Min(20, debt * 10) +
            (country.Development?.Policy.Priority == "Debt stabilization" ? 10 : 0);
        return cost >= 42 || country.GovernmentSupport < 38 ? "Seek a settlement" : objective;
    }

    internal const double MinimumBackingForWar = 45;

    internal static double PoliticalBacking(CountryState c)
    {
        if (c.Politics?.Power is not { } power) return c.GovernmentSupport;
        var checks = c.Institutions?.Practice.Axes.ExecutiveChecks ?? power.Competition;
        var eliteWeight = .6 * Math.Clamp(1 - (.65 * power.Competition + .35 * checks) / 75, 0, 1);
        return (1 - eliteWeight) * c.GovernmentSupport + eliteWeight * (.7 * power.Loyalty + .3 * power.Legitimacy);
    }

    // Assurance and the rival's own deterrent are alternatives in CrisisDiplomacy.
    // Avoid adding the full marginal cost again near the upper end of the pressure scale.
    internal static double Deterrence(double political, double restraint)
    {
        var combined = political + restraint;
        return combined <= 18 ? combined : 18 + .4 * (combined - 18);
    }

    public static string? Initiator(DisputeState dispute, Dictionary<string, CountryState> countries,
        IReadOnlyDictionary<string, DefenseState> forces, NuclearAffairs? affairs = null)
    {
        return Decision(dispute, countries, forces, affairs).Actor;
    }

    internal static (string? Actor, string Reason) Decision(DisputeState dispute,
        Dictionary<string, CountryState> countries, IReadOnlyDictionary<string, DefenseState> forces, NuclearAffairs? affairs)
    {
        if (dispute.Politics is not { Pressure: >= 72 } policy) return (null, "Insufficient pressure");
        if (policy.Months < 3 && !policy.Acute) return (null, "Crisis under review");
        var a = countries[dispute.SideA];
        var b = countries[dispute.SideB];
        if (a.Institutions?.HasState == false || b.Institutions?.HasState == false) return (null, "No state authority");
        if (forces.GetValueOrDefault(a.Id)?.ActivePersonnel is not > 0 || forces.GetValueOrDefault(b.Id)?.ActivePersonnel is not > 0)
            return (null, "No active forces");
        if (dispute.DomesticOpposition is not null)
        {
            var domesticCrisis = a.Politics?.Direction?.Breakdown > .12 || a.GovernmentSupport < 48 && (a.Safety?.SenseOfSafety < 50 ||
                a.Development?.Pressure is { Months: >= 3, Stage: "Public protests" or "Confidence crisis" });
            return domesticCrisis || policy.RegionalStrain >= 12 && a.GovernmentSupport < 55
                ? (a.Id, "") : (null, "Domestic stability");
        }
        var review = dispute.Escalation?.LastOrDefault();
        var restraint = NuclearDiplomacy.Restraint(affairs, dispute, review);
        if (policy.Demand is { Status: "Pending" }) return (null, "Ultimatum pending");
        var blockA = Block(a, review?.ViewedByA, restraint.A);
        var blockB = Block(b, review?.ViewedByB, restraint.B);
        if (blockA != null && blockB != null) return (null, dispute.AttitudeA <= dispute.AttitudeB ? blockA : blockB);
        return (blockA == null && (blockB != null || dispute.AttitudeA <= dispute.AttitudeB) ? a.Id : b.Id, "");

        string? Block(CountryState government, EscalationAssessment? assessment, double caution)
        {
            var force = forces[government.Id];
            if (force.Governance?.CanAuthorize == false) return "Authorization withheld";
            if (PoliticalBacking(government) < MinimumBackingForWar) return "Insufficient political backing";
            var margin = policy.Pressure - 72 + 9 * (government.Politics?.Direction?.Escalation ?? 0) + (policy.Demand is { Status: "Refused" } rejected &&
                rejected.Issuer == government.Id ? 10 * rejected.PerceivedOdds : 0);
            var cost = Deterrence(assessment?.PoliticalCost ?? 0, caution);
            if (margin < cost) return "Deterrence";
            return margin < cost + (force.Service?.Weariness ?? 0) / 2 ? "War weariness" : null;
        }
    }

    private IEnumerable<ForeignResponse> Responses(DisputeState dispute,
        SecurityState security, DateOnly date)
    {
        var responded = new HashSet<string>(StringComparer.Ordinal) { dispute.SideA, dispute.SideB };
        foreach (var decision in (dispute.Councils ?? []).SelectMany(c => c.Decisions))
            responded.Add(decision.CountryId);
        foreach (var aid in _aid[dispute.Id])
        {
            var id = _owners[aid.FromRegion];
            if (!responded.Add(id)) continue;
            var pledged = security.FoodAid?.Any(item => item.Id == aid.Id && item.PledgedOn >= dispute.WarSince) == true;
            yield return new(id, _owners[aid.ToRegion], pledged ? "Pledged food aid" : "Neutral", aid.Purpose, date, pledged ? 3 : 0);
        }
    }

    public static ConflictPolitics Mark(ConflictPolitics politics, DateOnly date, string decision) =>
        politics with { Timeline = politics.Timeline.Add(new(date, decision)) };
}
