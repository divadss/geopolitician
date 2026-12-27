using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<MinistryChambers>))]
public enum MinistryChambers { Assembly, Upper, Both }

// The president's power to nominate or dismiss ministers is independent
// of the chamber's ability to reject or subsequently censure the cabinet.
[JsonConverter(typeof(JsonStringEnumConverter<CensureRule>))]
public enum CensureRule { None, Minister, Majority, TwoThirds, ConstructiveTwoThirds, Repeat, Referral }

[JsonConverter(typeof(JsonStringEnumConverter<MinistryOutcome>))]
public enum MinistryOutcome { Defeated, Referred, Dismissed, Replacement, Dissolved, MinisterRemoved }

public sealed record MinistryLaw(CensureRule Censure, int NominationDays, bool Dismissible = true,
    bool OnPresidency = false, bool OnLegislature = false, bool MajorityNominee = false,
    int ProtectedMonths = 0, int RetryMonths = 6, int Refusals = 0, bool AppointOnRefusal = false,
    MinistryChambers Chambers = MinistryChambers.Assembly, int DissolveDays = 0,
    bool EitherMayCensure = false, bool RepeatDissolution = false, bool AnnualCensure = false,
    bool ActingOnRefusal = false)
{
    internal void Validate(string id, ConstitutionalRules rules)
    {
        if (rules.Executive is not (ExecutiveModel.Dual or ExecutiveModel.Presidential) ||
            rules.Head is not (HeadSelection.Popular or HeadSelection.Plebiscite or HeadSelection.Electors) ||
            rules.Representation is { Premier: not null } or { Presidency: not null } ||
            rules.Articles?.Formation != null || !Enum.IsDefined(Censure) ||
            NominationDays is < 1 or > 120 || ProtectedMonths is < 0 or > 48 || RetryMonths is < 1 or > 24 ||
            Refusals is < 0 or > 6 || Refusals > 0 && !rules.Procedure.Investiture.RequiresVote() ||
            Refusals > 0 && rules.Procedure.Dissolution == DissolutionRule.Fixed ||
            AnnualCensure && Censure == CensureRule.None ||
            !Enum.IsDefined(Chambers) || Chambers != MinistryChambers.Assembly &&
                (rules.Representation is not { Upper: > 0 } || rules.Procedure.Investiture != InvestitureRule.Absolute) ||
            EitherMayCensure && (Chambers != MinistryChambers.Both || Censure == CensureRule.None) ||
            RepeatDissolution && Censure != CensureRule.Majority ||
            ActingOnRefusal && AppointOnRefusal || (ActingOnRefusal || AppointOnRefusal) && Refusals == 0 || DissolveDays is < 0 or > 90 ||
            Censure == CensureRule.ConstructiveTwoThirds && !rules.Procedure.Constructive ||
            rules.Executive == ExecutiveModel.Presidential && Censure is not (CensureRule.None or CensureRule.Minister))
            throw new InvalidDataException($"Invalid presidential cabinet procedure for {id}.");
    }

    public int Required(int total) => Censure switch
    {
        CensureRule.None => 0,
        CensureRule.TwoThirds or CensureRule.ConstructiveTwoThirds => (2 * total + 2) / 3,
        _ => total / 2 + 1
    };
}

public sealed record PresidentialNomination(DateOnly Requested, string? Sponsor, int Refusals, bool Substitute = false);

public sealed record MinistryDivision(DateOnly On, CensureRule Rule, int Total, int Yes, int Required,
    MinistryOutcome Outcome, int? UpperTotal = null, int? UpperYes = null, int? UpperRequired = null,
    double? PublicSupport = null, bool EitherMayCensure = false, bool UpperOnly = false)
{
    public bool Approved
    {
        get
        {
            var lower = Total > 0 && Required > 0 && Yes >= Required && Yes <= Total;
            var upper = UpperTotal > 0 && UpperRequired > 0 && UpperYes >= UpperRequired && UpperYes <= UpperTotal;
            return UpperOnly ? upper : EitherMayCensure ? lower || upper : lower && (UpperTotal == null || upper);
        }
    }
}
