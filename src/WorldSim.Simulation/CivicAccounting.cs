namespace WorldSim.Simulation;

public sealed record Reporting(double Reports, double Recorded, double Unreported, double ReportedButUnrecorded);
public sealed record CaseBalance(double PoliceCapacity, double ClosedByPolice, double ClosedWithoutClearance,
    double ClosingPolice, double ClosingCourt);

public sealed record CivicAction(int Day, string Action, string? EventId, int InterruptedHours);
public sealed record CivicSummary(int IssueCount, int AssemblyDays, int UnrestDays, int OffencesFromAttendance,
    int InterruptedHours, int OpenCommitments, int? ResolvedDay);

public static class CivicAccounting
{
    public static Reporting RecordIncidents(double incidents, double reportingShare, double recordingShare,
        double additionalRecorded)
    {
        var reports = incidents * reportingShare;
        var recorded = reports * recordingShare;
        return new(reports, recorded + additionalRecorded, incidents - reports, reports - recorded);
    }

    public static CaseBalance SettleCases(double openingPolice, double recorded, double caseFte, double unitsPerFte,
        double availability, double cleared, double referred, double openingCourt, double otherCourtIntake,
        double courtCapacity)
    {
        var capacity = caseFte * unitsPerFte * availability;
        var policeIntake = openingPolice + recorded;
        var closed = Math.Min(policeIntake, capacity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cleared, closed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(referred, cleared);
        return new(capacity, closed, closed - cleared, policeIntake - closed,
            Math.Max(0, openingCourt + otherCourtIntake + referred - courtCapacity));
    }

    public static double RatePer100k(double recorded, double averagePopulation) =>
        averagePopulation > 0 ? recorded / averagePopulation * 100_000 : 0;

    public static (int NetStrikeHours, int WorkedHours) SettleStrike(int planned, int otherAbsent, int strike, int overlap)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(overlap, Math.Min(otherAbsent, strike));
        var netStrike = strike - overlap;
        return (netStrike, Math.Max(0, planned - otherAbsent - netStrike));
    }

    public static CivicSummary Summarize(IEnumerable<CivicAction> actions)
    {
        var assembly = new HashSet<int>();
        var unrest = new HashSet<int>();
        var incidents = new HashSet<string>(StringComparer.Ordinal);
        var commitment = false;
        int? resolved = null;
        var interruptions = 0;
        var issue = false;
        var activeDisorder = false;
        var previousDay = 0;
        foreach (var action in actions.OrderBy(action => action.Day))
        {
            issue = true;
            if (activeDisorder)
            {
                for (var day = previousDay + 1; day < action.Day; day++)
                {
                    unrest.Add(day);
                }
            }

            switch (action.Action)
            {
                case "peacefulAssembly":
                    assembly.Add(action.Day);
                    break;
                case "confirmedDisorder" when action.EventId is { } id && incidents.Add(id):
                    unrest.Add(action.Day);
                    interruptions += action.InterruptedHours;
                    activeDisorder = true;
                    break;
                case "endDisorder":
                    activeDisorder = false;
                    break;
                case "agreement":
                    commitment = true;
                    break;
                case "fulfilled" when commitment:
                    commitment = false;
                    resolved = action.Day;
                    break;
            }

            if (activeDisorder)
            {
                unrest.Add(action.Day);
            }
            previousDay = action.Day;
        }

        return new(issue ? 1 : 0, assembly.Count, unrest.Count, 0, interruptions, commitment ? 1 : 0, resolved);
    }

    public static double AdjustedPeriodProbability(double baseProbability, double riskMultiplier, bool eligible) =>
        eligible ? 1 - Math.Pow(1 - baseProbability, riskMultiplier) : 0;

    public static double DailyProbability(double periodProbability, int periodDays)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodDays);
        return 1 - Math.Pow(1 - periodProbability, 1.0 / periodDays);
    }

    public static int ReviseRecordedCount(int original, IEnumerable<(string Id, int Delta)> revisions) =>
        original + revisions.DistinctBy(revision => revision.Id).Sum(revision => revision.Delta);
}
