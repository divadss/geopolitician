namespace WorldSim.Simulation;

public sealed record ContestDay(int Day, string Mode, double? ScoreDifference, double? Availability, string? TransferTo);
public sealed record ContestResult(double[] ClosingScores, int ActiveDays, int PausedDays, int? ConfirmedReversalDay,
    int? ClosedDay, string? Outcome, string Administrator, int? AdministrationChangedDay);

public static class RegionalContest
{
    public static ContestResult Replay(double initialScore, double noise, string initialAdministrator, IReadOnlyList<ContestDay> days)
    {
        var score = initialScore;
        var scores = new double[days.Count];
        var active = 0;
        var paused = 0;
        int? closedDay = null;
        string? outcome = null;
        var administrator = initialAdministrator;
        int? transferDay = null;
        int? reversal = null;
        var leadingSide = Math.Abs(score) >= 5 ? Math.Sign(score) : 0;
        var candidateSide = 0;
        var reversalStreak = 0;
        for (var index = 0; index < days.Count; index++)
        {
            var day = days[index];
            if (closedDay is not null && day.TransferTo is { } side && side != administrator)
            {
                administrator = side;
                transferDay = day.Day;
            }

            if (closedDay is null)
            {
                switch (day.Mode)
                {
                    case "ceasefire":
                        paused++;
                        reversalStreak = 0;
                        candidateSide = 0;
                        break;
                    case "agreement":
                        closedDay = day.Day;
                        outcome = "agreement";
                        break;
                    default:
                        var difference = day.ScoreDifference ?? throw new InvalidDataException("A contest score is required.");
                        var availability = day.Availability ?? throw new InvalidDataException("A contest availability is required.");
                        var signal = difference + noise;
                        var change = Math.Abs(signal) <= 4 ? 0 : Math.Clamp(signal * 0.25, -10, 10);
                        score = Math.Round(Math.Clamp(score + change * availability, -100, 100), 2,
                            MidpointRounding.AwayFromZero);
                        active++;

                        if (Math.Abs(score) == 100)
                        {
                            closedDay = day.Day;
                            outcome = score > 0 ? "sideAWins" : "sideBWins";
                            break;
                        }

                        var sign = Math.Abs(score) >= 5 ? Math.Sign(score) : 0;
                        reversalStreak = sign != 0 && sign == candidateSide ? reversalStreak + 1 : 1;
                        candidateSide = sign;
                        if (sign != 0 && sign != leadingSide && reversalStreak == 2)
                        {
                            if (leadingSide != 0)
                            {
                                reversal ??= day.Day;
                            }
                            leadingSide = sign;
                        }
                        break;
                }
            }
            scores[index] = score;
        }

        return new(scores, active, paused, reversal, closedDay, outcome, administrator, transferDay);
    }
}
