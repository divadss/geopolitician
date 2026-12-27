using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct RegionalClaim(string Region, string Authority, double Control, LocalRule Rule,
    double Recognition = 0, bool Fighting = true);

// Winners of armed contests may administer particular regions without
// annexing them. Each local tax base is assigned at most once.
internal static class RegionalAuthority
{
    internal static LocalGovernment? Find(RegimeState? g, string region) =>
        g == null || g.Districts.IsDefaultOrEmpty ? null : Find(g.Districts, region);

    private static LocalGovernment? Find(ImmutableArray<LocalGovernment> districts, string region)
    {
        var lo = 0;
        var hi = districts.Length - 1;
        while (lo <= hi)
        {
            var at = lo + ((hi - lo) >> 1);
            var comparison = string.CompareOrdinal(region, districts[at].Region);
            if (comparison == 0) return districts[at];
            if (comparison < 0) hi = at - 1;
            else lo = at + 1;
        }
        return null;
    }

    // A conference requires a majority of populated districts and a
    // majority of their combined electorate. Local rivals and foreign
    // administrations cannot sign on behalf of an absent civilian council.
    internal static CouncilAgreement? Reassemble(CountryState country, RegimeState government,
        ImmutableArray<LocalGovernment> districts, Func<string, double> draw)
    {
        if (districts.IsDefaultOrEmpty || country.Politics is not { } life) return null;
        long eligible = 0, represented = 0;
        var regions = 0;
        var approving = 0;
        foreach (var region in life.Regions)
        {
            if (region.Eligible <= 0) continue;
            regions++;
            eligible += region.Eligible;
            if (Find(districts, region.Id) is not { Rule: LocalRule.Council, Control: > .5 } council ||
                100 * council.Capacity < CivilSettlement.Capacity) continue;
            var support = region.LocalSupport ?? country.GovernmentSupport;
            var consent = .30 * support + .25 * region.Authority + 20 * council.Capacity +
                .15 * life.Power.Legitimacy + .10 * government.Organization;
            if (draw("local assent/" + region.Id) * 100 >= consent) continue;
            approving++;
            represented += (long)Math.Round(region.Eligible * council.Control);
        }
        return regions == 0 ? null : new(regions, approving, eligible, represented);
    }

    internal static double Operations(LocalGovernment local)
    {
        var service = .65 + .35 * local.Capacity;
        var contest = local.Rule == LocalRule.Council ? 0 : .18 * (1 - Math.Abs(2 * local.Control - 1));
        return Math.Clamp((1 - local.Control) + local.Control * service - contest, .55, 1);
    }

    // Political pressure from an insurrection follows the population exposed
    // to it. Several armed groups in one district affect the same residents.
    // Unmapped national crises keep the original nationwide scope.
    internal static double RebellionExposure(ImmutableArray<Constituency> regions, PoliticalSignals signals)
    {
        if (!signals.Rebellion) return 0;
        if (regions.IsDefaultOrEmpty || signals.Claims.IsDefaultOrEmpty) return 1;
        var affected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var claim in signals.Claims)
            if (claim.Rule == LocalRule.Rival && claim.Fighting) affected.Add(claim.Region);
        double total = 0, threatened = 0;
        foreach (var region in regions)
        {
            var weight = Math.Max(1d, region.Eligible);
            total += weight;
            if (affected.Contains(region.Id)) threatened += weight;
        }
        return threatened / total;
    }

    internal static ImmutableArray<LocalGovernment> Allocate(CountryState country, RegimeState order,
        PoliticalSignals signals, DateOnly date)
    {
        var fragmented = order.Authority == RegimeState.Collapse;
        var conflict = signals.Conflict is { ResolvedOn: null } active ? active : null;
        var mapped = !signals.Claims.IsDefaultOrEmpty;
        if (!fragmented && !mapped && conflict == null) return [];
        var regions = country.Politics!.Regions;
        if (regions.IsDefaultOrEmpty) return [];
        var claims = new Dictionary<string, RegionalClaim>(StringComparer.Ordinal);
        void Register(RegionalClaim claim)
        {
            if (claim.Authority == order.GoverningParty || claim.Control < .05 || string.IsNullOrEmpty(claim.Authority)) return;
            if (claims.TryGetValue(claim.Region, out var prior) &&
                (prior.Control > claim.Control || prior.Control == claim.Control &&
                 string.CompareOrdinal(prior.Authority, claim.Authority) <= 0))
                return;
            claims[claim.Region] = claim;
        }
        if (mapped)
            foreach (var claim in signals.Claims)
                Register(claim);
        if (conflict != null)
            foreach (var area in conflict.Regions)
            {
                if (area.Foreign > 0 && !string.IsNullOrWhiteSpace(conflict.Sponsor) &&
                    claims.GetValueOrDefault(area.RegionId).Rule != LocalRule.Foreign)
                    Register(new(area.RegionId, conflict.Sponsor, area.Foreign / 100, LocalRule.Foreign));
                if (area.Opposition > 0)
                    Register(new(area.RegionId, conflict.Opposition, area.Opposition / 100, LocalRule.Rival, 100 - conflict.Recognition));
            }
        var previous = country.Institutions!.Government;
        var receipts = country.Budget?.Local?.Regions;
        var index = receipts is { Length: > 4 } entries ? entries.ToDictionary(r => r.Region, StringComparer.Ordinal) : null;
        var result = ImmutableArray.CreateBuilder<LocalGovernment>();
        foreach (var region in regions)
        {
            if (!claims.TryGetValue(region.Id, out var claim))
            {
                if (!fragmented) continue;
                claim = new(region.Id, "Local council", 1, LocalRule.Council);
            }
            var control = Math.Clamp(claim.Control, 0, 1);
            var former = Find(previous, region.Id);
            var seated = former != null && former.Authority == claim.Authority && former.Rule == claim.Rule;
            var funds = !seated ? null : index != null ? index.GetValueOrDefault(region.Id) :
                receipts?.FirstOrDefault(r => r.Region == region.Id);
            if (funds != null && (funds.Authority != claim.Authority || funds.Rule != claim.Rule)) funds = null;
            var cover = funds is { Services: > 0 } ? Math.Clamp(funds.Retained / funds.Services, 0, 1) : .45;
            var security = claim.Rule == LocalRule.Council ? .55 : Math.Abs(2 * control - 1);
            var target = .30 * cover + .26 * (country.Society?.Administration ?? 50) / 100 +
                .24 * region.Authority / 100 + .20 * security;
            var capacity = seated ? .80 * former!.Capacity + .20 * target : target;
            result.Add(new(region.Id, claim.Rule, claim.Authority, seated ? former!.Since : date,
                control, Math.Clamp(capacity, 0, 1), Math.Clamp(claim.Recognition, 0, 100)));
        }
        result.Sort(static (a, b) => string.CompareOrdinal(a.Region, b.Region));
        return result.DrainToImmutable();
    }

    // These are subaccounts of tax receipts and actual civilian purchases,
    // never extra revenue, off-budget loans or a second demand for services.
    internal static LocalAppropriation Settle(LocalGovernment government, double taxes, double services)
    {
        var baseTax = Math.Max(0, taxes) * government.Control;
        var local = Math.Max(0, services) * government.Control;
        var collected = baseTax * (.35 + .65 * government.Capacity);
        return new(government.Region, government.Rule, government.Authority, baseTax, local, Math.Min(local, collected));
    }

    internal static double Control(ImmutableArray<LocalGovernment> districts,
        ImmutableArray<Constituency> regions, string? authority = null)
    {
        if (districts.IsDefaultOrEmpty) return 0;
        var total = 0d;
        var rival = 0d;
        foreach (var region in regions)
        {
            var weight = Math.Max(1d, region.Eligible);
            total += weight;
            if (Find(districts, region.Id) is { Rule: LocalRule.Rival } district &&
                (authority == null || district.Authority == authority))
                rival += weight * district.Control;
        }
        return Math.Clamp(100 * rival / Math.Max(1, total), 0, 100);
    }
}
