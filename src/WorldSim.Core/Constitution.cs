using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// A federation has one international identity and multiple local fiscal and currency areas.
public sealed record Mandate(string Member, double Support, double Turnout, bool Consent);
public sealed record ConstitutionalProcess(string Id, string Name, string Kind, ImmutableArray<string> Members,
    ImmutableArray<string> Regions, string Stage, int Years, DateOnly Updated, ImmutableArray<Mandate> Mandates,
    string Reason, string EventId)
{
    public string? ObserverMission { get; init; }
}
public sealed record SettlementTerms(double ResourceShare, string? TransitPartner, bool HasPort)
{
    // Monthly capacity of the domestic lines that now cross a border.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double GridCapacity { get; init; }

    // A unilateral user of the predecessor's money has no vote on its policy.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExternalMoney { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CurrencyIssue? Issue { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PensionShares? PensionShares { get; init; }
}
public sealed record CurrencyIssue(string Code, int Slot, DateOnly On, double ReferenceRate, double BaseUnitsPerDollar);
public sealed record Independence(string Id, string Name, string Flag, string Parent, ImmutableArray<string> Regions, DateOnly Since)
{
    public SettlementTerms? Terms { get; init; }
}
public sealed record Federation(string Id, string Name, string Flag, ImmutableArray<string> Members, DateOnly Since,
    string Chair, double Cohesion, double IncomeTaxTarget);
public sealed record ConstitutionalState(ImmutableArray<ConstitutionalProcess> Processes,
    ImmutableArray<Independence> States, ImmutableArray<Federation> Federations)
{
    public TerritorialOrder? Order { get; init; }
}

public static class ConstitutionalMap
{
    // Replay the dated changes over the original configuration. No mutation of the opening scenario
    // or of older snapshots, and no renumbering of existing country indexes.
    public static Scenario At(this Scenario opening, WorldState world)
    {
        var scenario = opening;
        if (world.Security?.AdditionalDisputes is { Length: > 0 } extra && scenario.Security is { } rules)
        {
            var known = rules.Disputes.Select(x => x.Id).ToHashSet();
            var missing = extra.Where(x => !known.Contains(x.Id)).ToArray();
            if (missing.Length > 0)
                scenario = scenario with { Security = rules with { Disputes = rules.Disputes.AddRange(missing) } };
        }
        if (world.Security?.Measures is { Length: > 0 } measures && scenario.Security is { } security)
        {
            var known = (security.Sanctions ?? []).Select(x => x.Id).ToHashSet();
            var missing = measures.Where(x => !known.Contains(x.Restriction.Id)).ToArray();
            if (missing.Length > 0)
                scenario = scenario with
                {
                    Security = security with
                    {
                        Sanctions = (security.Sanctions ?? []).AddRange(missing.Select(x => x.Restriction)),
                        TradeCases = (security.TradeCases ?? []).AddRange(missing.Select(x => x.Challenge).OfType<TradeCaseDefinition>())
                    }
                };
        }
        if (world.Constitution?.States is { Length: > 0 } states)
        {
            foreach (var state in states)
            {
                if (!scenario.Countries.Any(c => c.Id == state.Id)) scenario = Separate(scenario, state);
                else if (scenario.Successions.FirstOrDefault(x => x.Id == state.Id) is { } known && known.Terms != state.Terms)
                    scenario = scenario with { Successions = scenario.Successions.Replace(known, state) };
            }
            // States can issue money in a different order than they became independent.
            // Preserve slot indexes when loading a snapshot or replaying several changes.
            if (states.Any(s => s.Terms?.Issue != null))
                foreach (var state in states.Where(s => s.Terms?.Issue != null).OrderBy(s => s.Terms!.Issue!.Slot))
                    scenario = WithIssue(scenario, state);
        }
        if (world.Constitution?.Order is { Governments.Length: > 0 } order)
        {
            var identities = order.Governments.ToDictionary(g => g.Id);
            var revised = scenario.Countries.ToBuilder();
            bool changed = false;
            for (int i = 0; i < revised.Count; i++)
            {
                var country = revised[i];
                if (!identities.TryGetValue(country.Id, out var identity)) continue;
                var settled = identity.Status is "Independent" or "Partial recognition" or "Unrecognized";
                var regime = settled && scenario.History?.Territories.GetValueOrDefault(country.Id)?.Mandate != null
                    ? "Republic" : country.Regime;
                if (country.Name == identity.Name && country.Flag == identity.Flag && country.Regime == regime) continue;
                revised[i] = country with { Name = identity.Name, Flag = identity.Flag, Regime = regime };
                changed = true;
            }
            if (changed) scenario = scenario with { Countries = revised.ToImmutable() };
        }
        return scenario;
    }

    private static Scenario WithIssue(Scenario scenario, Independence state)
    {
        var issue = state.Terms!.Issue!;
        if (issue.Slot == scenario.Currencies.Length)
            scenario = scenario with
            {
                Currencies = scenario.Currencies.Add(new(issue.Code, issue.Code, issue.ReferenceRate, issue.BaseUnitsPerDollar))
            };
        if ((uint)issue.Slot >= (uint)scenario.Currencies.Length || scenario.Currencies[issue.Slot].Id != issue.Code)
            throw new InvalidDataException("A currency issue does not match the recorded monetary accounts.");
        var country = scenario.Countries.First(c => c.Id == state.Id);
        return country.CurrencyId == issue.Code ? scenario : scenario with
        {
            Countries = scenario.Countries.Replace(country, country with { CurrencyId = issue.Code })
        };
    }

    public static BankingBalance Share(this BankingBalance b, double f) =>
        new(b.Loans * f, b.NonperformingLoans * f, b.LiquidAssets * f, b.OtherAssets * f, b.Deposits * f,
            b.OtherFunding * f, b.Equity * f, b.CentralBankBorrowing * f, b.CentralBankInterestPayable * f);

    private static Scenario Separate(Scenario scenario, Independence state)
    {
        var countries = scenario.Countries;
        var parent = countries.Single(c => c.Id == state.Parent);
        var selected = state.Regions.ToHashSet(StringComparer.Ordinal);
        var regions = parent.Regions.Where(r => selected.Contains(r.Id)).ToImmutableArray();
        if (regions.Length == 0 || regions.Length != state.Regions.Length || regions.Length >= parent.Regions.Length)
            throw new InvalidDataException("A separation must transfer a proper subset of the parent's regions.");
        var share = (double)regions.Sum(r => r.Population) / parent.Regions.Sum(r => r.Population);
        IReadOnlyList<HistoricalYearCalibration>? Series(bool successor) => parent.Historical?.Select(row =>
        {
            if (row.NetMigration is not { } n) return row;
            var count = (int)Math.Round(n * share);
            return row with { NetMigration = successor ? count : n - count };
        }).ToArray();
        OpeningDemandCalibration? Demand(double fraction) => parent.OpeningDemand is { OpeningOilTwh: > 0 } demand
            ? demand with { OpeningOilTwh = demand.OpeningOilTwh * fraction } : parent.OpeningDemand;
        var remaining = parent with
        {
            Regions = [.. parent.Regions.Where(r => !selected.Contains(r.Id))],
            Historical = Series(false),
            OpeningDemand = Demand(1 - share),
            OpeningDebtMillions = parent.OpeningDebtMillions * (1 - share)
        };
        // Continuity of institutions and currency. No inheritance of named officeholders,
        // country-specific electoral calendars, historical memberships or external guarantees.
        var opening = parent.Opening ?? OpeningStatistics.Default;
        var regionalMood = regions.Sum(r => (r.Opening ?? opening).Satisfaction * r.Population)
            / Math.Max(1, regions.Sum(r => r.Population));
        var child = new CountryDefinition(state.Id, state.Name, parent.CurrencyId, state.Flag, parent.Regime,
            parent.IncomeTaxRate, parent.SalesTaxRate, parent.OpeningDebtMillions * share, regions,
            Opening: opening with { GovernmentSupport = Math.Clamp(regionalMood - 8, 0, 100) },
            Institutions: parent.Institutions, ModeledPolitics: true, Fiscal: parent.Fiscal,
            ResearchOutputShare: parent.ResearchOutputShare, OpeningDemand: Demand(share), Historical: Series(true));
        var pensions = scenario.Pensions;
        if (pensions?.FirstOrDefault(p => p.CountryId == parent.Id) is { } p)
        {
            var pensionShare = state.Terms?.PensionShares;
            var count = (long)Math.Round(p.OpeningBeneficiaries * (pensionShare?.Recipients ?? share));
            var amount = p.AnnualSpendingMillions * (pensionShare?.Awards ?? share);
            pensions = pensions.Value.Replace(p, p with
            {
                AnnualSpendingMillions = p.AnnualSpendingMillions - amount,
                OpeningBeneficiaries = p.OpeningBeneficiaries - count
            }).Add(p with
            {
                CountryId = child.Id,
                AnnualSpendingMillions = amount,
                OpeningBeneficiaries = count
            });
        }
        var banking = scenario.Banking;
        if (banking?.FirstOrDefault(b => b.CountryId == parent.Id) is { } b)
            banking = banking.Value.Replace(b, b with { Opening = b.Opening.Share(1 - share) }).Add(b with
            {
                CountryId = child.Id,
                Opening = b.Opening.Share(share),
                Shocks = null,
                AssetSales = null,
                Recapitalizations = null,
                LoanTransfers = null,
                Evidence = null
            });
        var origins = scenario.EnergyOrigins.ToDictionary();
        if (origins.TryGetValue(parent.Id, out var energy))
        {
            origins[parent.Id] = energy.Portion(1 - share);
            origins[child.Id] = energy.Portion(share);
        }
        return scenario with
        {
            // A departing capital becomes the seat of its successor. Preserve
            // any other existing seat before selecting a replacement region.
            CapitalRegions = scenario.CapitalRegions is { } seats && !remaining.Regions.Any(r => seats.Contains(r.Id))
                && selected.Overlaps(seats) ? [.. seats, remaining.Regions.MaxBy(r => r.Population)!.Id]
                : scenario.CapitalRegions is { } capitals && !selected.Overlaps(capitals)
                    ? [.. capitals, regions.MaxBy(r => r.Population)!.Id] : scenario.CapitalRegions,
            Countries = countries.Replace(parent, remaining).Add(child),
            Pensions = pensions,
            Banking = banking,
            EnergyOrigins = origins,
            Successions = scenario.Successions.Add(state),
            Security = scenario.Security is { } rules ? ForcePartition.From(parent, state, rules).Divide(rules, state) : null
        };
    }
}
