using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private sealed record Claim(string Id, double MemberIncome, double Capacity, double Output,
        double Farms, double Regions, double Research, double Damage, double Assistance, EuropeanCountryFunding? Funding);

    // Keep the modelled share of countries outside the historical programme. Within the
    // observed group, scale each country's recorded spending intensity by current output.
    private static double[] ProgrammeShares(List<Claim> claims, Func<Claim, double> model,
        Func<EuropeanCountryFunding, double> intensity)
    {
        var shares = claims.Select(model).ToArray();
        var total = shares.Sum();
        if (total <= 0) return shares;
        var observed = new double[claims.Count];
        double covered = 0, referenceTotal = 0;
        for (var i = 0; i < claims.Count; i++)
        {
            shares[i] /= total;
            if (shares[i] <= 0 || claims[i].Funding is not { } funding) continue;
            observed[i] = intensity(funding) * claims[i].Output;
            if (observed[i] <= 0) continue;
            covered += shares[i];
            referenceTotal += observed[i];
        }
        for (var i = 0; i < shares.Length; i++)
            if (observed[i] > 0) shares[i] = covered * observed[i] / referenceTotal;
        return shares;
    }

    // Reimburse eligible activity once, in the same currency as the external accounts.
    // The undrawn share of the ceiling is never called from national treasuries.
    private EuropeanSettlement? EuropeanBudget(WorldState world, DateOnly month, int[][]? moved)
    {
        if (world.Europe is not { Dissolved: null } europe) return null;
        var budget = _scenario.History?.Europe?.Budget;
        var claims = new List<Claim>();
        foreach (var (id, status) in europe.Countries)
        {
            if (!status.Member && !status.Applicant) continue;
            var i = _countryIndex[id];
            var country = world.Countries[i];
            if (country.Institutions?.HasState != true) continue;
            var ids = moved?[i] ?? _countryRegions[i].RegionIndexes;
            double Dollars(int j, double value) => value / world.Currencies[_regionCurrencies[j]].UnitsPerDollar;
            var output = ids.Sum(j => Dollars(j, Math.Max(0, world.Regions[j].NominalOutput)));
            if (output <= 0) continue;
            var funding = budget?.Countries.GetValueOrDefault(id);
            var population = Math.Max(1L, country.Development?.Observation.Population ?? ids.Sum(j => _regions[j].Population));
            var need = Math.Clamp(1_500 * population / (output * 1e6), .25, 4);
            var administration = (country.Society?.Administration ?? _scenario.Countries[i].Institutions?.Capacity ?? 55) / 100;
            var corruption = (country.Politics?.Power.Corruption ?? 30) / 100;
            var resources = (country.Budget?.PublicConsumption ?? 0) /
                world.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            var matching = country.Budget == null ? 1 : Math.Clamp(resources / (.06 * output), 0, 1);
            var capacity = Math.Clamp((.45 + .65 * administration - .25 * corruption) * matching *
                (1 - .5 * (country.EconomyReport?.Funding?.Stress ?? 0)), 0, 1);
            if (status.Member)
            {
                capacity *= status.Alignment switch { > 0 and < 50 => 0, >= 50 and < 75 => .5, _ => 1 };
                var farms = ids.Sum(j => Dollars(j, Math.Max(0, world.Regions[j].Accounts?.Production.Agriculture ??
                    world.Regions[j].NominalOutput * .03)));
                var damage = ids.Sum(j => Dollars(j, world.Regions[j].NominalOutput * (world.Regions[j].District?.Damage ?? 0)));
                claims.Add(new(id, output * (funding?.IncomePerOutput ?? 1), capacity, output, farms, output * need * need,
                    output * (.25 + administration), damage, 0, funding));
            }
            else if (status.Stage != EuropeanStage.Suspended)
                claims.Add(new(id, 0, capacity, output, 0, 0, 0, 0, population * (.5 + status.Alignment / 200d), funding));
        }
        var ceiling = claims.Sum(c => c.MemberIncome) * (budget?.CeilingRate ?? .0112);
        if (ceiling <= 0) return null;
        var farmsShare = ProgrammeShares(claims, c => c.Farms, f => f.AgriculturePerOutput);
        var regionalShare = ProgrammeShares(claims, c => c.Regions, f => f.StructuralPerOutput);
        var researchShare = ProgrammeShares(claims, c => c.Research, f => f.ResearchPerOutput);
        var aidShare = ProgrammeShares(claims, c => c.Assistance, f => f.PreAccessionPerOutput);
        var damageTotal = claims.Sum(c => c.Damage);
        var accounts = new Dictionary<string, EuropeanFunds>(StringComparer.Ordinal);
        for (var i = 0; i < claims.Count; i++)
        {
            var c = claims[i];
            var farm = Math.Min(.5 * c.Farms, (budget?.AgricultureShare ?? .46) * ceiling * farmsShare[i]);
            var regional = (budget?.StructuralShare ?? .39) * ceiling * regionalShare[i];
            var research = (budget?.ResearchShare ?? .10) * ceiling * researchShare[i];
            var relief = Math.Min(.1 * c.Damage, .015 * ceiling * c.Damage / Math.Max(.001, damageTotal));
            var aid = (budget?.PreAccessionShare ?? .035) * ceiling * aidShare[i];
            var eligible = farm + regional + research + relief + aid;
            var draw = Math.Min(c.Capacity, .04 * c.Output / Math.Max(.001, eligible));
            accounts[c.Id] = new(0, farm * draw, regional * draw, research * draw, relief * draw, aid * draw, eligible);
        }
        var paid = accounts.Values.Sum(a => a.Received);
        // The rebate and its financing cease together if the UK leaves. Normalisation
        // also absorbs prior-year adjustments present in the published cash accounts.
        var ukParticipates = claims.Any(c => c.Id == "GBR" && c.MemberIncome > 0);
        double Assessment(Claim c) => c.MemberIncome *
            ((c.Funding?.ContributionRate ?? budget?.AverageContributionRate ?? 1) +
             (ukParticipates ? c.Funding?.UkCorrectionRate ?? 0 : 0));
        var assessments = claims.Sum(Assessment);
        foreach (var c in claims)
            accounts[c.Id] = accounts[c.Id] with { Contribution = Assessment(c) * paid / assessments };
        return new(month, ceiling, paid, accounts);
    }

    private WorldState WithEuropeanOpening(WorldState world)
    {
        if (world.Europe == null)
        {
            if (EuropeanIntegration.Open(_scenario, world) is not { } europe) return world;
            world = world with { Europe = europe };
        }
        // Older saves already applied some free-trade schedules, but kept
        // no political roster for them. Do not replay votes on restoration.
        var existing = world.Blocs;
        if (existing == null && world.Date == _scenario.Start)
            return world with { Blocs = ReviewBlocs(world, world, ImmutableArray.CreateBuilder<WorldEvent>()) };
        var union = world.Europe;
        var current = existing ?? [union.Bloc()];
        foreach (var treaty in _scenario.History?.Organizations ?? [])
        {
            if (treaty.Preference == null && treaty.Id is not ("ASEAN" or "GCC") || current.Any(b => b.Id == treaty.Id)) continue;
            var members = treaty.Members.Where(id => world.Constitution?.Order?.Status(id)?.Status != "Dissolved" &&
                union.Countries.GetValueOrDefault(id) is not ({ Member: true } or { Stage: EuropeanStage.Former })).ToArray();
            current = current.Add(new(treaty.Id, [.. members], [.. treaty.Members.Except(members)], 70, 0, null));
        }
        return existing == current ? world : world with { Blocs = current };
    }

    private readonly record struct Conversion(int Currency, int Anchor, DateOnly On, double Ratio);

    // National accounts stay in their historical reporting units. An invoice
    // issued after a conversion, however, settles in the common currency.
    private int[] SettlementCurrencies(Conversion[] conversions, DateOnly month)
    {
        var result = _countryCurrencies;
        foreach (var conversion in conversions)
        {
            if (conversion.On > month || conversion.Currency == conversion.Anchor) continue;
            if (ReferenceEquals(result, _countryCurrencies)) result = (int[])_countryCurrencies.Clone();
            for (var i = 0; i < result.Length; i++)
                if (result[i] == conversion.Currency) result[i] = conversion.Anchor;
        }
        return result;
    }

    private Conversion[] Conversions(EuropeanUnion? europe)
    {
        if (europe == null) return _datedCurrencyConversions;
        var active = new List<Conversion>();
        foreach (var (id, row) in europe.Countries)
            if (row is { EuroSince: { } since, EuroRatio: { } ratio })
                active.Add(new(_countryCurrencies[_countryIndex[id]], _euro, since, ratio));
        return [.. active];
    }
}
