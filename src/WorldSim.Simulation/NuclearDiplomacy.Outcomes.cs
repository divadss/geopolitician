using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // One national, retrospective outcome. No selectable targets, flight paths,
    // warhead inventories or site coordinates are part of the world model.
    internal static string? Delivery(bool air, bool land, bool sea, double draw)
    {
        if (sea && (draw < .33 || !air && !land)) return "Submarine";
        if (air && (!land || draw > (sea ? .67 : .5))) return "Bomber";
        return land ? "Ballistic missile" : null;
    }

    private static bool HasCrew(DefenseState force, MilitaryBranch branch) =>
        force.Composition is { } roster && ArmyFormations.For(roster).Any(g => g.Branch == branch && g.Personnel > 0);

    private bool Aircraft(DefenseState force, DateOnly date, EquipmentType type) =>
        HasCrew(force, MilitaryBranch.Air) && force.Sustainment is not { AirCoverage: <= 0 } &&
        EquipmentRoster.DetailedAt(rules, force.CountryId, date, force).Any(entry => entry.Category == EquipmentCategory.Aircraft &&
            ((entry.Groups ?? []).Any(group => group.Type == type && (group.ReadyCount ?? group.Count) > 0) ||
             entry.Type == type && entry.Count > 0 && entry.Groups == null));

    internal string? Means(DefenseState force, DateOnly date, double draw)
    {
        var air = Aircraft(force, date, EquipmentType.Bombers);
        var sea = HasCrew(force, MilitaryBranch.Navy) && NavalCapabilities.Read(rules, force, date).SecondStrike > 0;
        // In the world roster strategic personnel are included in the armed
        // services. It does not publish an independent launcher inventory.
        var land = force.Composition?.Services.Any(s => s.Plan.Branch == MilitaryBranch.Strategic &&
            (s.Plan.Personnel > 0 || !string.IsNullOrEmpty(s.Plan.StrategicStatus))) == true ||
            scenario.GlobalCalibration &&
            HasCrew(force, MilitaryBranch.Land) && force is { ApprovedMonthlyBudget: > 0, Readiness: > 0 };
        return Delivery(air, land, sea, draw);
    }

    internal static int Interceptions(int units, bool protectedArea, double readiness, double draw)
    {
        if (!protectedArea || units <= 0) return 0;
        // One draw from a binomial distribution over abstract game units.
        // Even a multi-unit event can be stopped completely or pass unopposed.
        var chance = Math.Clamp(readiness / 100, 0, 1) * .45;
        if (chance == 0) return 0;
        var probability = Math.Pow(1 - chance, units);
        for (var k = 0; k < units; k++)
        {
            if (draw < probability) return k;
            draw -= probability;
            probability *= (units - k) * chance / ((k + 1) * (1 - chance));
        }
        return units;
    }

    private int Stopped(DefenseState? defender, string delivery, int units, DateOnly date, double draw)
    {
        if (defender == null || defender.Governance?.CanContinue == false) return 0;
        var country = defender.CountryId;
        var aircraft = delivery == "Bomber";
        var coverage = 0;
        foreach (var defense in rules.AirDefenses ?? [])
        {
            if (defense.CountryId != country) continue;
            if (aircraft && defense.Systems > 0) coverage = Math.Max(coverage, defense.Level);
            if (!aircraft && defense.MissileDefenseSystems > 0)
                coverage = Math.Max(coverage, defense.MissileDefenseLevel);
        }
        if (aircraft && Aircraft(defender, date, EquipmentType.Fighters)) coverage = Math.Max(coverage, 100);
        if (!aircraft && defender.Sustainment?.Capacity is { AirTraining: > 0 } && HasCrew(defender, MilitaryBranch.Air))
            coverage = Math.Max(coverage, AirSupport.MissileDefence(country, date.Year,
                rules.EquipmentEstimates?.GetValueOrDefault(country)?.TechBaseline ?? 0, true));
        return Interceptions(units, coverage > 0, Math.Min(coverage, defender.Readiness), draw);
    }

    // Sample a reporting region for the humanitarian simulation. This is not a
    // targeting model. Sovereignty and eligibility are evaluated at the view date.
    private string? AffectedRegion(SecurityState state, string country, DateOnly on, double draw)
    {
        var areas = new List<string>();
        foreach (var owner in scenario.Countries)
            foreach (var region in owner.Regions)
                if ((state.SovereignAt(region.Id, on) ?? owner.Id) == country) areas.Add(region.Id);
        if (areas.Count == 0) return null;
        return areas[(int)(draw * areas.Count)];
    }

    internal static string Extent(int delivered, int magnitude, int recent)
    {
        var scale = delivered * magnitude + recent;
        return scale switch
        {
            <= 0 => "Intercepted",
            1 => "Local",
            <= 3 => "Regional",
            <= 6 => "National",
            <= 10 => "International",
            _ => "Global"
        };
    }

    private (SecurityState State, NuclearAffairs Affairs, string Ruling) Resolve(SecurityState state,
        NuclearAffairs affairs, Question request, NuclearCouncil council, DefenseState force,
        DateOnly date, CrisisDiplomacy diplomacy, ImmutableArray<WorldEvent>.Builder events)
    {
        var war = request.War;
        var actor = request.Country;
        var other = request.Opponent;
        var position = affairs.Countries[actor];
        var policy = position.Doctrine!;
        var key = FormattableString.Invariant($"{date:yyyyMMdd}/nuclear/{war.Id}/{actor}");
        var delivery = Means(force, date, Roll(key, "reported means", date));
        var region = AffectedRegion(state, other, date, Roll(key, "relief area", date));
        if (delivery == null || region == null)
        {
            const string reason = "Capability unavailable";
            events.Add(new(key, "nuclear_council", date, actor, null, "Restraint", reason, council.EventId, PartnerCountryId: other));
            return (state, affairs with
            { Minutes = Record(affairs.Minutes, new(key, date, actor, other, war.Id, "Restraint", reason)) }, reason);
        }

        var magnitude = Roll(key, "severity", date) switch { < .55 => 1, < .9 => 2, _ => 3 };
        var committed = Math.Min(policy.Available, Roll(key, "size", date) switch { < .58 => 1, < .9 => 2, _ => 3 });
        var stopped = Stopped(state.Defense.FirstOrDefault(d => d.CountryId == other), delivery,
            committed, date, Roll(key, "interception", date));
        var reached = committed - stopped;
        var confirmed = reached > 0;
        var preceding = (affairs.Reports ?? []).Where(r => r.Action != null && r.On <= date &&
            date.DayNumber - r.On.DayNumber < 90).Sum(r => r.Action!.Magnitude * r.Action.Reached);
        var extent = Extent(reached, magnitude, confirmed ? preceding : 0);
        var breach = request.Answer == null && policy.Pledged;
        var action = new NuclearAction(actor, delivery, committed, stopped, magnitude, extent, confirmed ? region : null,
            request.Answer?.EventId, breach);
        var id = key + (request.Answer == null ? "/first" : "/response");
        var report = new NuclearCrisisReport(id, war.Id, council.WarSince, date, war.SideA, war.SideB,
            UsedBy: confirmed ? actor : null)
        { Action = action };
        var title = !confirmed ? "Nuclear attack intercepted" :
            stopped > 0 ? "Partial interception confirmed" :
            request.Answer == null ? "Nuclear use confirmed" : "Nuclear response confirmed";
        var cause = request.Answer?.EventId ?? council.EventId;
        events.Add(new(id, confirmed ? "nuclear_use" : "nuclear_interception", date, actor, action.RegionId, title,
            confirmed ? "Civil protection and emergency consultations activated." :
            "No impact has been confirmed.", cause, PartnerCountryId: other));
        var minutes = Record(affairs.Minutes, new(id, date, actor, other, war.Id, title, delivery));
        if (breach)
        {
            events.Add(new(id + "/breach", "nuclear_breach", date, actor, null, "First-use pledge broken",
                "International confidence in security assurances has fallen.", id, PartnerCountryId: other));
            minutes = Record(minutes, new(id + "/breach", date, actor, other, war.Id,
                "First-use pledge broken", "Loss of trust"));
        }

        war = state.Disputes.Single(d => d.Id == war.Id);
        var recipient = affairs.Countries[other];
        var burden = confirmed ? action.Burden : 0;
        var shock = confirmed ? Math.Min(.55, .12 + .25 * burden + .02 * preceding) : .06;
        // Both societies remember the episode. Retaliation does not erase the first mover's record.
        NuclearPosition Remember(NuclearPosition before, NuclearDoctrine? doctrine) => before with
        {
            Concern = Math.Min(100, before.Concern + 15 + burden * 48),
            DisarmamentSupport = Math.Min(100, before.DisarmamentSupport + 8 + burden * 17),
            Doctrine = doctrine == null ? null : doctrine with { Memory = Math.Min(1, doctrine.Memory + .3 + burden) }
        };
        var perpetrator = Remember(position, policy with
        {
            Reserve = policy.Reserve - committed,
            Credibility = breach ? .05 : policy.Credibility * .65,
            ReviewStarted = breach ? date : policy.ReviewStarted,
            BreachOn = breach ? date : policy.BreachOn
        });
        var climate = confirmed && extent is "International" or "Global" ?
            Math.Min(1, affairs.ClimateStress + burden * (extent == "Global" ? .75 : .25)) : affairs.ClimateStress;
        if (confirmed && shock >= affairs.MarketShock)
            events.Add(new(id + "/markets", "nuclear_economic_shock", date, other, region, "Markets disrupted",
                "The humanitarian emergency disrupted cross-border deliveries, credit and travel.", id,
                PartnerCountryId: actor));
        var result = affairs with
        {
            Countries = affairs.Countries.SetItem(actor, perpetrator).SetItem(other, Remember(recipient, recipient.Doctrine)),
            Minutes = minutes,
            Reports = (affairs.Reports ?? []).Add(report),
            MarketShock = Math.Max(affairs.MarketShock, shock),
            MarketCause = shock >= affairs.MarketShock ? id : affairs.MarketCause,
            ClimateStress = climate,
            Crises = affairs.Crises.RemoveAll(c => c.DisputeId == war.Id)
                .Add(new(war.Id, id, date, "Emergency international session"))
        };
        var updated = diplomacy.ReactToNuclearIncident(war, actor, date, result, breach);
        state = state with { Disputes = state.Disputes.Replace(war, updated) };
        if (confirmed)
        {
            result = NuclearAftermath.Register(result, region, other, id, date, burden);
            state = NuclearAftermath.Disrupt(state, region, burden, date);
        }
        return (state, result, title);
    }
}
