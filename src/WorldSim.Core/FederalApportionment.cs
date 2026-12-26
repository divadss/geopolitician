namespace WorldSim.Core;

// A state elects a delegation and may allocate its presidential electors
// by district. A federal district can have electors but no voting delegation.
public sealed record FederalDistrict(int Seats, IReadOnlyDictionary<int, string> Senate, double FirstShare,
    bool ByDistrict = false, int FixedElectors = 0)
{
    public int Electors(int districts) => Seats == 0 ? FixedElectors : districts + Senate.Count;
}

public sealed record FederalApportionment(int CensusYear, int CensusInterval, string First, string Second,
    double FirstShare, int ReferenceYear, IReadOnlyDictionary<string, FederalDistrict> States, int CountMonth, int CountDay)
{
    internal void Validate(CountryDefinition country)
    {
        InvalidDataException Invalid() => new($"Invalid federal districts for {country.Id}.");
        if (country.Charter is not { Structure: StateStructure.Federal, Representation.Renewal: { } renew } charter ||
            States is not { Count: > 0 } || country.Assembly is not { } chamber ||
            CensusYear is < 1 or > 9999 || CensusInterval is < 1 or > 100 || CensusYear > chamber.Opening.Date.Year ||
            ReferenceYear is < 1 or > 9999 || ReferenceYear > chamber.Opening.Date.Year + 1 ||
            CountMonth is < 1 or > 12 || CountDay < 1 || CountDay > DateTime.DaysInMonth(2001, CountMonth) ||
            First == Second || !Party(First) || !Party(Second) || !ValidShare(FirstShare) ||
            renew.FirstYear <= renew.Years * renew.Portion) throw Invalid();
        var regions = country.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        long upper = 0;
        long lower = 0;
        var classes = new HashSet<int>();
        foreach (var (id, unit) in States)
        {
            if (unit == null || !regions.Contains(id) || unit.Seats is < 0 or > 10000 ||
                unit.FixedElectors is < 0 or > 10000 || unit.Senate == null ||
                unit.Senate.Any(x => x.Key < 1 || x.Key > renew.Portion || !Party(x.Value)) ||
                !ValidShare(unit.FirstShare) ||
                (unit.Seats == 0 ? unit.Senate.Count > 0 || unit.FixedElectors == 0 || unit.ByDistrict
                    : unit.Senate.Count == 0 || unit.FixedElectors > 0)) throw Invalid();
            lower += unit.Seats;
            upper += unit.Senate.Count;
            classes.UnionWith(unit.Senate.Keys);
        }
        if (lower != chamber.Opening.Size || upper != charter.Representation.Upper ||
            classes.Count != renew.Portion) throw Invalid();

        bool Party(string id) => !string.IsNullOrWhiteSpace(id) &&
            country.Assembly?.Parties.GetValueOrDefault(id)?.Unaffiliated == false;
        static bool ValidShare(double share) => share is >= 0 and <= 1;
    }
}
