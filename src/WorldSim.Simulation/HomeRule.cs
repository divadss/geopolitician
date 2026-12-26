using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record HomeParty(string Id, string Name, double IncomeTaxChange = .008);

internal sealed record HomeCharter(string Parent, string Region, int Term, DateOnly Previous, HomeParty Opening,
    HomeParty First, HomeParty Second, HomeParty Autonomy, double Support, double Split, double Tax,
    double Costs, double Equalization)
{
    internal Dictionary<string, double> Poll(double? support)
    {
        var autonomy = Math.Clamp(support ?? Support, .08, .74);
        return new()
        {
            [First.Id] = (1 - autonomy) * Split,
            [Second.Id] = (1 - autonomy) * (1 - Split),
            [Autonomy.Id] = autonomy
        };
    }

    internal HomeParty Party(string id) => id == First.Id ? First : id == Second.Id ? Second : Autonomy;
}

// Starting territorial statutes and lists. Leaving the parent ends the
// special arrangements. The local result and the transfer evolve separately.
internal static class HomeRule
{
    private static readonly HomeParty Siumut = new("GL-S", "Siumut");
    private static readonly HomeParty PeoplesParty = new("FO-F", "Fólkaflokkurin", -.02);
    private static readonly FrozenDictionary<string, HomeCharter> Rules = new HomeCharter[]
    {
        new("DNK", "GRL", 4, new(1999, 2, 16), Siumut, Siumut, new("GL-A", "Atassut", -.02),
            new("GL-I", "Inuit Ataqatigiit"), .39, .57, .035, 1.28, 2.4),
        new("DNK", "FRO", 4, new(1998, 4, 30), PeoplesParty, new("FO-J", "Javnaðarflokkurin"), PeoplesParty,
            new("FO-T", "Tjóðveldi"), .34, .53, .015, 1.11, 1.5)
    }.ToFrozenDictionary(c => c.Region, StringComparer.Ordinal);

    internal static HomeCharter? Find(string id) => Rules.GetValueOrDefault(id);
    internal static bool Applies(string country, string id) => Find(id)?.Parent == country;
    internal static double Weight(string country, string region) =>
        Find(region) is { } charter && charter.Parent == country ? charter.Equalization : 1;

    // Regional receipts and grants are earmarked parts of the consolidated
    // accounts. Never issue cash or add a second item to national spending.
    internal static HomeAdministration Close(HomeCharter charter, RegionState region, CountryState country, DateOnly date,
        HomeAdministration? old, double receipts, double grant, double spending, bool blocked)
    {
        var dependence = Math.Clamp(grant / Math.Max(.001, spending), 0, 1);
        var food = region.Accounts?.Food;
        var cover = food is { Demand: > 0 } ? Math.Clamp(food.ClosingStock / food.Demand, 0, 4) : 0;
        var costs = charter.Costs + .11 * Math.Max(0, 1 - cover);
        var target = charter.Support + .32 * (.35 - dependence) +
            .003 * (60 - region.Satisfaction) + .002 * (60 - country.GovernmentSupport);
        var support = Math.Clamp(.89 * (old?.Support ?? target) + .11 * target, .08, .74);
        var election = old?.Elected ?? charter.Previous;
        var cabinet = old?.Government ?? charter.Opening.Name;
        DateOnly? deferred = null;
        if (election.Year + charter.Term <= date.Year &&
            (date.Year > election.Year + charter.Term || date.Month >= election.Month))
        {
            if (blocked || country.Institutions?.Government?.Suspended == true)
                deferred = new(election.Year + charter.Term, election.Month, 1);
            else
            {
                election = date;
                var winner = charter.Poll(support).MaxBy(p => p.Value).Key;
                cabinet = charter.Party(winner).Name;
            }
        }
        var taxChange = cabinet == charter.First.Name ? charter.First.IncomeTaxChange :
            cabinet == charter.Second.Name ? charter.Second.IncomeTaxChange : charter.Autonomy.IncomeTaxChange;
        var tax = Math.Clamp(country.IncomeTaxRate + charter.Tax + taxChange + .03 * (dependence - .3), 0, .6);
        return new(cabinet, election, support, tax, receipts, grant, spending, costs, cover, false) { Postponed = deferred };
    }
}
