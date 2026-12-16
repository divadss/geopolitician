using WorldSim.Core;

namespace WorldSim.Simulation;

// Regional receipts and grants are earmarked parts of the consolidated
// accounts. Never issue cash or add a second item to national spending.
internal static class HomeRule
{
    internal static bool Applies(string country, string id) => country == "DNK" && id is "GRL" or "FRO";

    internal static Dictionary<string, double> Poll(string id, double? support)
    {
        var autonomy = Math.Clamp(support ?? (id == "GRL" ? .39 : .34), .08, .74);
        return id == "GRL"
            ? new() { ["GL-S"] = (1 - autonomy) * .57, ["GL-A"] = (1 - autonomy) * .43, ["GL-I"] = autonomy }
            : new() { ["FO-J"] = (1 - autonomy) * .53, ["FO-F"] = (1 - autonomy) * .47, ["FO-T"] = autonomy };
    }

    internal static HomeAdministration Close(RegionState region, CountryState country, DateOnly date, HomeAdministration? old,
        double receipts, double grant, double spending)
    {
        var greenland = region.Id == "GRL";
        var dependence = Math.Clamp(grant / Math.Max(.001, spending), 0, 1);
        var food = region.Accounts?.Food;
        var cover = food is { Demand: > 0 } ? Math.Clamp(food.ClosingStock / food.Demand, 0, 4) : 0;
        var costs = (greenland ? 1.28 : 1.11) + .11 * Math.Max(0, 1 - cover);
        var target = (greenland ? .39 : .34) + .32 * (.35 - dependence) +
            .003 * (60 - region.Satisfaction) + .002 * (60 - country.GovernmentSupport);
        var support = Math.Clamp(.89 * (old?.Support ?? target) + .11 * target, .08, .74);
        var election = old?.Elected ?? (greenland ? new DateOnly(1999, 2, 16) : new DateOnly(1998, 4, 30));
        var cabinet = old?.Government ?? (greenland ? "Siumut" : "Fólkaflokkurin");
        if (date >= election.AddYears(4))
        {
            election = date;
            var winner = Poll(region.Id, support).MaxBy(p => p.Value).Key;
            cabinet = winner switch
            {
                "GL-S" => "Siumut",
                "GL-A" => "Atassut",
                "GL-I" => "Inuit Ataqatigiit",
                "FO-J" => "Javnaðarflokkurin",
                "FO-F" => "Fólkaflokkurin",
                _ => "Tjóðveldi"
            };
        }
        var tax = Math.Clamp(country.IncomeTaxRate + (greenland ? .035 : .015) +
            (cabinet is "Fólkaflokkurin" or "Atassut" ? -.02 : .008) + .03 * (dependence - .3), 0, .6);
        return new(cabinet, election, support, tax, receipts, grant, spending, costs, cover, false);
    }
}
