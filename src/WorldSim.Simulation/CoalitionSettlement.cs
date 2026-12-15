using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CoalitionSettlement
{
    internal static DisputeState Review(DisputeState war, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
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
            var age = date.DayNumber - p.On.DayNumber;
            var fatigue = force?.Service?.Weariness ?? 0;
            var principal = p.Ally == war.SideA ? talks?.ConsentA : talks?.ConsentB;
            var transition = war.Campaign != null && (war.Politics?.GoalA == CivilTransition.Stabilize ||
                war.Politics?.GoalB == CivilTransition.Stabilize);
            var consent = Math.Clamp(p.Consent + 2 + Math.Min(6, age / 90d) + fatigue / 18 +
                (55 - government.GovernmentSupport) / 12 + (principal >= 55 ? 6 : 0) +
                (transition && !p.JointPeace ? 6 : 0), 0, 100);
            var lostMandate = government.Institutions?.HasState == false || force?.Governance?.CanContinue == false;
            var separate = !p.JointPeace && age >= 90 && consent >= 65 && (fatigue >= 55 || government.GovernmentSupport < 40)
                && (p.Ally == war.SideA ? talks?.ConsentB : talks?.ConsentA) >= 40;
            var withdraw = lostMandate || age >= 60 && government.GovernmentSupport < 25;
            roster[i] = p with { Consent = consent };
            if (!withdraw && !separate) continue;
            var reason = withdraw ? "Mandate withdrawn" : "Separate armistice";
            roster[i] = roster[i] with { LeftOn = date, ExitReason = reason };
            events.Add(new($"{date:yyyyMMdd}/exit/{war.ActiveWarId ?? war.Id}/{p.CountryId}",
                withdraw ? "war_withdrawal" : "separate_armistice", date, p.CountryId, null, reason,
                war.Name, null, PartnerCountryId: p.Ally == war.SideA ? war.SideB : war.SideA));
        }
        return war with { Partners = roster.ToImmutable() };
    }

    internal static bool Approved(DisputeState war)
    {
        var votes = war.Members().ToArray();
        return votes.All(p => !p.JointPeace || p.Consent >= 50) &&
            votes.GroupBy(p => p.Ally).All(side => 2 * side.Count(p => p.Consent >= 50) >= side.Count());
    }
}
