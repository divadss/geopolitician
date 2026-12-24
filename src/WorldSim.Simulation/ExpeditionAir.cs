using WorldSim.Core;

namespace WorldSim.Simulation;

// A local fighter sweep uses the same rotation pool as raids and interception.
// Aircraft and crews must be available together at a base within combat radius.
internal sealed record ExpeditionAir(string Region, int Sorties, double Quality, AircraftLoss[] Aircraft)
{
    internal static ExpeditionAir? Prepare(SecurityDefinition rules, FormationRoutes? routes,
        DefenseState force, DateOnly date, string? target)
    {
        if (routes == null || target == null || force.Composition == null || force.Governance?.CanContinue == false ||
            StrikeOperations.Stock(force, date).Sorties < 1) return null;
        Func<string, IReadOnlyList<EquipmentInventoryEntry>>? roster = null;
        ExpeditionAir? best = null;
        var radius = AirCapabilities.Range(StrikePlatform.Fighter, 100, false);
        foreach (var site in ArmyFormations.For(force.Composition).Where(g => g.Branch == MilitaryBranch.Air &&
            g.Personnel > 0 && g.Movement == null && g.Mission == null && !(g.RestUntil > date) &&
            !(g.DispersedUntil > date)).GroupBy(g => g.RegionId))
        {
            var km = routes.Distance(site.Key, target);
            if (km > radius || !routes.CanStation(MilitaryBranch.Air, site.Key)) continue;
            roster ??= EquipmentRoster.ByRegion(EquipmentRoster.DetailedAt(rules, force.CountryId, date, force),
                force.Composition, EquipmentCategory.Aircraft);
            var ready = roster(site.Key)
                .Concat(EquipmentRoster.PurchasesAt(force, date, site.Key))
                .Where(e => e.Category == EquipmentCategory.Aircraft)
                .SelectMany(e => (e.Groups ?? (e.Type == EquipmentType.Fighters && e.Level.HasValue ?
                    new EquipmentTechGroup[] { new(EquipmentType.Fighters, e.Count ?? 0, e.Level.Value) } : []))
                    .Where(g => g.Type == EquipmentType.Fighters && (g.ReadyCount ?? g.Count) > 0 &&
                        AirCapabilities.Range(StrikePlatform.Fighter, g.TechPower, false) >= km)
                    .Select(g => new AircraftLoss(date, site.Key, g.Type, g.TechPower, e.Model, e.Purchased, g.ReadyCount ?? g.Count)))
                .OrderByDescending(a => a.TechPower).ToArray();
            var sorties = StrikeOperations.Capacity(force, site.Key, date, .65,
                Math.Min(site.Sum(g => g.Personnel) / 2, ready.Sum(g => g.Count)));
            if (sorties == 0) continue;
            var remaining = sorties;
            double power = 0;
            for (var i = 0; i < ready.Length; i++)
            {
                var count = Math.Min(remaining, ready[i].Count);
                ready[i] = ready[i] with { Count = count };
                power += count * (.3 + .007 * ready[i].TechPower) * (.4 + .006 * force.Readiness);
                remaining -= count;
            }
            if (best == null || power > best.Quality * best.Sorties)
                best = new(site.Key, sorties, power / sorties, ready);
        }
        return best;
    }

    internal int Losses(int friendly, int opposing, double enemyQuality, double tempo, double draw)
    {
        if (friendly <= 0 || opposing <= 0) return 0;
        var exposure = Sorties * Math.Min(1d, (double)opposing / friendly);
        var risk = .012 * tempo * Math.Clamp(enemyQuality / Quality, .25, 3);
        return Math.Min(Sorties, (int)Math.Floor(exposure * risk + draw));
    }
}
