using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<LinkedSelection>))]
public enum LinkedSelection { PresidentialList, HouseNomination }

// The legislature and presidency are renewed by a single procedure.
// A new constitution does not inherit this law or the initial mandate.
public sealed record LinkedPresidency(LinkedSelection Mode, string? OpeningParty = null,
    int OpeningTerms = 1, DateOnly? OpeningPoll = null, int TermLimit = 0, int DelayDays = 0,
    int Minimum = 0, int Maximum = 0, bool ConfidenceDissolves = false)
{
    internal void Validate(string id, ConstitutionalRules charter)
    {
        if (!Enum.IsDefined(Mode) || charter.Executive != ExecutiveModel.Presidential ||
            charter.Head != HeadSelection.Popular || OpeningTerms is < 1 or > 20 ||
            TermLimit is < 0 or > 20 || TermLimit > 0 && OpeningTerms > TermLimit ||
            OpeningParty != null && string.IsNullOrWhiteSpace(OpeningParty) ||
            Mode == LinkedSelection.PresidentialList && (DelayDays != 0 || Minimum != 0 || Maximum != 0) ||
            Mode == LinkedSelection.HouseNomination && (DelayDays is < 1 or > 180 ||
                Minimum < 2 || Maximum > 12 || Maximum < Minimum))
            throw new InvalidDataException($"Invalid legislative and presidential election rules for {id}.");
    }

    public bool Matches(ElectionLaw? law, AssemblyDefinition? assembly, DateOnly start) =>
        law is { FormsGovernment: false } && assembly != null && OpeningPoll <= start &&
        OpeningPoll >= assembly.Opening.Date && assembly.Opening.Size >= Minimum &&
        (OpeningParty == null || assembly.Parties.GetValueOrDefault(OpeningParty) is { Unaffiliated: false } &&
            (Mode != LinkedSelection.HouseNomination || assembly.Opening.Seats.GetValueOrDefault(OpeningParty) > 0));
}

// A party may have more than one eligible member. A slot identifies only
// an entry on this ballot and is never exposed as a political officeholder.
public sealed record PresidentialNominee(string? Party, int Slot, bool Incumbent);
public sealed record NominationBallot(DateOnly Due, ImmutableArray<PresidentialNominee> Candidates);

public sealed record LinkedResult(DateOnly Date, long Votes, long Total, int Candidates);
