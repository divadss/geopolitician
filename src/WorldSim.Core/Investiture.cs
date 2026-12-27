using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<InvestitureRule>))]
public enum InvestitureRule
{
    Absolute, Present, Cast, NoMajorityAgainst, NoInitialVote, SecondBallot, TwoFifths, Convention
}

// Vacancies can count towards a statutory threshold but never attend
// or cast a vote. Abstention reduces votes cast, absence reduces attendance.
public readonly record struct ConfidenceDivision(int Total, int Yes, int Abstain = 0, int Absent = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Vacancies { get; init; }
    [JsonIgnore] public int Present => Total - Absent - Vacancies;
    public int No => Present - Yes - Abstain;

    public bool Approves(InvestitureRule rule, bool second = false)
    {
        if (Total <= 0 || Yes <= 0 || Abstain < 0 || Absent < 0 || Vacancies < 0 || No < 0) return false;
        return rule switch
        {
            InvestitureRule.NoInitialVote or InvestitureRule.NoMajorityAgainst => 2 * No <= Total,
            InvestitureRule.Absolute => Yes * 2 > Total,
            InvestitureRule.Present => Present * 3 >= Total && 2 * Yes > Present,
            InvestitureRule.Cast or InvestitureRule.Convention => Yes > No && Present * 2 >= Total,
            InvestitureRule.SecondBallot => second ? Yes > No && Present * 2 >= Total : 2 * Yes > Total,
            InvestitureRule.TwoFifths => Yes * 2 > Present && Yes * 5 >= Total * 2,
            _ => false
        };
    }
}

public static class Investiture
{
    // Confidence by convention is tested on subsequent business such as
    // supply. A negotiation can anticipate it without recording a division.
    public static bool RequiresVote(this InvestitureRule rule) =>
        rule is not (InvestitureRule.NoInitialVote or InvestitureRule.Convention);
}

// Store only completed investitures. A system without a formal vote must
// never acquire an invented tally of votes cast.
public sealed record InvestitureResult(DateOnly On, InvestitureRule Rule, ConfidenceDivision Votes, bool SecondBallot);
