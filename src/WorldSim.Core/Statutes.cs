namespace WorldSim.Core;

public sealed record ElectoralAct(string? Method = null, int? Seats = null, double? Threshold = null,
    int? Districts = null, int? Upper = null, bool? Preferential = null, string? ReservedParty = null,
    int Reserved = 0, DateOnly? EffectiveFrom = null, string? Allocation = null);

public sealed record Statutes(bool Council = false, bool Rotation = false, bool Referenda = false,
    bool FreeMandate = false, bool RoyalInitiative = false, int? ChildLimit = null,
    double? DeficitLimit = null, ElectoralAct? Ballot = null, string? Proposal = null,
    DateOnly? Introduced = null, DateOnly? LastVote = null, double FamilySupport = 0, ElectoralAct? PendingBallot = null);
