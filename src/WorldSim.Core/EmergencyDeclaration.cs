using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<EmergencyCause>))]
public enum EmergencyCause { Invasion, CivilConflict, FoodShortage, PublicOrder, Disaster }

[JsonConverter(typeof(JsonStringEnumConverter<EmergencyOutcome>))]
public enum EmergencyOutcome { Declared, Renewed, Overridden, Lifted, Refused, Annulled, TermLimit, Superseded }

// A temporary authorization and its last review belong to the institution,
// independently of the suspension of the regular constitutional order.
public sealed record EmergencyDeclaration(EmergencyCause Cause, DateOnly Declared, DateOnly Expires,
    int Renewals = 0, EmergencyOutcome Outcome = EmergencyOutcome.Declared, DateOnly? Ended = null,
    int Votes = 0, int Seats = 0)
{
    public bool Applies(DateOnly on) => Ended == null && Declared <= on && on < Expires;
}
