using WorldSim.Core;

namespace WorldSim.Simulation;

// Resolve membership from the offices in force. A recent survey, campaign
// pledge or public opinion bloc does not confer executive authority.
internal readonly struct CabinetMandate
{
    private readonly CountryState country;
    private readonly PresidentialPact? pact;
    private readonly IReadOnlyList<string>? parties;
    internal string? Leader { get; }

    internal CabinetMandate(CountryState country, CountryDefinition? definition = null)
    {
        this.country = country;
        var order = country.Institutions?.Government;
        var chamber = country.Assembly;
        if (order?.Suspended == true || chamber?.IndependentCaretaker == true) return;
        Leader = InstitutionalReview.Cabinet(country, order);
        if (order == null && country.GovernmentTerm == 1 && country.Politics == null &&
            definition?.Charter is { } charter && chamber is { Provisional: false, Constituent: false })
        {
            // The first political close precedes the first regime review.
            // Use an explicit nomination or the sole eligible organisation
            // under one-party rule. A seat plurality is insufficient.
            if (charter.Executive == ExecutiveModel.Party && definition.Assembly != null)
            {
                Leader = null;
                foreach (var (id, seats) in chamber.Seats)
                {
                    if (seats <= 0 || definition.Assembly.Parties.GetValueOrDefault(id) is not { Unaffiliated: false }) continue;
                    if (Leader != null) { Leader = null; break; }
                    Leader = id;
                }
            }
            else if (charter.Executive == ExecutiveModel.Presidential && chamber.OpeningExecutive == null &&
                country.ExecutiveCycle == null && chamber.Cabinet is not { Count: > 0 })
                Leader = charter.Representation?.Presidency?.OpeningParty;
        }
        if (country.Politics is { } life && life.Term == country.GovernmentTerm)
        {
            if (life.PresidentialPact is { } coalition && coalition.President == Leader)
                pact = coalition;
            else if (order?.Charter?.Executive == ExecutiveModel.Directory)
                parties = life.PartiesDetail?.Pact.Partners;
        }
        parties ??= chamber?.Cabinet;
    }

    internal bool Includes(string id) => pact != null ? pact.Partners.Contains(id) :
        parties is { Count: > 0 } ? parties.Contains(id) : Leader == id;

    internal double BySeats(Func<Manifesto, double> score, double fallback)
    {
        double total = 0, weighted = 0;
        foreach (var party in country.Politics?.Parties ?? [])
        {
            if (!Includes(party.Id)) continue;
            if (pact == null && parties is not { Count: > 0 }) return score(party.Program);
            var seats = Math.Max(1, country.Assembly?.Seats.GetValueOrDefault(party.Id) ?? 0);
            total += seats;
            weighted += seats * score(party.Program);
        }
        return total > 0 ? weighted / total : fallback;
    }

    // Ministers have equal input on utility policy. The external programme
    // reflects the support of the governing groups or a dual executive's
    // constitutional division of powers. Compute each pair or triple once.
    internal (double Environment, double Welfare) Utilities()
    {
        double environment = 0, welfare = 0;
        var n = 0;
        foreach (var party in country.Politics?.Parties ?? [])
        {
            if (!Includes(party.Id)) continue;
            environment += party.Program.Environment;
            welfare += party.Program.Welfare;
            n++;
        }
        return n > 0 ? (environment / n, welfare / n) : (45, 50);
    }

    internal GovernmentDirection? Direction => country.Politics?.Direction is { } d &&
        d.Party == Leader && d.Term == country.GovernmentTerm ? d : null;

    internal (double Integration, double Openness, double Defence) ForeignPolicy()
    {
        if (Direction?.External?.Platform is { } split)
            return (split.Integration, split.Openness, split.Defence);
        double total = 0, integration = 0, openness = 0, defence = 0;
        foreach (var party in country.Politics?.Parties ?? [])
        {
            if (!Includes(party.Id)) continue;
            var weight = Math.Max(1, party.Support);
            total += weight;
            integration += weight * party.Program.Integration;
            openness += weight * party.Program.Openness;
            defence += weight * party.Program.Defence;
        }
        return total > 0 ? (integration / total, openness / total, defence / total) : (50, 50, 50);
    }
}
