using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CoalitionSettlement
{
    // One cabinet review per calendar month. The phase stays stable across
    // save/load and does not depend on the order in which allies joined.
    internal static int ReviewDay(int seed, DisputeState war, string country, DateOnly date)
    {
        var phase = RandomEventCalendar.Sample(seed, war.WarSince!.Value, "coalition-review",
            (war.ActiveWarId ?? war.Id) + "/" + country);
        return Math.Min(1 + (int)(phase * 31), DateTime.DaysInMonth(date.Year, date.Month));
    }

    internal static DisputeState Review(DisputeState war, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events, int? scheduleSeed = null)
    {
        if (war.PeaceOn != null || war.WarSince == null || war.DomesticOpposition != null ||
            !war.Members().Any()) return war;
        var roster = WarCoalition.Members(war.Partners, war.Councils).ToImmutableArray().ToBuilder();
        var talks = war.Chronicle;
        foreach (var (i, p) in roster.ToArray().Index())
        {
            if (p.LeftOn != null || p.On >= date) continue;
            var government = countries[p.CountryId];
            var force = forces.GetValueOrDefault(p.CountryId);
            var lostMandate = government.Institutions?.HasState == false || force?.Governance?.CanContinue == false ||
                DeploymentAuthorization.Restricted(war, p.CountryId) && !DefendingHome(war, p.CountryId, date);
            if (!lostMandate && scheduleSeed is { } seed && date.Day != ReviewDay(seed, war, p.CountryId, date)) continue;
            var age = date.DayNumber - p.On.DayNumber;
            var fatigue = force?.Service?.Weariness ?? 0;
            var principal = p.Ally == war.SideA ? talks?.ConsentA : talks?.ConsentB;
            var transition = war.Campaign != null && (war.Politics?.GoalA == CivilTransition.Stabilize ||
                war.Politics?.GoalB == CivilTransition.Stabilize);
            // A sponsor leaving in an earlier round weakens voluntary commitments.
            var isolated = !p.JointPeace && roster.Any(x => x.Ally == p.Ally && x.CountryId == p.Sponsor && x.LeftOn < date);
            var consent = Math.Clamp(p.Consent + (isolated ? 14 : 2) + Math.Min(6, age / 90d) + fatigue / 18 +
                (55 - government.GovernmentSupport) / 12 + (principal >= 55 ? 6 : 0) +
                (transition && !p.JointPeace ? 6 : 0), 0, 100);
            var mandate = talks?.Strategy?.Members.FirstOrDefault(m => m.Country == p.CountryId && m.Left == null);
            if (war.Initiator != null && mandate != null && talks?.Strategy?.Bids.Length > 0 && p.Consent < 100)
            {
                consent = Math.Clamp(.55 * p.Consent + .45 * mandate.Willingness + (isolated ? 10 : 0) +
                    (talks.Strategy.Accepted ? 9 : 0), 0, 100);
                fatigue = Math.Max(fatigue, mandate.Exhaustion);
            }
            if (!p.JointPeace && mandate != null && age >= 90)
                consent = Math.Clamp(consent + (mandate.Primary.Progress - 50) / 18 + mandate.EconomicStrain / 25, 0, 100);
            // A vote to accept a common settlement is not consent to abandon an ally.
            var treaty = war.Councils?.Any(c => c.Activated && c.Decisions.Any(v =>
                v.CountryId == p.CountryId && v.Decision == WarCoalition.Military)) == true;
            var threatened = war.Battles.Any(b => b.ClosedOn == null && b.ActiveDays > 0 &&
                (b.Administrator == p.CountryId || b.Administrator == p.Ally ||
                 roster.Any(r => r.Ally == p.Ally && r.LeftOn == null && r.CountryId == b.Administrator)));
            var coordinate = mandate != null && !isolated && (treaty || p.JointDeclaration || threatened);
            var independent = !coordinate || mandate!.Exhaustion >= 65 || mandate.Support < 20 ||
                government.GovernmentSupport < 30 || !threatened && mandate.OpenToPeace &&
                mandate.Exhaustion + .3 * mandate.EconomicStrain - .4 * mandate.Support >= 25;
            var separate = independent && !p.JointPeace && age >= 90 && consent >= 65 && (fatigue >= 55 || government.GovernmentSupport < 40)
                && (p.Ally == war.SideA ? talks?.ConsentB : talks?.ConsentA) >= 40;
            var withdraw = lostMandate || isolated && age >= 60 && consent >= 70 &&
                (fatigue >= 40 || government.GovernmentSupport < 45) || age >= 60 && government.GovernmentSupport < 25;
            // Cabinet popularity is distinct from support for defending home.
            // A local belligerent needs a viable exit from its own fighting,
            // even when a majority favours a general peace. Service weariness
            // covers every theatre and already weighs on cabinet support;
            // it cannot by itself exhaust this particular defence.
            if (!lostMandate && (withdraw || separate) && mandate != null &&
                DefendingHome(war, p.CountryId, date) && mandate.Support >= 30 && mandate.Exhaustion < 55 &&
                government.GovernmentSupport >= 15 && !isolated && talks?.Strategy?.Accepted != true)
            {
                withdraw = false;
                separate &= mandate.OpenToPeace && consent >= 80 &&
                    (mandate.Exhaustion >= 35 || mandate.EconomicStrain >= 55 || mandate.Support < 40);
            }
            roster[i] = p with { Consent = consent };
            if (!withdraw && !separate) continue;
            var reason = withdraw ? "Mandate withdrawn" : "Separate armistice";
            roster[i] = roster[i] with { LeftOn = date, ExitReason = reason, ConstrainedExit = lostMandate };
            events.Add(new($"{date:yyyyMMdd}/exit/{war.ActiveWarId ?? war.Id}/{p.CountryId}",
                withdraw ? "war_withdrawal" : "separate_armistice", date, p.CountryId, null, reason,
                war.Name, null, PartnerCountryId: p.Ally == war.SideA ? war.SideB : war.SideA));
        }
        return war with { Partners = roster.ToImmutable() };
    }

    internal static bool RecentEngagement(BattleState battle, DateOnly date) =>
        battle.ClosedOn == null && battle.CeasefireUntil == null && !battle.Suspended &&
        battle.ActiveDays > 0 && battle.Line is { } line && date.DayNumber - line.On.DayNumber is >= 0 and <= 7 &&
        line.Sectors.Any(s => s.Hours > 0);

    internal static bool DefendingHome(DisputeState war, string country, DateOnly date) =>
        war.Battles.Any(b => b.Administrator == country && RecentEngagement(b, date));

    internal static bool Approved(DisputeState war)
    {
        var votes = war.Members().ToArray();
        return votes.All(p => !p.JointPeace || p.Consent >= 50) &&
            votes.GroupBy(p => p.Ally).All(side => 2 * side.Count(p => p.Consent >= 50) >= side.Count());
    }
}
