using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<CommandOffice>))]
public enum CommandOffice
{
    President, Monarch, GovernorGeneral, Cabinet, Premier, DefenceMinister, ChiefOfStaff, Council,
    Commission, SupremeLeader, Parliament, Military, Collective, External, None
}

[JsonConverter(typeof(JsonStringEnumConverter<MilitaryVote>))]
public enum MilitaryVote { Executive, Cabinet, Council, Assembly, Both, Joint, Upper, Unavailable }

// Actor issues the instrument. Vote identifies whose consent is additionally
// required. A short emergency mandate is only available to a state under attack.
public sealed record MilitaryAct(CommandOffice Actor, MilitaryVote Vote, bool TwoThirds = false,
    int EmergencyDays = 0, bool UpperMajority = false)
{
    [JsonIgnore]
    public bool Parliamentary => Vote is MilitaryVote.Assembly or MilitaryVote.Both or MilitaryVote.Joint or MilitaryVote.Upper;
    [JsonIgnore]
    public bool RequiresUpper => Vote is MilitaryVote.Both or MilitaryVote.Joint or MilitaryVote.Upper;
    public int Required(int seats, bool upper = false) => Math.Max(1, TwoThirds && !(upper && UpperMajority) ? (2 * seats + 2) / 3 : seats / 2 + 1);

    internal bool Valid() => Enum.IsDefined(Actor) && Enum.IsDefined(Vote) &&
        (Vote == MilitaryVote.Unavailable) == (Actor is CommandOffice.None or CommandOffice.External) &&
        (!UpperMajority || TwoThirds && Vote == MilitaryVote.Both) &&
        (!TwoThirds || Parliamentary || Vote is MilitaryVote.Council or MilitaryVote.Cabinet) &&
        EmergencyDays is >= 0 and <= 365 && (EmergencyDays == 0 || Parliamentary);
}

public sealed record MilitaryLaw(CommandOffice Commander, CommandOffice Control, MilitaryAct Declaration,
    MilitaryAct Mobilization, CommandOffice? WartimeCommander = null, int? EmergencyReserveLimit = null,
    int? UpperSeats = null, int? ExecutiveReserveLimit = null)
{
    internal void Validate(string id)
    {
        if (!Enum.IsDefined(Commander) || !Enum.IsDefined(Control) ||
            WartimeCommander is { } war && !Enum.IsDefined(war) ||
            Declaration?.Valid() != true || Mobilization?.Valid() != true ||
            UpperSeats is <= 0 or > 10000 || ExecutiveReserveLimit is <= 0 ||
            ExecutiveReserveLimit != null && Mobilization.Vote != MilitaryVote.Executive ||
            EmergencyReserveLimit is <= 0 || EmergencyReserveLimit != null && Mobilization.EmergencyDays == 0)
            throw new InvalidDataException($"Invalid military constitution for {id}.");
    }
}
