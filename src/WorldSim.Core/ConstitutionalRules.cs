using System.Text.Json.Serialization;

namespace WorldSim.Core;

// The method of choosing the head of state does not establish who runs the cabinet.
// For example, a popular election is compatible with a ceremonial presidency.
[JsonConverter(typeof(JsonStringEnumConverter<ExecutiveModel>))]
public enum ExecutiveModel
{
    Parliamentary, Presidential, Dual, AssemblyPresident, Directory, Royal, Party, Council, Transitional
}

[JsonConverter(typeof(JsonStringEnumConverter<HeadSelection>))]
public enum HeadSelection
{
    Parliament, Popular, Electors, Hereditary, RoyalElection, JointPrinces,
    Collective, PartyCongress, ReligiousCouncil, Officers, Appointment, Plebiscite
}

[JsonConverter(typeof(JsonStringEnumConverter<StateStructure>))]
public enum StateStructure { Unitary, Devolved, Federal, Confederation }

[JsonConverter(typeof(JsonStringEnumConverter<SuccessionLaw>))]
public enum SuccessionLaw { Equal, MalePreference, MaleLine, FamilyCouncil, Elective, ExOfficio }

[JsonConverter(typeof(JsonStringEnumConverter<RoyalOffice>))]
public enum RoyalOffice { Unspecified, Prince, GrandDuke, Pontiff }

// SharedHouse identifies a personal union, never a shared government or treasury.
public sealed record CrownLaw(SuccessionLaw Rule, int Age, string? SharedHouse = null,
    int? HeirAge = null, int TermYears = 0, int ServedMonths = 0,
    bool Female = false, bool HeirFemale = false, bool Rotating = false,
    DateOnly? Acceded = null, string? LinkedOffice = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RoyalOffice Office { get; init; }
}

public sealed record OpeningRights(double Competition, double Checks, double Liberties);

public sealed record ConstitutionalRules(ExecutiveModel Executive, HeadSelection Head, int HeadPower,
    StateStructure Structure = StateStructure.Unitary, CrownLaw? Crown = null, bool Fragmented = false, OpeningRights? Rights = null)
{
    // A mandate to establish local institutions says nothing about the
    // territory's eventual sovereignty or international recognition.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DelegationMandate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RepresentationRules? Representation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PowerSharingRules? Sharing { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CivicRules? Civic { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public NeutralityRule Neutrality { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LeadershipRules? Leadership { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CrownMemory? Restoration { get; init; }

    [JsonIgnore]
    public bool SovereignExecutive => Crown != null && (Executive == ExecutiveModel.Royal ||
        Executive == ExecutiveModel.Council && Head == HeadSelection.RoyalElection);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProcedureArticles? Articles { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MilitaryLaw? CommandLaw { get; init; }

    [JsonIgnore]
    public int MilitaryUpperSeats => Representation is { Upper: > 0 } chambers ? chambers.Upper : CommandLaw?.UpperSeats ?? 0;

    [JsonIgnore]
    public ConstitutionalProcedure Procedure => ConstitutionalProcedure.For(this);

    public int HeadTermYears(RegimeState? government, ParliamentaryProfile? opening) =>
        Articles?.IndirectYears ?? (government?.NewConstitution == true ? government.Elections?.HeadYears :
            opening?.HeadOfStateTermYears) ?? Procedure.IndirectYears;

    [JsonIgnore]
    public bool Confidence => Executive is ExecutiveModel.Parliamentary or ExecutiveModel.Dual or ExecutiveModel.AssemblyPresident;

    [JsonIgnore]
    public string System => Executive switch
    {
        ExecutiveModel.Parliamentary => RegimeState.Parliamentary,
        ExecutiveModel.Presidential => RegimeState.Presidential,
        ExecutiveModel.Dual => RegimeState.Dual,
        ExecutiveModel.AssemblyPresident => "Assembly-elected executive",
        ExecutiveModel.Directory => "Collegial executive",
        ExecutiveModel.Royal => "Royal executive",
        ExecutiveModel.Party => "Party executive",
        ExecutiveModel.Council => "Governing council",
        _ => "Transitional administration"
    };

    [JsonIgnore]
    public string Form => Head switch
    {
        HeadSelection.JointPrinces => "Co-principality",
        HeadSelection.RoyalElection => "Elective monarchy",
        HeadSelection.Hereditary when Crown?.Office == RoyalOffice.Prince => "Principality",
        HeadSelection.Hereditary when Crown?.Office == RoyalOffice.GrandDuke => "Grand duchy",
        HeadSelection.Hereditary when Executive == ExecutiveModel.Royal && HeadPower >= 85 => "Monarchy",
        HeadSelection.Hereditary => "Constitutional monarchy",
        HeadSelection.Popular when Executive == ExecutiveModel.Transitional => "Interim self-government",
        _ when Executive == ExecutiveModel.Transitional => "Transitional administration",
        _ when Structure == StateStructure.Federal => "Federal republic",
        _ when Structure == StateStructure.Confederation => "Confederation",
        _ => "Republic"
    };

    [JsonIgnore]
    public string Succession => Head switch
    {
        HeadSelection.Hereditary => "Dynastic succession",
        HeadSelection.JointPrinces => "Joint heads of state by office",
        HeadSelection.RoyalElection when Crown?.Office == RoyalOffice.Pontiff => "Papal conclave",
        HeadSelection.RoyalElection when Crown?.TermYears > 0 => "Election by ruling houses",
        HeadSelection.RoyalElection => "Election by council for life",
        HeadSelection.Popular when Representation?.Presidency?.Mode == LinkedSelection.PresidentialList =>
            "Presidency decided by list votes",
        HeadSelection.Popular when Representation?.Presidency?.Mode == LinkedSelection.HouseNomination =>
            "Popular election after parliamentary nomination",
        HeadSelection.Popular when Representation?.ByAgreement == true => "Concurrent elections by agreement",
        HeadSelection.Popular => "Direct presidential election",
        HeadSelection.Electors => "Electoral college",
        HeadSelection.Collective => "Collective presidency",
        HeadSelection.PartyCongress when Leadership?.ExOfficio == true => "Head of state by party office",
        HeadSelection.PartyCongress => "Party leadership election",
        HeadSelection.ReligiousCouncil => "Selection by religious council",
        HeadSelection.Officers => "Officer council",
        HeadSelection.Plebiscite => "Nomination confirmed by referendum",
        HeadSelection.Parliament => "Election by parliament",
        _ => "Appointment or internal succession"
    };

    public void Validate(string id)
    {
        Articles?.Validate(id);
        CommandLaw?.Validate(id);
        if (CommandLaw is { } military && MilitaryUpperSeats <= 0 &&
            (military.Declaration.RequiresUpper || military.Mobilization.RequiresUpper))
            throw new InvalidDataException($"Missing upper chamber size for military votes in {id}.");
        Articles?.Ministry?.Validate(id, this);
        if (Articles is { EarlyVote: not null } or { Limits: not null } or { Dissolution: DissolutionRule.CabinetAdvice } &&
            (Executive is not (ExecutiveModel.Parliamentary or ExecutiveModel.Dual) ||
                Articles.Dissolution == DissolutionRule.Fixed))
            throw new InvalidDataException($"Invalid early parliamentary election in {id}.");
        if (Articles is { Formation: not null } &&
                (Executive is not (ExecutiveModel.Parliamentary or ExecutiveModel.Dual) ||
                Articles.Dissolution == DissolutionRule.Fixed || Representation?.Premier != null) ||
            Articles is { Dissolution: DissolutionRule.FailedFormation, Formation: null }
                && Articles.Ministry is not { Refusals: > 0 })
            throw new InvalidDataException($"Invalid formation procedure in {id}.");
        if (Articles is { WarChamber: not WarChamber.Assembly } && Representation is not { Upper: > 0 })
            throw new InvalidDataException($"Missing upper chamber for war approval in {id}.");
        Representation?.Validate(id, this);
        Leadership?.Validate(id);
        Sharing?.Validate(id, Head);
        Civic?.Validate(id);
        if (!Enum.IsDefined(Neutrality) || !Enum.IsDefined(Executive) || !Enum.IsDefined(Head) || !Enum.IsDefined(Structure) ||
            DelegationMandate && (Executive != ExecutiveModel.Transitional || Head != HeadSelection.Appointment || Fragmented) ||
            HeadPower is < 0 or > 100 || Rights is { Competition: < 0 or > 100 } or { Checks: < 0 or > 100 } or { Liberties: < 0 or > 100 } ||
            (Head is HeadSelection.Hereditary or HeadSelection.RoyalElection or HeadSelection.JointPrinces) != (Crown != null) ||
            Leadership is { ExOfficio: true } or { CouncilMonths: > 0 } &&
                (Executive != ExecutiveModel.Party || Head != HeadSelection.PartyCongress) ||
            Leadership != null && (Crown != null || Executive is not
                (ExecutiveModel.Party or ExecutiveModel.Council or ExecutiveModel.Presidential)) ||
            Restoration is { } memory && (Crown != null || !Enum.IsDefined(memory.Law) ||
                memory.Law == SuccessionLaw.ExOfficio || memory.Support is < 0 or > 100 || memory.Since == default) ||
            Crown is { } crown && (!Enum.IsDefined(crown.Rule) || !Enum.IsDefined(crown.Office) ||
                crown.Office == RoyalOffice.Pontiff && (Head != HeadSelection.RoyalElection || crown.TermYears != 0) ||
                crown.Office is RoyalOffice.Prince or RoyalOffice.GrandDuke && Head != HeadSelection.Hereditary ||
                crown.Age is < 0 or > 115 ||
                crown.HeirAge is < 0 or > 110 || crown.TermYears is < 0 or > 25 ||
                crown.HeirFemale && (crown.HeirAge == null || crown.Rule == SuccessionLaw.MaleLine) ||
                crown.Rotating && crown.TermYears == 0 || crown.TermYears > 0 && crown.Rule != SuccessionLaw.Elective ||
                crown.SharedHouse != null && (string.IsNullOrWhiteSpace(crown.SharedHouse) ||
                    crown.Rule is SuccessionLaw.Elective or SuccessionLaw.ExOfficio) ||
                crown.LinkedOffice != null && (crown.LinkedOffice == id || crown.Rule != SuccessionLaw.ExOfficio) ||
                crown.Rule is SuccessionLaw.Elective or SuccessionLaw.ExOfficio && crown.HeirAge != null ||
                crown.ServedMonths < 0 || crown.ServedMonths >= Math.Max(1, crown.TermYears * 12) ||
                (crown.Rule == SuccessionLaw.Elective) != (Head == HeadSelection.RoyalElection) ||
                (crown.Rule == SuccessionLaw.ExOfficio) != (Head == HeadSelection.JointPrinces)))
            throw new InvalidDataException($"Invalid constitutional rules for {id}.");
    }
}
