using WorldSim.Core;

namespace WorldSim.Data;

internal static class InstitutionalData
{
    public static void Validate(Scenario scenario)
    {
        var countries = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        foreach (var country in scenario.Countries)
        {
            if (country.Institutions is { } profile && (!Text(profile.Form) || !Text(profile.Succession) ||
                !Text(profile.Legislature) || !Text(profile.Executive) || !Unit(profile.Capacity) ||
                !Rules(profile.Laws) || !Rules(profile.Practice) || !Preferences(profile.Preferences)) ||
                country.Regions.Any(region => region.Preferences is { } preferences && !Preferences(preferences)))
                throw new InvalidDataException($"Invalid institutional profile for {country.Id}.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var dates = new HashSet<(string Country, DateOnly Vote)>();
        foreach (var reform in scenario.InstitutionalReforms ?? [])
        {
            if (!Text(reform.Id) || !ids.Add(reform.Id) || !countries.TryGetValue(reform.CountryId, out var country) ||
                !dates.Add((reform.CountryId, reform.VoteOn)) || reform.VoteOn <= scenario.Start ||
                reform.EffectiveOn < reform.VoteOn || reform.EffectiveOn.Year >= 9999 || reform.TransitionMonths is < 1 or > 120 ||
                !Index(reform.RequiredSupport) || !Unit(reform.MinimumCapacity) || !double.IsFinite(reform.RequiredFunding) ||
                reform.RequiredFunding < 0 || (reform.VetoOverrideShare is { } share &&
                    (share is <= 0.5 or > 1 || country.ExecutiveElectionLaw is null || reform.SupportingParties is null)) ||
                (reform.Target is null
                    ? reform.Decentralization is not { } devolution || !Index(devolution)
                    : reform.Decentralization.HasValue || !Rules(reform.Target)) ||
                (reform.SupportingParties is { } parties && (parties.Count == 0 || parties.Distinct(StringComparer.Ordinal).Count() != parties.Count ||
                    country.Assembly is not { } chamber || parties.Any(id => !Text(id) || !chamber.Parties.ContainsKey(id)))))
                throw new InvalidDataException($"Invalid institutional reform {reform.Id}.");
        }
    }

    private static bool Rules(InstitutionRules? rules)
    {
        if (rules is not { Axes: { Economic: { } economy } axes, Ownership: { } ownership, Financing: { } financing } ||
            !Index(rules.ProviderChoice) || !Shares(ownership.Industry) || !Shares(ownership.Services) ||
            Math.Abs(financing.Total - 1) > 1e-8 ||
            !new[] { financing.Tax, financing.Fees, financing.Voluntary, financing.Common }.All(Unit) ||
            !new[] { axes.Competition, axes.ExecutiveChecks, axes.CivilLiberties, axes.SocialProgress, axes.Decentralization,
                axes.DirectParticipation, axes.Secularity, axes.MarketCoordination, axes.Redistribution, axes.CivilianControl,
                axes.InternationalOpenness, economy.BusinessEntry, economy.Contracts, economy.Trade, economy.PropertyRights,
                economy.Choice }.All(Index)) return false;
        return rules.Authority switch
        {
            InstitutionRules.State => true,
            InstitutionRules.Community => financing.Tax == 0 && financing.Fees == 0 && financing.Common >= 0.6 &&
                rules.Ownership.Industry.Common >= 0.6 && rules.Ownership.Services.Common >= 0.6 &&
                axes.DirectParticipation >= 60 && axes.Decentralization >= 60,
            InstitutionRules.Contract => financing.Tax == 0 && financing.Fees + financing.Voluntary >= 0.6 &&
                rules.Ownership.Industry.Private >= 0.6 && rules.Ownership.Services.Private >= 0.6 && rules.ProviderChoice >= 60,
            _ => false,
        };
    }

    private static bool Shares(OwnershipShares shares) => new[] { shares.Private, shares.Public, shares.Cooperative, shares.Common }.All(Unit)
        && Math.Abs(shares.Total - 1) <= 1e-8;

    private static bool Preferences(PoliticalPreferences preferences) => new[]
    {
        preferences.EconomicFreedom, preferences.FamilyChoices, preferences.GenderRoles, preferences.PersonalChoices,
        preferences.SocialChange, preferences.Disagreement,
    }.All(Index);

    private static bool Text(string? text) => !string.IsNullOrWhiteSpace(text);
    private static bool Index(double value) => value is >= 0 and <= 100;
    private static bool Unit(double value) => value is >= 0 and <= 1;
}
