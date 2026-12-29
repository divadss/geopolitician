using WorldSim.Core;

namespace WorldSim.Cli;

// Purely observational. This records the state of the civil mandate at
// each monthly close, irrespective of how frequently elections occur.
internal sealed class CivilMandateAudit
{
    private readonly Dictionary<string, int> suspended = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> capacityBarriers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> afterRevolution = new(StringComparer.Ordinal);
    private readonly Tally competitive = new();
    private readonly Tally restricted = new();
    private int outsideContest;
    private readonly Tally openPolls = new();
    private readonly Tally restrictedPolls = new();
    private int outsidePolls;

    internal void Observe(CountryState country, RegimeState government)
    {
        if (government.Suspended)
        {
            var reason = Stage(country, government);
            suspended[reason] = suspended.GetValueOrDefault(reason) + 1;
            if (reason == "capacity")
            {
                var cause = CivilSettlement.Barrier(country, government) switch
                {
                    CivilBarrier.Territory => "territory",
                    CivilBarrier.Administration => "administration",
                    CivilBarrier.Electorate => "electorate",
                    _ => throw new InvalidDataException("Missing obstacle to civilian administration")
                };
                capacityBarriers[cause] = capacityBarriers.GetValueOrDefault(cause) + 1;
            }
            return;
        }

        if (!Compare(country, country.Politics, competitive, restricted)) outsideContest++;
    }

    // Attribute one observation to each general election. The previous
    // snapshot still contains the outgoing government, even if a cabinet
    // is appointed or a constitutional change occurs on the polling day.
    internal void BeforeBallot(CountryState? country, DateOnly poll)
    {
        if (country?.Politics is not { } life || country.Institutions?.Government is not { Suspended: false } order ||
            !Compare(country, ElectionField.AtPoll(life, order, order.Charter, poll), openPolls, restrictedPolls))
            outsidePolls++;
    }

    private static bool Compare(CountryState country, PoliticalLife? life, Tally competitive, Tally restricted)
    {
        if (life == null ||
            life.System.Method is "Internal appointment" or "Non-competitive selection" or "Appointed commission")
            return false;
        var active = 0;
        double support = 0, official = 0;
        foreach (var party in life.Parties)
        {
            if (!party.Admitted) continue;
            active++;
            support += party.Support;
            official += party.Official;
        }
        if (active < 2 || support <= 0 || official <= 0) return false;
        var axes = country.Institutions!.Practice.Axes;
        var tally = axes is { Competition: >= 70, ExecutiveChecks: >= 70, CivilLiberties: >= 70 }
            ? competitive : restricted;
        // A barred list affects access to the ballot. Exclude it from both
        // denominators when measuring deviations among the admitted lists.
        double largestGain = 0, bestSupport = 0, winnerSupport = 0, first = 0;
        foreach (var party in life.Parties)
        {
            if (!party.Admitted) continue;
            var share = 100 * party.Support / support;
            var reported = 100 * party.Official / official;
            largestGain = Math.Max(largestGain, reported - share);
            bestSupport = Math.Max(bestSupport, share);
            if (reported > first)
            {
                first = reported;
                winnerSupport = share;
            }
            else if (reported == first) winnerSupport = Math.Max(winnerSupport, share);
        }
        tally.Record(largestGain, bestSupport > winnerSupport + 1e-8);
        return true;
    }

    internal void ThreeYears(RegimeState government)
    {
        if (government.Suspended)
            afterRevolution[government.Authority] = afterRevolution.GetValueOrDefault(government.Authority) + 1;
    }

    // One description per suspended country-month. Several pressures may
    // coexist. A stage is not a causal attribution to a single obstacle.
    internal static string Stage(CountryState country, RegimeState g)
    {
        if (g.Authority == RegimeState.Junta) return "junta";
        if (g.Authority == RegimeState.Collapse) return "collapse";
        if (g.Authority == RegimeState.Occupation) return "occupation";
        return CivilSettlement.Stage(country, g) switch
        {
            ProvisionalStage.Waiting => "waiting",
            ProvisionalStage.Mandate => "mandate",
            ProvisionalStage.Protests => "protests",
            ProvisionalStage.Insecure => "insecure",
            ProvisionalStage.Capacity => "capacity",
            ProvisionalStage.Strike => "strike",
            ProvisionalStage.Negotiating => "negotiating",
            ProvisionalStage.PublicVote => "publicVote",
            ProvisionalStage.NoDelegates => "noDelegates",
            ProvisionalStage.Draft => "draft",
            _ => throw new InvalidDataException("Unknown provisional stage")
        };
    }

    internal object Report() => new
    {
        suspended,
        capacityBarriers,
        afterRevolution,
        outsideContest,
        competitive = competitive.Report(),
        restricted = restricted.Report(),
        atElection = new
        {
            outsideContest = outsidePolls,
            competitive = openPolls.Report(ballots: true),
            restricted = restrictedPolls.Report(ballots: true)
        }
    };

    private sealed class Tally
    {
        private int count;
        private int changed;
        private int aboveFive;
        private double sum;
        private double maximum;

        internal void Record(double margin, bool different)
        {
            count++;
            if (different) changed++;
            if (margin > 5 + 1e-8) aboveFive++;
            sum += margin;
            maximum = Math.Max(maximum, margin);
        }

        internal object Report(bool ballots = false)
        {
            var mean = count == 0 ? (double?)null : Math.Round(sum / count, 4);
            var max = count == 0 ? (double?)null : Math.Round(maximum, 4);
            if (ballots) return new { contests = count, changed, aboveFive, mean, max };
            return new { months = count, changed, aboveFive, mean, max };
        }
    }
}
