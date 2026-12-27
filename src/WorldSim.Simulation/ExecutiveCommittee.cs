using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExecutiveCommittee
{
    internal static readonly LeadershipRules Collective = new(PlanTarget: .04);
    internal static readonly LeadershipRules Personal = new(9, Retirement: 87, Basis: LeadershipBasis.Personal);

    internal static bool SupportsRelative(double support) => support >= 43;

    internal static bool Governs(ConstitutionalRules? law, RegimeState? g, PoliticalAxes axes)
    {
        if (law == null || law.Crown != null || g is { Suspended: true } or { Military: true } or { Democracy: true } ||
            law.Head is HeadSelection.ReligiousCouncil or HeadSelection.Officers) return false;
        if (law.Executive == ExecutiveModel.Party) return true;
        if (law.Executive is not (ExecutiveModel.Presidential or ExecutiveModel.Council)) return false;
        return g?.Level == RegimeState.Closed && (law.Head is HeadSelection.Appointment or HeadSelection.Plebiscite ||
            axes.ExecutiveChecks < 35 && axes.Competition < 27);
    }

    internal static bool CanMonopolize(RegimeState g, PoliticalAxes axes, PoliticalParty? party,
        PowerBalance power, double roll)
    {
        if (g is not { Suspended: false, Military: false, Monarchy: false, Level: RegimeState.Closed } ||
            g.Charter?.Executive is not (ExecutiveModel.Presidential or ExecutiveModel.Parliamentary or
                ExecutiveModel.AssemblyPresident or ExecutiveModel.Dual) ||
            g.Charter.Head == HeadSelection.ReligiousCouncil || axes.ExecutiveChecks >= 32 ||
            axes.Competition >= 22 || g.Programme == "Political opening" ||
            party is not { Admitted: true, Support: >= 35, Cohesion: >= 60 } ||
            power.Loyalty < 48 || power.MediaControl < 65) return false;
        var risk = .003 + Math.Max(0, party.Support - 45) * .00012 + g.ElectoralBias * .00022;
        return roll < risk;
    }

    internal static ExecutiveCouncil Opening(LeadershipRules rules, string party, DateOnly since,
        DateOnly date, PowerBalance power, double reform)
    {
        var congress = rules.LastCongress ?? date;
        var stateSince = rules.ExOfficio ? rules.LeadershipSince ?? since : rules.StateSince ?? since;
        var election = rules.Lifetime || rules.ExOfficio ? DateOnly.MaxValue : stateSince.AddYears(rules.StateYears * rules.StateTerms);
        var next = congress.AddYears(rules.CongressYears);
        // Old snapshots may lack committee state years after opening. Do
        // not simulate missed elections or assign their results to today.
        while (next < date.AddMonths(-1)) next = next.AddYears(rules.CongressYears);
        while (election < date.AddMonths(-1)) election = election.AddYears(rules.StateYears);
        var basePower = rules.Basis switch
        {
            LeadershipBasis.Collective => 30,
            LeadershipBasis.Family => 85,
            _ => 67
        };
        var share = Math.Clamp(.58 * reform + .42 * power.ReformPressure, 12, 88);
        return new(rules.Basis, party, rules.LeadershipSince ?? since, congress, next, stateSince, election, rules.StateTerms,
            !rules.Separate, rules.Seats, (int)Math.Round(rules.Seats * share / 100),
            Math.Clamp(42 + .28 * (rules.OpeningAge ?? power.Leader.Age), 44, 71),
            basePower, rules.Basis == LeadershipBasis.Family ? 84 : 12, 0);
    }

    internal static double Monitoring(double capability, double loyalty, double freedoms) =>
        Math.Clamp(capability * (.35 + .65 * loyalty / 100) * (1 - .7 * freedoms / 100), 0, 100);

    internal static CommitteeDivision Vote(ExecutiveCouncil council, LeadershipMotion motion,
        DateOnly date, double support, Func<string, double> draw)
    {
        var votes = 0;
        var group = motion == LeadershipMotion.Reform ? 20d :
            motion is LeadershipMotion.Family or LeadershipMotion.Purge ? -14d : 0;
        for (var i = 0; i < council.Seats; i++)
        {
            var inclination = support + (i < council.ReformSeats ? group : -group);
            if (100 * draw(FormattableString.Invariant($"committee/{motion}/{i}")) < Math.Clamp(inclination, 0, 100))
                votes++;
        }
        return new(date, motion, votes, council.Seats);
    }

    internal static ExecutiveCouncil Renew(ExecutiveCouncil council, LeadershipRules rules, DateOnly date,
        double appeal, double draw)
    {
        var ageing = Math.Clamp((council.AverageAge - rules.Retirement + 15) / 18, 0, 1);
        var share = .14 + .42 * ageing + .14 * draw - .09 * council.Concentration / 100;
        var moved = Math.Clamp((int)Math.Round(share * council.Seats), 1, council.Seats);
        var retired = (int)Math.Round((double)moved * council.ReformSeats / council.Seats);
        var intake = Math.Clamp((int)Math.Round(moved * Math.Clamp(appeal / 100 + .18 * (draw - .5), 0, 1)), 0, moved);
        return council with
        {
            Congress = date,
            NextCongress = date.AddYears(rules.CongressYears),
            AverageAge = council.AverageAge + (42 + 7 * draw - council.AverageAge) * moved / council.Seats,
            Turnover = moved,
            ReformSeats = Math.Clamp(council.ReformSeats - retired + intake, 0, council.Seats)
        };
    }
}
