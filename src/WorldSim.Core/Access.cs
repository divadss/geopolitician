namespace WorldSim.Core;

// Historical profiles use percentage points. Ownership and planning are separate:
// an oil exporter may own most industry yet allow private investment and travel.
public sealed record AccessProfile(int Isolation, int Exit, int Entry, int Residence, int Censorship,
    int Planning, int PrivateIndustry, int PrivateServices, int Rationing,
    string? Patron = null, string? PriorityRegion = null, string? Zone = null, string? Family = null,
    string? Embargo = null);

// Settled monthly fractions, except for the parallel exchange-rate multiplier.
public sealed record AccessState(double Isolation, double Exit, double Entry, double Residence,
    double Censorship, double Planning, double Rationing, double Fear, double Grievance,
    double InformalShare, double ExchangePremium, double Malnutrition, double PowerShortage,
    double PatronDependence, double StatisticalConfidence, double ZoneShare, double FinancialAccess,
    double PoliticalExits = 0)
{
    public static AccessState? Open(CountryDefinition country)
    {
        if (country.Access is not { } p) return null;
        var zone = country.Regions.Where(r => r.Id == p.Zone).Sum(r => r.MonthlyOutputMillions)
            / Math.Max(1e-8, country.Regions.Sum(r => r.MonthlyOutputMillions));
        double isolation = p.Isolation / 100d, censorship = p.Censorship / 100d;
        return new(isolation, p.Exit / 100d, p.Entry / 100d, p.Residence / 100d,
            censorship, p.Planning / 100d, p.Rationing / 100d, .72 * censorship, 0,
            .08 * isolation, 1 + 2 * isolation * isolation, 0, 0, 0,
            1 - .65 * censorship, zone, CapitalAccess(isolation, zone));
    }

    public static double CapitalAccess(double isolation, double zone) =>
        Math.Clamp(Math.Pow(1 - isolation, 2) + .75 * zone * isolation, 0, 1);
}
