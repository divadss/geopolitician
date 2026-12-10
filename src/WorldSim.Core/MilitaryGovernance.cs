using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<DefenseApprover>))]
public enum DefenseApprover { Executive, Legislature }

[JsonConverter(typeof(JsonStringEnumConverter<MilitaryAuthority>))]
public enum MilitaryAuthority { Civilian, Caretaker, MilitaryAdministration, Transition, NoAuthority }

public sealed record MilitaryGovernancePolicy(DefenseApprover Approver, string OpeningCommander,
    ImmutableArray<CommanderAppointment>? Appointments = null, bool AllowTemporaryAdministration = false,
    double MinimumGovernmentSupport = 50, double CrisisCivilianControl = 30,
    double RestoredCivilianControl = 55, int TransitionDays = 30);

public sealed record CommanderAppointment(string Id, DateOnly ProposedOn, DateOnly EffectiveOn, string Commander);

public sealed record MilitaryGovernanceState(MilitaryAuthority Authority, DateOnly Since, DefenseApprover Approver,
    string? Officeholder, bool CanAuthorize, string Reason, string Commander, DateOnly CommanderSince,
    CommanderAppointment? PendingAppointment = null)
{
    public bool CanContinue => Authority is MilitaryAuthority.Civilian or MilitaryAuthority.Caretaker;
}
