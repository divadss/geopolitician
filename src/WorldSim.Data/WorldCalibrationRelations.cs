using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

public static class OpeningOrganizationTies
{
    public const int Limit = 38;

    private static readonly Dictionary<string, int> OrganizationWeights = new(StringComparer.Ordinal)
    {
        ["NATO"] = 26,
        ["EU"] = 24,
        ["GCC"] = 19,
        ["ASEAN"] = 17,
        ["MERCOSUR"] = 17,
        ["EFTA"] = 14,
        ["OAS"] = 5,
        ["OAU"] = 4,
        ["OPEC"] = 3,
        ["OSCE"] = 2
    };

    public static int Weight(string id) => OrganizationWeights.GetValueOrDefault(id);

    public static IEnumerable<string> Participants(HistoricalOrganization organization, DateOnly start) =>
        Weight(organization.Id) == 0 || organization.EffectiveSince > start ? [] :
        organization.Members.Where(country =>
            (organization.MemberSince?.GetValueOrDefault(country) ?? organization.EffectiveSince) <= start &&
            (organization.Restrictions?.GetValueOrDefault(country) is not { } restriction || restriction.Since > start));
}

internal sealed partial class WorldCalibration
{
    private Dictionary<string, ImmutableArray<BilateralRelationship>> Relationships(SecurityDefinition security)
    {
        var affiliations = (_world.History?.Organizations ?? []).SelectMany(item => OpeningOrganizationTies.Participants(item, _world.Start)
            .Select(id => (Country: id, Organization: item.Id))).ToLookup(item => item.Country, item => item.Organization, StringComparer.Ordinal);
        var contacts = (security.FormationNetwork?.Links ?? []).Where(item => !item.SeaCrossing &&
            _owners.ContainsKey(item.From) && _owners.ContainsKey(item.To))
            .SelectMany(item => new[] { (_owners[item.From].Id, _owners[item.To].Id), (_owners[item.To].Id, _owners[item.From].Id) })
            .ToHashSet();
        var guarantees = (security.Guarantees ?? []).Where(item => item.Since <= _world.Start &&
            (item.Until is null || item.Until > _world.Start)).ToLookup(item => (item.Provider, item.Recipient));
        var assurances = (_world.History?.Assurances ?? []).Where(item => item.Since <= _world.Start)
            .SelectMany(item => item.Providers.SelectMany(provider => item.Recipients.Select(recipient => (provider, recipient))))
            .ToHashSet();
        var exchanges = _world.EnergyLinks.Where(item => _owners.ContainsKey(item.FromRegionId) && _owners.ContainsKey(item.ToRegionId))
            .SelectMany(item => new[] { (_owners[item.FromRegionId].Id, _owners[item.ToRegionId].Id),
                (_owners[item.ToRegionId].Id, _owners[item.FromRegionId].Id) }).ToHashSet();
        var institutions = _nations.ToDictionary(item => item.Id, item => InstitutionProfiles.Opening(item.Country).Practice.Axes, StringComparer.Ordinal);
        var authored = security.Disputes.Where(item => !item.Modeled && item.SideA != item.SideB).SelectMany(item => new[]
        {
            (From: item.SideA, To: item.SideB, Score: item.AttitudeA, Other: item.AttitudeB),
            (From: item.SideB, To: item.SideA, Score: item.AttitudeB, Other: item.AttitudeA)
        }).ToLookup(item => (item.From, item.To));

        return _nations.ToDictionary(nation => nation.Id, nation => _nations.Where(partner => partner.Id != nation.Id)
            .Select(partner =>
            {
                if (authored[(nation.Id, partner.Id)].FirstOrDefault() is { From: not null } opening)
                    return new BilateralRelationship(partner.Id, opening.Score, opening.Other);
                var axis = institutions[nation.Id];
                var other = institutions[partner.Id];
                var distance = Distance(nation.Hub, partner.Hub);
                var affinity = 8 - (Math.Abs(axis.Competition - other.Competition) +
                    Math.Abs(axis.MarketCoordination - other.MarketCoordination)) * 0.09;
                var ties = Math.Min(OpeningOrganizationTies.Limit, affiliations[nation.Id].Intersect(affiliations[partner.Id], StringComparer.Ordinal)
                    .Sum(OpeningOrganizationTies.Weight));
                var shared = 2 + affinity + 8 * Math.Exp(-distance / 2_500) + ties +
                    (contacts.Contains((nation.Id, partner.Id)) ? 5 : 0) + (exchanges.Contains((nation.Id, partner.Id)) ? 4 : 0);
                return new BilateralRelationship(partner.Id, Direction(nation, partner, shared), Direction(partner, nation, shared));
            }).ToImmutableArray(), StringComparer.Ordinal);

        double Direction(Nation from, Nation to, double shared)
        {
            if (_openingDiplomacy.Score(from.Id, to.Id) is { } anchor) return anchor;
            var pair = (from.Id, to.Id);
            var reverse = (to.Id, from.Id);
            var diplomaticPresence = 3 * _openingDiplomacy.PostLevel(from.Id, to.Id) + _openingDiplomacy.PostLevel(to.Id, from.Id);
            var guaranteesFrom = guarantees[pair].Select(item => item.Credibility).DefaultIfEmpty().Max();
            var guaranteesTo = guarantees[reverse].Select(item => item.Credibility).DefaultIfEmpty().Max();
            var securityCooperation = Math.Max(assurances.Contains(pair) ? 12 : 0, guaranteesFrom * 14) +
                Math.Max(assurances.Contains(reverse) ? 16 : 0, guaranteesTo * 18);
            return Math.Clamp(Math.Round(shared + diplomaticPresence + securityCooperation + 5 * (to.Prosperity - from.Prosperity)), -100, 100);
        }
    }
}
