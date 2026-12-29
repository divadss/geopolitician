using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record TransitionForm(string Id, int Premium, string Risk);
public sealed record TransitionOffer(string Id, int Premium, ImmutableArray<TransitionForm> Forms);

// A purchase selects the government that emerges from an event. An incumbent
// changing the constitution instead needs the ordinary ratification process.
public static class NationalTransition
{
    internal sealed record Route(string Id, string Title, int Percent, int Support, int Loyalty, int Protest, int Capital);
    internal static readonly Route[] Routes =
    [
        new("referendum", "Celostátní ústavní referendum", 10, 5, 0, -6, 45),
        new("assembly", "Dohoda o nové ústavě", 5, 2, 0, -3, 35),
        new("congress", "Mimořádný sjezd vládní strany", 12, -3, 2, 6, 28),
        new("uprising", "Lidové povstání", 15, 3, -15, 12, 24),
        new("coup", "Vojenský převrat", 20, -14, 8, 24, 16)
    ];

    internal static ImmutableArray<TransitionOffer> Offers(WorldState world, CountryState country, GovernmentForm current, int price)
    {
        if (world.PlayerStates?.Protected(country.Id) == true || world.PlayerStates?.Reserved(country.Id) == true ||
            country.Institutions?.Government is not { } regime || country.Development == null ||
            world.Constitution?.Order?.Status(country.Id)?.Lost == true) return [];
        var forces = world.Security?.Defense.FirstOrDefault(d => d.CountryId == country.Id);
        var federation = world.Constitution?.Federations.FirstOrDefault(f => f.Members.Contains(country.Id));
        var canRotate = federation != null && federation.Members.Any(id => id != country.Id &&
            world.Countries.Any(c => c.Id == id && c.Institutions?.Government?.Crown != null));
        bool Eligible(string route) => route switch
        {
            "referendum" => regime.PermitsElections(country) && !regime.Military && country.Politics != null,
            "assembly" => country.Assembly is { Caretaker: false, Seats.Count: > 0 } && !regime.Suspended,
            "congress" => regime.GoverningParty != null || country.Assembly?.Cabinet?.Count > 0,
            "uprising" => regime.Protest >= 30 || country.GovernmentSupport < 45 || regime.Level == RegimeState.Closed,
            "coup" => forces?.ActivePersonnel > 0 && forces.Governance?.CanContinue != false,
            _ => false
        };
        bool Compatible(string route, GovernmentForm model) => model.Id != current.Id &&
            (model.Id != "rotating" || canRotate) && (model.Id != "junta" || route == "coup") && (route switch
            {
                "assembly" or "referendum" => model.Competition >= 35,
                "congress" => model.Id is "party" or "personal" or "electoral" or "assembly" or "parliament",
                _ => true
            });
        return [.. Routes.Where(r => Eligible(r.Id)).Select(r => new TransitionOffer(r.Id,
            StatePrices.Round(price * r.Percent / 100d),
            [.. FoundingCatalog.Forms.Where(f => Compatible(r.Id, f)).Select(f => new TransitionForm(f.Id, f.Premium(price, current),
                Pressure(country, r.Id, f.Distance(current)) switch { < .12 => "low", < .25 => "medium", _ => "high" }))]))
            .Where(r => !r.Forms.IsEmpty)];
    }

    // Game weights per review. The vote itself is settled at the handover.
    // The following months respond to the actual cabinet, unrest and loyalty.
    internal static double Pressure(CountryState country, string route, double distance)
    {
        var government = country.Institutions!.Government!;
        var shock = route switch { "coup" => .18, "uprising" => .14, "congress" => .08, "referendum" => .04, _ => .025 };
        return Math.Clamp(shock + distance / 700 + government.Protest / 600 +
            Math.Max(0, 55 - country.GovernmentSupport) / 400 + Math.Max(0, 60 - government.ArmyLoyalty) / 500, .025, .65);
    }

    public static bool Matches(GovernmentOffer offer, SeatOrder order)
    {
        if (offer.Country != order.Country || offer.Term != order.Term || offer.Form != order.Form ||
            offer.Offices.FirstOrDefault(o => !o.Occupied && o.Role == order.Role && o.Party == order.Party) is not { } job)
            return false;
        if (order.Transition == null && order.NewForm == null) return job.Credits == order.Credits;
        return job.Role == GovernmentMarket.Executive &&
            offer.Transitions.FirstOrDefault(r => r.Id == order.Transition) is { } route &&
            route.Forms.FirstOrDefault(f => f.Id == order.NewForm) is { } form &&
            order.Credits == (long)job.Credits + route.Premium + form.Premium;
    }
}
