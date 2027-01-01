using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Assess a public declaration once. A change of cabinet or an offer of
// narrower terms does not rewrite the cause of the original war.
internal static class WarAccountability
{
    internal static double Severity(string goal, bool occupied, bool assuranceBreach)
    {
        if (occupied && !CampaignAims.Existential(goal) || goal is CampaignAims.Liberate or "Restore borders" or "Protect ally" or "Defend territory" or "National survival")
            return 0;
        var severity = goal switch
        {
            CampaignAims.Annex or CampaignAims.Several or CampaignAims.Partition or CampaignAims.Puppet => 1,
            CampaignAims.Surrender or CampaignAims.Protectorate or CampaignAims.Friendly or CampaignAims.Overthrow => .92,
            CampaignAims.Historic => .78,
            "Territorial control" or "Control passage" or "Unification" or "Resource access" => 1,
            "Regime change" or "Capitulation" => .88,
            "Limited action" or "Reduce threat" => .5,
            _ => .65
        };
        return assuranceBreach ? 1 : severity;
    }

    internal static bool Severe(DisputeState war) => war.Responsibility is { Severity: >= .8 } r &&
        r.Since == war.WarSince && r.Attacker == war.Initiator;

    // War damage and loss of political support threaten the government that
    // chose the campaign. Do not penalize the next cabinet for its predecessor.
    internal static double DefeatPressure(DisputeState war, WarMandate mandate, DateOnly date)
    {
        if (!Severe(war) || mandate.Country != war.Initiator || war.Chronicle?.FirstContact == null ||
            mandate.Position == "Objective reached" || mandate.Primary.Progress >= 90) return 0;
        var months = war.PeaceOn is { } end ? Math.Max(0, date.DayNumber - end.DayNumber) / 30d : 0;
        var losses = (mandate.Killed + .25 * mandate.Wounded) / Math.Max(1, mandate.Entry.Personnel);
        var backlash = Math.Clamp((55 - mandate.Support) / 40, 0, 1);
        var failure = Math.Clamp(losses * 10 + mandate.Exhaustion / 120 + mandate.StalledMonths / 18d, 0, 1);
        var disarray = mandate.Briefing is { ContactDays: > 0 } report
            ? Math.Min(1, (report.Retreats + .25 * report.Blackouts) / report.ContactDays) : 0;
        return (24 + 6 * disarray) * failure * backlash * Math.Max(0, 1 - months / 18);
    }

    internal static double Compensation(DisputeState war, ConflictHistory history, WarMandate attacker, WarMandate defender)
    {
        if (!Severe(war) || history.FirstContact == null || attacker.Country != war.Initiator ||
            attacker.Primary.Progress >= 85 || defender.Position == "Unable to continue" ||
            attacker.Willingness < 45 || !attacker.OpenToPeace) return 0;
        var loss = Math.Max(0, history.CapitalLossUsd) + Math.Max(0, defender.CostUsd) * .25;
        var ceiling = Math.Max(0, attacker.Entry.Output) * .03;
        var payment = Math.Min(ceiling, loss * .15 * (1 - attacker.Primary.Progress / 100));
        return payment >= .001 ? payment : 0;
    }

    internal static WorldState OnDeclaration(Scenario scenario, WorldState world)
    {
        if (world.Security is not { } security) return world;
        var date = world.Date;
        bool New(DisputeState w) => w.WarSince == date && w.PeaceOn == null && w.DomesticOpposition == null &&
            w.SideA != w.SideB && w.Responsibility?.Since != date &&
            (w.Initiator == w.SideA || w.Initiator == w.SideB);
        if (!security.Disputes.Any(New)) return world;

        var wars = security.Disputes.ToBuilder();
        var relations = (security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty).ToBuilder();
        var countries = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var pairIndex = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < wars.Count; i++)
        {
            var w = wars[i];
            if (w.DomesticOpposition != null) continue;
            var key = BilateralDiplomacy.Key(w.SideA, w.SideB);
            if (!pairIndex.TryGetValue(key, out var list)) pairIndex.Add(key, list = []);
            list.Add(i);
        }
        var pairs = BilateralDiplomacy.IndexDisputes(security.Disputes,
            scenario.Security!.Disputes.Where(w => w.Modeled).Select(w => w.Id).ToHashSet());
        double Opinion(string a, string b) => BilateralDiplomacy.Score(a, b,
            BilateralDiplomacy.Opening(scenario.Security, a, b),
            pairs.GetValueOrDefault(BilateralDiplomacy.Key(a, b)), security.DiplomaticRelations).FromFirst;

        // Only the observer changes its assessment. Keep the two diplomatic
        // stores in sync, without triggering a new war via the -100 threshold.
        void Protest(string observer, string actor, double cost)
        {
            var key = BilateralDiplomacy.Key(observer, actor);
            var first = string.CompareOrdinal(observer, actor) < 0;
            var a = first ? observer : actor;
            var b = first ? actor : observer;
            var old = BilateralDiplomacy.Score(a, b, BilateralDiplomacy.Opening(scenario.Security, a, b), null, relations);
            double Reduce(double v) => Math.Min(v, Math.Max(-99, v - cost));
            relations[key] = first ? old with { FromFirst = Reduce(old.FromFirst) } : old with { FromSecond = Reduce(old.FromSecond) };
            if (!pairIndex.TryGetValue(key, out var indexes)) return;
            foreach (var i in indexes)
            {
                var w = wars[i];
                wars[i] = w.SideA == observer ? w with { AttitudeA = Reduce(w.AttitudeA) } :
                    w with { AttitudeB = Reduce(w.AttitudeB) };
            }
        }

        foreach (var (index, w) in security.Disputes.Index())
        {
            if (!New(w)) continue;
            var actor = w.Initiator!;
            var victim = actor == w.SideA ? w.SideB : w.SideA;
            var goal = w.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == actor)?.Primary.Goal ??
                (actor == w.SideA ? w.ObjectiveA : w.ObjectiveB);
            var reclaim = security.Occupations?.Any(o => o.Controller == victim && o.Sovereign == actor) == true ||
                security.Disputes.Any(x => x.Id != w.Id && x.PeaceOn == null && x.WarSince < date &&
                    x.Initiator == victim && x.Opposes(actor, victim, date));
            var breach = security.WarRelations?.Assurances.Any(a => a.Protected == victim && a.Against == actor &&
                a.From <= date && a.Until >= date) == true;
            var severity = Severity(goal, reclaim, breach);
            var coalition = ImmutableArray.CreateBuilder<string>();
            var partners = (security.DefensePacts ?? []).Where(p => p.DissolvedOn == null && p.Since <= date &&
                p.Members.Contains(victim)).SelectMany(p => p.Members).ToHashSet();

            var exposed = (security.DefensePacts ?? []).Where(p => p.DissolvedOn == null && p.Since <= date &&
                p.Members.Contains(actor)).SelectMany(p => p.Members).ToHashSet();
            for (int j = 0; j < countries.Count; j++)
            {
                var c = countries[j];
                if (c.Id == actor)
                {
                    if (c.Progress is { } progress)
                        countries[j] = c with
                        {
                            Progress = progress with
                            {
                                Reputation = Math.Max(0, progress.Reputation - 18 * severity)
                            }
                        };
                    continue;
                }
                if (severity <= 0 || c.Id == victim || w.Involves(c.Id) || c.Institutions?.HasState != true) continue;
                var ally = partners.Contains(c.Id);
                var alignment = Opinion(c.Id, victim) - Opinion(c.Id, actor);
                var checks = c.Institutions.Practice.Axes.ExecutiveChecks;
                // The attack also compromises the credibility of a defensive pact.
                // Its members face a stronger incentive to distance themselves.
                var exposure = exposed.Contains(c.Id) && severity >= .8 ? .16 * checks / 80 : 0;
                var opposition = Math.Clamp(.22 + (CampaignAims.Existential(goal) ? .18 : 0) + checks * .006 + alignment * .005 + (ally ? .32 : exposure)
                    - .25 * (c.Politics?.Direction?.Isolation ?? 0), 0, 1);
                if (opposition < .12) continue;
                Protest(c.Id, actor, severity * (4 + 30 * opposition));
                if (severity * opposition >= .54 && c.Budget?.PaymentArrears is not > 0 &&
                    !security.Disputes.Any(other => other.WarSince <= date && other.PeaceOn == null &&
                        other.Opposes(c.Id, victim, date))) coalition.Add(c.Id);
            }
            var current = wars[index];
            double Shock(double opinion, bool attacked) => Math.Max(-100,
                Math.Min(opinion - (attacked ? 48 : 25), (attacked ? -30 - 48 * severity : -12 - 20 * severity)));
            wars[index] = current with
            {
                Responsibility = new(date, actor, victim, goal, severity, coalition.ToImmutable()),
                AttitudeA = Shock(current.AttitudeA, w.SideA == victim),
                AttitudeB = Shock(current.AttitudeB, w.SideB == victim)
            };
            if (severity >= .8)
                events.Add(new($"{date:yyyyMMdd}/aggression/{w.Id}", "international_condemnation", date, actor, null,
                    "International condemnation of offensive war", goal, w.ActiveWarId, PartnerCountryId: victim));
        }
        return world with
        {
            Countries = countries.ToImmutable(),
            Events = events.ToImmutable(),
            Security = security with { Disputes = wars.ToImmutable(), DiplomaticRelations = relations.ToImmutable() }
        };
    }
}
