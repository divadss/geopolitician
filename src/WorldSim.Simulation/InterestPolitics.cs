using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class InterestPolitics
{
    private static double Unit(double value) => Math.Clamp(value, 0, 1);

    // All stocks have a common accounting currency. Debt cannot create a
    // negative share or enlarge another group's liquid assets artificially.
    internal static InterestBalance Close(EconomicReport economy, InstitutionState institutions,
        PoliticalLife? prior, bool inquiry)
    {
        double largest = 0, resources = 0, income = 0, top = 0;
        var households = economy.Households;
        foreach (var group in households.Groups)
        {
            var net = Math.Max(0, group.Savings - group.Debt);
            largest = Math.Max(largest, net);
            resources += net;
            top = Math.Max(top, group.Income);
            income += Math.Max(0, group.Income);
        }
        var liquid = resources > 0 ? largest / resources : 0;
        var earner = income > 0 ? top / income : 0;
        // A negligible deposit base is weak evidence even if it is concentrated.
        var depth = Unit(resources / Math.Max(.000001, income * 3));
        var wealth = Unit((depth * liquid + (1 - depth) * earner - .25) / .60);
        double total = 0, concentrated = 0;
        foreach (var sector in economy.Industries)
        {
            var capital = Math.Max(0, sector.Capital);
            total += capital;
            concentrated += capital * Unit(sector.Concentration) * (1 - Unit(sector.PublicShare));
        }
        var market = total > 0 ? Unit(concentrated / total) : 0;
        var privateShare = Unit(.6 * institutions.Practice.Ownership.Industry.Private +
            .4 * institutions.Practice.Ownership.Services.Private);
        double donations = 0, funding = 0;
        if (prior != null)
            foreach (var party in prior.Parties)
            {
                if (!party.Admitted || party.Organization is not { } org) continue;
                donations += Math.Max(0, org.Donations);
                funding += Math.Max(0, org.Dues) + Math.Max(0, org.PublicGrant);
            }
        var dependence = donations > 0 ? donations / (donations + funding) : 0;
        var a = institutions.Practice.Axes;
        var safeguards = Unit((.46 * a.ExecutiveChecks + .24 * a.CivilLiberties +
            .18 * a.Economic.BusinessEntry + .12 * a.Competition) / 100);
        var patronage = Unit((prior?.Power.Patronage ?? 100 - a.ExecutiveChecks) / 100);
        var unions = Unit(.01 * a.CivilLiberties * (.32 + .28 * a.Competition / 100 +
            .30 * Unit((households.Poverty + economy.Labour.YouthRate) * 2) + .1 * a.Redistribution / 100));
        var capitalPower = privateShare * (.38 * wealth + .38 * market + .24 * dependence);
        // Concentration alone is insufficient. Capture needs access to a
        // weakly scrutinised government and persists after a cabinet changes.
        var target = Unit(capitalPower * (.72 + .60 * patronage + .35 * dependence) *
            (1 - .86 * safeguards) * (1 - .20 * unions));
        var old = prior?.Power.Interests;
        var previous = old?.Capture ?? target * .55;
        var capture = Unit(previous + (target - previous) * (target > previous ? .052 : .095) -
            (inquiry ? .15 * safeguards : 0));
        var months = capture >= .36 && privateShare >= .3 ? Math.Min(1200, 1 + (old?.Months ?? 0)) :
            capture < .29 || privateShare < .3 ? 0 : old?.Months ?? 0;
        return new(liquid, market, dependence, capitalPower, unions, safeguards, capture, months);
    }

    internal static double Influence(InterestBalance interests, PoliticalParty party, Bill bill)
    {
        var capital = bill.Title switch
        {
            "Payroll relief" or "Trade" => 1,
            "Tax reform" or "Social insurance" => -.7,
            "Electoral safeguards" when interests.Oligarchic => -1,
            _ => 0
        };
        var labour = bill.Title switch
        {
            "Social insurance" or "Housing" or "Healthcare" => 1,
            "Payroll relief" => -.65,
            _ => 0
        };
        if (capital == 0 && labour == 0) return 0;
        var org = party.Organization;
        var gifts = org == null ? 0 : org.Donations / Math.Max(.000001, org.Donations + org.Dues + org.PublicGrant);
        var support = capital * (2 * interests.Business * Unit(gifts) + 6 * interests.Capture) +
            labour * 3 * interests.Labour * Unit(party.Program.Welfare / 100);
        return Math.Clamp(bill.Direction * support, -6, 6);
    }
}
