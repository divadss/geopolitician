namespace WorldSim.Core;

public static class EquipmentRoster
{
    public static IReadOnlyList<EquipmentInventoryEntry> ForRegion(IReadOnlyList<EquipmentInventoryEntry> inventory,
        MilitaryCompositionState composition, string regionId)
    {
        var reserved = composition.CarrierAirGroups?.Sum(group => group.Fighters) ?? 0;
        var national = (reserved > 0 ? ShoreInventory(inventory, reserved) : inventory).ToLookup(item => item.Category);
        var personnel = composition.Presence.Where(item => item.Personnel > 0).ToLookup(item => item.Branch);
        var services = composition.Services.ToDictionary(item => item.Plan.Branch, item => item.Plan);
        var result = new List<EquipmentInventoryEntry>();
        foreach (var category in Enum.GetValues<EquipmentCategory>())
        {
            if (category == EquipmentCategory.Artillery && !national.Contains(category)) continue;
            var branch = category switch
            {
                EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Artillery => MilitaryBranch.Land,
                EquipmentCategory.Aircraft => MilitaryBranch.Air,
                _ => MilitaryBranch.Navy
            };
            var regions = personnel[branch].ToArray();
            if (!regions.Any(item => item.RegionId == regionId)) continue;

            var service = services.GetValueOrDefault(branch);
            var entries = national[category].DefaultIfEmpty(new(category, category switch
            {
                EquipmentCategory.Aircraft => service?.Aircraft,
                EquipmentCategory.Submarines => service?.Submarines,
                _ => null
            }, null));
            foreach (var entry in entries)
            {
                if (entry.Groups is { } groups)
                {
                    var local = groups.Select(group =>
                    {
                        var count = RegionalCount(group.Count, regions, service?.Personnel, regionId);
                        return group with
                        {
                            Count = count,
                            ReadyCount = group.ReadyCount is { } ready ? Math.Min(count,
                                RegionalCount(ready, regions, service?.Personnel, regionId)) : null
                        };
                    })
                        .Where(group => group.Count > 0).ToArray();
                    result.Add(entry with { Count = local.Sum(group => group.Count), Groups = local });
                }
                else
                    result.Add(entry with
                    {
                        Count = entry.Count is { } count ?
                        RegionalCount(count, regions, service?.Personnel, regionId) : null
                    });
            }
        }
        return result;
    }

    public static int Fighters(EquipmentInventoryEntry entry) =>
        entry.Groups?.Where(g => g.Type == EquipmentType.Fighters).Sum(g => g.Count)
        ?? (entry.Type == EquipmentType.Fighters ? entry.Count ?? 0 : 0);

    // Reserve the entire ship's complement before apportioning aircraft to land regions.
    // Aircraft in flight remain assigned to their ship.
    private static IEnumerable<EquipmentInventoryEntry> ShoreInventory(IEnumerable<EquipmentInventoryEntry> inventory, int reserved)
    {
        foreach (var entry in inventory)
        {
            var take = Math.Min(reserved, Fighters(entry));
            if (take == 0) { yield return entry; continue; }
            reserved -= take;
            var remaining = take;
            var groups = entry.Groups?.Select(group =>
            {
                if (group.Type != EquipmentType.Fighters) return group;
                var removed = Math.Min(remaining, group.Count);
                remaining -= removed;
                return group with { Count = group.Count - removed };
            }).Where(g => g.Count > 0).ToArray();
            yield return entry with { Count = entry.Count - take, Groups = groups };
        }
    }

    private static int RegionalCount(int count, MilitaryPresence[] regions, int? servicePersonnel, string regionId)
    {
        var personnel = regions.Sum(item => (long)item.Personnel);
        var total = Math.Max(personnel, servicePersonnel ?? 0);
        var shares = regions.GroupBy(item => item.RegionId)
            .Select(group => Share(group.Key, group.Sum(item => (long)item.Personnel))).ToList();
        if (total > personnel) shares.Add(Share(null, total - personnel));

        // Distribute indivisible units by largest remainder, including the unassigned share.
        var remaining = count - shares.Sum(item => item.Units);
        var share = shares.Single(item => item.Region == regionId);
        return share.Units + (shares.OrderByDescending(item => item.Remainder).ThenBy(item => item.Region is null)
            .ThenBy(item => item.Region, StringComparer.Ordinal).Take(remaining).Any(item => item.Region == regionId) ? 1 : 0);

        (string? Region, int Units, long Remainder) Share(string? region, long weight)
        {
            var product = count * weight;
            return (region, (int)(product / total), product % total);
        }
    }

    public static bool UsesFleetRegister(EquipmentCategory category) =>
        category is EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines;

    public static EquipmentCategory? CategoryOf(EquipmentType type) => type switch
    {
        EquipmentType.MainBattleTanks or EquipmentType.LightTanks => EquipmentCategory.Tanks,
        EquipmentType.InfantryFightingVehicles or EquipmentType.ArmoredPersonnelCarriers
            or EquipmentType.ArmoredReconnaissanceVehicles => EquipmentCategory.ArmoredVehicles,
        EquipmentType.TowedArtillery or EquipmentType.SelfPropelledArtillery or EquipmentType.RocketArtillery => EquipmentCategory.Artillery,
        EquipmentType.Bombers or EquipmentType.Fighters or EquipmentType.TransportAircraft or EquipmentType.TrainerAircraft
            or EquipmentType.ReconnaissanceAircraft or EquipmentType.AttackHelicopters
            or EquipmentType.LightTransport or EquipmentType.TacticalTransport or EquipmentType.HeavyTransport
            or EquipmentType.OutsizeTransport or EquipmentType.TankerAircraft or EquipmentType.EarlyWarningAircraft
            or EquipmentType.UtilityAircraft or EquipmentType.SupportHelicopters => EquipmentCategory.Aircraft,
        EquipmentType.SurfaceCombatants or EquipmentType.PatrolAndSupportShips => EquipmentCategory.SurfaceShips,
        EquipmentType.AircraftCarriers => EquipmentCategory.AircraftCarriers,
        EquipmentType.Submarines => EquipmentCategory.Submarines,
        _ => null
    };

    public static IEnumerable<EquipmentInventoryEntry> PurchasesAt(DefenseState? force, DateOnly date, string? regionId = null)
    {
        if (force?.EquipmentPurchases is not { IsEmpty: false } purchases) yield break;
        int Remaining(EquipmentPurchase p) => p.FieldLoss is { } row && row.On <= date
            ? Math.Max(0, p.Quantity - row.Destroyed - row.Abandoned + row.Replaced) : p.Quantity;
        int Available(EquipmentPurchase p) => Math.Max(0, Remaining(p) -
            (p.FieldLoss is { } row && row.On <= date ? row.InRepair : 0));
        var crews = (force.Composition?.Formations ?? []).Where(item => item.EquipmentPurchaseId is not null)
            .ToLookup(item => item.EquipmentPurchaseId);
        foreach (var category in purchases.Where(item => item.Status == ProcurementStatus.Delivered && item.SettledOn <= date &&
            (regionId is null || (crews.Contains(item.Id)
                ? crews[item.Id].Any(crew => crew.RegionId == regionId) : item.RegionId == regionId)))
            .GroupBy(item => CategoryOf(item.Type)!.Value).OrderBy(group => group.Key))
        {
            var groups = category.GroupBy(item => (item.Type, item.TechPower)).OrderBy(group => group.Key.Type)
                .ThenBy(group => group.Key.TechPower).Select(group => new EquipmentTechGroup(group.Key.Type,
                    group.Sum(Remaining), group.Key.TechPower, group.Sum(item => Math.Min(Available(item),
                        crews[item.Id].Sum(crew => crew.Personnel) / item.CrewPerUnit)))).ToArray();
            var entry = new EquipmentInventoryEntry(category.Key, groups.Sum(group => group.Count), null, Groups: groups, Purchased: true);
            yield return DeductLosses(entry, force, date, regionId);
        }
    }

    public static IReadOnlyList<EquipmentInventoryEntry> DetailedAt(SecurityDefinition rules, string countryId, DateOnly date,
        DefenseState? forceState = null)
    {
        var force = rules.Defense.FirstOrDefault(item => item.CountryId == countryId);
        var estimate = rules.EquipmentEstimates?.GetValueOrDefault(countryId);
        if (estimate is { } pending && pending.EffectiveOn > date) estimate = null;
        var entries = At(rules, force, date);
        if (estimate is { } baseline)
        {
            var fleet = NavalAt(rules, countryId, date);
            var services = force?.Composition?.Services ?? [];
            var air = services.FirstOrDefault(item => item.Branch == MilitaryBranch.Air);
            var navy = services.FirstOrDefault(item => item.Branch == MilitaryBranch.Navy);
            var carriers = fleet?.AircraftCarriers ?? baseline.AircraftCarriers;
            var surface = fleet?.SurfaceFleet ?? navy?.SurfaceFleet ?? baseline.SurfaceFleet;
            var counts = new Dictionary<EquipmentCategory, int>
            {
                [EquipmentCategory.Tanks] = baseline.Tanks,
                [EquipmentCategory.ArmoredVehicles] = baseline.ArmoredVehicles,
                [EquipmentCategory.Aircraft] = air?.Aircraft ?? baseline.Aircraft,
                [EquipmentCategory.SurfaceShips] = Math.Max(0, surface - carriers),
                [EquipmentCategory.AircraftCarriers] = fleet?.AircraftCarriers ?? Math.Min(carriers, surface),
                [EquipmentCategory.Submarines] = navy?.Submarines ?? baseline.Submarines,
                [EquipmentCategory.Artillery] = baseline.Artillery
            };
            var documented = entries.ToLookup(item => item.Category);
            entries = counts.SelectMany(pair =>
            {
                var existing = documented[pair.Key].Where(item => item.Count is not null).ToArray();
                if (existing.Length > 0) return existing;
                var rated = documented[pair.Key].FirstOrDefault();
                return [new EquipmentInventoryEntry(pair.Key, pair.Value, rated?.Level,
                    ObservedOn: baseline.EffectiveOn, Evidence: EvidenceStatus.Estimated, LevelSource: rated?.LevelSource)];
            }).ToArray();
        }

        var technology = estimate == null ? (EquipmentTechnology?)null : EquipmentTechnology.Opening(countryId, estimate.TechBaseline);
        var inventory = entries.Select(item => item is { Model: null, Count: > 0 } &&
                (estimate is not null || force?.Equipment is not null)
            ? item with
            {
                Groups = EquipmentBreakdown.Estimate(item with
                { Level = item.Level ?? technology?.Grade(item.Category) }, estimate)
            } : item)
            .Select(item => DeductLosses(item, forceState, date)).ToArray();
        if (forceState?.FieldInventory is { } ledger)
            foreach (var row in ledger.Where(r => r.On <= date))
            {
                foreach (var lot in row.Workshops ?? [])
                    if (lot.Captured > 0 && Enum.TryParse<EquipmentType>(lot.Role, out var type))
                        inventory = [.. inventory, new(row.Category, lot.Captured, lot.Grade,
                            Groups: [new(type, lot.Captured, lot.Grade)])];
                row.Apply(inventory);
            }
        return inventory;
    }

    private static EquipmentInventoryEntry DeductLosses(EquipmentInventoryEntry entry, DefenseState? force, DateOnly date, string? regionId = null)
    {
        if (entry.Category != EquipmentCategory.Aircraft || force?.AircraftLosses is not { IsEmpty: false } losses) return entry;
        var lost = losses.Where(item => item.On <= date && (entry.ObservedOn is null || item.On >= entry.ObservedOn) &&
                entry.Purchased == item.Purchased && string.Equals(entry.Model, item.Model, StringComparison.OrdinalIgnoreCase) &&
                (regionId is null || regionId == item.RegionId))
            .ToLookup(item => (item.Type, item.TechPower));
        if (lost.Count == 0) return entry;
        if (entry.Groups is { } groups)
        {
            // Older saves used the same national grade for all categories. Preserve
            // unmatched losses within their own type after a scenario grade change.
            var carried = lost.Where(row => !entry.Purchased && entry.Model == null &&
                    !groups.Any(g => g.Type == row.Key.Type && g.TechPower == row.Key.TechPower))
                .GroupBy(row => row.Key.Type).ToDictionary(rows => rows.Key, rows => rows.Sum(r => r.Sum(l => l.Count)));
            var remaining = groups.Select(group =>
            {
                var count = Math.Max(0, group.Count - lost[(group.Type, group.TechPower)].Sum(item => item.Count));
                if (carried.TryGetValue(group.Type, out var debt))
                {
                    carried[group.Type] = Math.Max(0, debt - count);
                    count = Math.Max(0, count - debt);
                }
                return group with { Count = count, ReadyCount = group.ReadyCount is { } ready ? Math.Min(count, ready) : null };
            }).Where(group => group.Count != 0).ToArray();
            return entry with { Count = remaining.Sum(group => group.Count), Groups = remaining };
        }
        return entry is { Type: { } type, Level: { } level, Count: { } total }
            ? entry with { Count = Math.Max(0, total - lost[(type, level)].Sum(item => item.Count)) } : entry;
    }

    public static IReadOnlyList<EquipmentInventoryEntry> At(SecurityDefinition rules, DefenseDefinition? force, DateOnly date)
    {
        if (force is null) return [];
        var fleet = NavalAt(rules, force.CountryId, date);
        var entries = (force.Equipment ?? []).ToDictionary(item => item.Category,
            item => new EquipmentInventoryEntry(item.Category, item.Count, item.Level));
        if (fleet is not null)
        {
            FleetEntry(EquipmentCategory.SurfaceShips, fleet.SurfaceFleet - fleet.AircraftCarriers);
            FleetEntry(EquipmentCategory.AircraftCarriers, fleet.AircraftCarriers);
            FleetEntry(EquipmentCategory.Submarines, fleet.Submarines);
        }
        foreach (var category in (rules.EquipmentInventories ?? []).Where(item => item.CountryId == force.CountryId &&
            item.EffectiveOn <= date).GroupBy(item => item.Category))
        {
            var observation = category.MaxBy(item => item.EffectiveOn)!;
            if (UsesFleetRegister(observation.Category))
            {
                if (entries.GetValueOrDefault(category.Key) is { } inventory)
                    entries[category.Key] = inventory with { Level = observation.Level, LevelSource = observation.Source };
                continue;
            }
            entries[category.Key] = new(observation.Category, observation.Count, observation.Level,
                observation.ObservedOn ?? observation.EffectiveOn, observation.Evidence, observation.Source);
        }
        var models = (rules.EquipmentModelInventories ?? [])
            .Where(item => item.CountryId == force.CountryId && item.EffectiveOn <= date)
            .GroupBy(item => item.Category)
            .ToDictionary(group => group.Key, group => group.GroupBy(item => item.Model, StringComparer.OrdinalIgnoreCase)
                .Select(model => model.MaxBy(item => item.EffectiveOn)!).OrderBy(item => item.Model, StringComparer.Ordinal).ToArray());
        var result = new List<EquipmentInventoryEntry>();
        foreach (var category in entries.Keys.Union(models.Keys).Order())
        {
            var aggregate = entries.GetValueOrDefault(category);
            if (!models.TryGetValue(category, out var variants))
            {
                result.Add(aggregate!);
                continue;
            }

            // Preserve a documented total without counting the named models twice.
            var detailedCount = variants.Sum(item => (long)item.Count);
            if (aggregate?.Count is { } total && total > detailedCount)
                result.Add(aggregate with { Count = (int)(total - detailedCount), Level = null, LevelSource = null });
            result.AddRange(variants.Select(item => new EquipmentInventoryEntry(category, item.Count, item.Level,
                item.ObservedOn ?? item.EffectiveOn, item.Evidence, item.Source, item.LevelSource, item.Model, Type: item.Type)));
        }
        return result;

        void FleetEntry(EquipmentCategory category, int? count)
        {
            var basis = entries.GetValueOrDefault(category);
            if (basis is null && count is null) return;
            var source = Uri.TryCreate(fleet.Source, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
                ? fleet.Source : null;
            entries[category] = new(category, count, basis?.Level, fleet.ObservedOn ?? fleet.EffectiveOn, fleet.Evidence, source);
        }
    }

    private static NavalInventory? NavalAt(SecurityDefinition rules, string countryId, DateOnly date) =>
        (rules.NavalInventories ?? []).Where(item => item.CountryId == countryId && item.EffectiveOn <= date)
            .MaxBy(item => item.EffectiveOn);
}
