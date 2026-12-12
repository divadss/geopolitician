namespace WorldSim.Core;

public sealed record PartyPlatformPeriod(DateOnly From, DateOnly Until, double EconomicFreedom, double SocialProgress);

public readonly record struct PartyPlatform(double EconomicFreedom, double SocialProgress)
{
    public static PartyPlatform? ForGovernment(CountryDefinition country, CountryState government, DateOnly date)
    {
        if (government.Politics is { } politics && government.Assembly?.Cabinet is { Count: > 0 } cabinet)
        {
            double weight = 0, market = 0, progress = 0;
            foreach (var member in politics.Parties)
            {
                if (!cabinet.Contains(member.Id)) continue;
                var votes = Math.Max(1, government.Assembly.Seats.GetValueOrDefault(member.Id));
                weight += votes;
                market += member.Program.Market * votes;
                progress += member.Program.Progress * votes;
            }
            if (weight > 0) return new(market / weight, progress / weight);
        }
        if (country.Assembly?.Parties is not { } parties) return null;
        if (government.Assembly is { Cabinet.Count: > 0 } assembly)
        {
            var seats = 0;
            double economics = 0, social = 0;
            foreach (var id in assembly.Cabinet)
            {
                if (!parties.TryGetValue(id, out var party)) continue;
                var weight = Math.Max(1, assembly.Seats.GetValueOrDefault(id));
                var platform = ForParty(party, date);
                seats += weight;
                economics += weight * platform.EconomicFreedom;
                social += weight * platform.SocialProgress;
            }
            if (seats > 0) return new(economics / seats, social / seats);
        }

        var affiliation = government.ParliamentaryOffices?.HeadOfGovernment.Affiliation;
        var governingParty = affiliation is null ? null : parties.Values.FirstOrDefault(party => party.Name == affiliation);
        if (governingParty is not null) return ForParty(governingParty, date);
        var incumbent = government.ExecutiveCycle?.Officeholder.PartyId;
        return incumbent is not null && parties.TryGetValue(incumbent, out var officeParty) ? ForParty(officeParty, date) : null;
    }

    public static PartyPlatform ForParty(AssemblyParty party, DateOnly date) =>
        party.Platform is { } platform && date >= platform.From && date < platform.Until
            ? new(platform.EconomicFreedom, platform.SocialProgress)
            : ForFamily(party.Family);

    public static PartyPlatform ForFamily(int? family) => family switch
    {
        10 => new(54, 80),
        20 => new(32, 54),
        30 => new(56, 68),
        40 => new(75, 69),
        50 => new(65, 44),
        60 => new(77, 42),
        70 => new(60, 33),
        _ => new(60, 50),
    };

    public double DistanceFrom(PartyPlatform other) =>
        Math.Abs(EconomicFreedom - other.EconomicFreedom) + Math.Abs(SocialProgress - other.SocialProgress);
}
