using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FoundingParties
{
    internal static bool Organisation(CountryDefinition? country, PoliticalParty party) =>
        party.Admitted && party.Id is not ("civic-forum" or "civic-bloc" or "independent") &&
        country?.Assembly?.Parties.GetValueOrDefault(party.Id) is not ({ Unaffiliated: true } or { Appointed: true });

    internal static ImmutableArray<FoundingBranch> Branches(CountryDefinition country, CountryState parent,
        ImmutableArray<Constituency> districts, DateOnly on)
    {
        if (districts.IsDefaultOrEmpty || parent.Politics is not { } life || life.AsOf > on) return default;
        var eligible = ElectionField.AtPoll(life, parent.Institutions?.Government, country.Charter, on);
        var backing = new double[eligible.Parties.Length];
        double total = 0;
        foreach (var district in districts)
        {
            if (district.Eligible <= 0 || district.Turnout <= 0) continue;
            var voters = district.Eligible * Math.Min(1, district.Turnout / 100);
            for (var i = 0; i < Math.Min(district.Support.Length, backing.Length); i++)
            {
                if (district.Support[i] <= 0 || !Organisation(country, eligible.Parties[i])) continue;
                var cast = voters * district.Support[i] / 100;
                backing[i] += cast;
                total += cast;
            }
        }
        if (total <= 0) return default;
        // A single organisation cannot establish a competitive party system.
        // Leave the ordinary governing and opposition movements in that case.
        var groups = ImmutableArray.CreateBuilder<FoundingBranch>();
        for (var i = 0; i < backing.Length; i++)
        {
            if (backing[i] <= 0) continue;
            var party = eligible.Parties[i];
            groups.Add(new(party.Id, party.Name, party.Family, party.Program, 100 * backing[i] / total));
        }
        return groups.Count >= 2 ? groups.DrainToImmutable() : default;
    }

    internal static bool CanRegister(CountryState country, List<PoliticalParty> current) =>
        !country.FoundingBranches.IsDefaultOrEmpty && country.Assembly == null &&
        country.Institutions?.Government is { NewConstitution: true, Elections: not null } order &&
        order.Charter?.Executive != ExecutiveModel.Party && order.PermitsElections(country) &&
        current.All(p => p.Id is "civic-bloc" or "civic-forum");
}
