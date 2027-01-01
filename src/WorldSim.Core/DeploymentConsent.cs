using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<WarChamber>))]
public enum WarChamber { Assembly, Both, Upper }

[JsonConverter(typeof(JsonStringEnumConverter<DeploymentMission>))]
public enum DeploymentMission { Expedition, CollectiveDefence, Defence, WarEmergency, Declaration, Mobilization }

[JsonConverter(typeof(JsonStringEnumConverter<ConsentStatus>))]
public enum ConsentStatus { Defence, Provisional, Granted, Denied, Withdrawn }

[JsonConverter(typeof(JsonStringEnumConverter<ConsentBasis>))]
public enum ConsentBasis
{
    SelfDefence, Executive, Chamber, Upper, Joint, Committee, MilitaryCouncil,
    Caretaker, Vacancy, NoAuthority, TerritorialLimit, Scenario, DomesticGuard
}

// One consent per government and conflict. The voter counts are retained with
// the decision so later changes to the chamber cannot alter its legal history.
public sealed record DeploymentConsent(string Country, WarApproval Rule, DeploymentMission Mission, ConsentStatus Status,
    ConsentBasis Basis, DateOnly On, DateOnly? ReviewOn, int Term, int Votes = 0, int Seats = 0,
    int UpperVotes = 0, int UpperSeats = 0)
{
    [JsonIgnore]
    public bool Permitted => Status is not (ConsentStatus.Denied or ConsentStatus.Withdrawn);
}
