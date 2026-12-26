using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<PresidentialVote>))]
public enum PresidentialVote
{
    Majority, Congress, Preference, Territorial, Confirmation
}

// A direct vote can require a second test besides the national plurality.
// An absent rule with no runoff delay denotes simple plurality.
public sealed record PresidentialRule(PresidentialVote Method = PresidentialVote.Majority,
    int Share = 50, bool Inclusive = false, int? Alternative = null, int Lead = 0, bool AlternativeInclusive = false,
    int Districts = 0, int Of = 0, bool Repeat = false, int Preferences = 0, int RenewalDays = 0,
    bool LastWeekday = false, int? SecondMonth = null, bool RegionalFinalist = false)
{
    public bool Sufficient(double first, double second, double total)
    {
        if (total <= 0 || first <= second) return false;
        // Compare unrounded votes. Some constitutions use strict inequality
        // for the national threshold or for the margin over the runner-up.
        if (Inclusive ? first * 100 >= Share * total : first * 100 > Share * total) return true;
        return Alternative is { } alternative &&
            (AlternativeInclusive ? first * 100 >= alternative * total : first * 100 > alternative * total) &&
            (first - second) * 100 > Lead * total;
    }

    public void Validate(int? delay)
    {
        if (!Enum.IsDefined(Method) || Share is < 1 or > 100 || Lead is < 0 or >= 100 ||
            Alternative is < 1 || Alternative >= Share || Alternative.HasValue != (Lead > 0) ||
            !Alternative.HasValue && AlternativeInclusive || Alternative.HasValue && Method != PresidentialVote.Majority ||
            (Method == PresidentialVote.Territorial
                ? Districts < 1 || Districts > Of || Of > 1000
                : Districts != 0 || Of != 0 || Repeat || RegionalFinalist) ||
            (Method == PresidentialVote.Confirmation ? RenewalDays is < 1 or > 180 : RenewalDays != 0) ||
            Preferences < 0 || Preferences > 0 && Method != PresidentialVote.Preference ||
            (Method is PresidentialVote.Preference or PresidentialVote.Confirmation) == delay.HasValue ||
            SecondMonth is < 1 or > 12 || SecondMonth.HasValue && LastWeekday ||
            (SecondMonth.HasValue || LastWeekday) && !delay.HasValue)
            throw new InvalidDataException("Invalid presidential voting procedure.");
    }
}

public sealed record OpeningTransfer(DateOnly Poll, ExecutiveTransition Transition);
