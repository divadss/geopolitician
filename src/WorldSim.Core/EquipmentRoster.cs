using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace WorldSim.Core;

public static class EquipmentRoster
{
    public static IReadOnlyList<EquipmentInventoryEntry> ForRegion(IReadOnlyList<EquipmentInventoryEntry> inventory,
        MilitaryCompositionState composition, string regionId, EquipmentCategory? only = null) =>
        ByRegion(inventory, composition, only)(regionId);

    // One apportionment per branch and distinct count. Share it across bases
    // of this composition, including the unassigned share and deck reservation.
    internal static Func<string, IReadOnlyList<EquipmentInventoryEntry>> ByRegion(
        IReadOnlyList<EquipmentInventoryEntry> inventory, MilitaryCompositionState composition, EquipmentCategory? only)
    {
        var reserved = composition.CarrierAirGroups?.Sum(group => group.Fighters) ?? 0;
        var source = reserved > 0 ? ShoreInventory(inventory, reserved) : inventory;
        if (only is { } selected) source = source.Where(item => item.Category == selected);
        var national = source.ToLookup(item => item.Category);
        var services = composition.Services.ToDictionary(item => item.Plan.Branch, item => item.Plan);
        var filter = only == null ? (MilitaryBranch?)null : Branch(only.Value);
        var personnel = composition.Presence.Where(item => item.Personnel > 0 && (filter == null || item.Branch == filter))
            .GroupBy(item => item.Branch).ToDictionary(g => g.Key, g => new RegionalShares(g, services.GetValueOrDefault(g.Key)?.Personnel));
        EquipmentCategory[] categories = only is { } one ? [one] : Enum.GetValues<EquipmentCategory>();
        return Region;

        static MilitaryBranch Branch(EquipmentCategory category) => category switch
        {
            EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Artillery => MilitaryBranch.Land,
            EquipmentCategory.Aircraft => MilitaryBranch.Air,
            _ => MilitaryBranch.Navy
        };

        IReadOnlyList<EquipmentInventoryEntry> Region(string regionId)
        {
            var result = new List<EquipmentInventoryEntry>();
            foreach (var category in categories)
            {
                if (category == EquipmentCategory.Artillery && !national.Contains(category)) continue;
                var branch = Branch(category);
                if (!personnel.TryGetValue(branch, out var regions) || !regions.Index.TryGetValue(regionId, out var index)) continue;

                var service = services.GetValueOrDefault(branch);
                int RegionalCount(int count) => regions.Apportion(count)[index];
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
                            var count = RegionalCount(group.Count);
                            return group with
                            {
                                Count = count,
                                ReadyCount = group.ReadyCount is { } ready
                                    ? regions.Ready(group.Count, ready)[index] : null
                            };
                        })
                            .Where(group => group.Count > 0).ToArray();
                        result.Add(entry with { Count = local.Sum(group => group.Count), Groups = local });
                    }
                    else
                        result.Add(entry with
                        {
                            Count = entry.Count is { } count ?
                            RegionalCount(count) : null
                        });
                }
            }
            return result;
        }
    }

    public static int Fighters(EquipmentInventoryEntry entry) =>
        entry.Groups?.Where(g => g.Type == EquipmentType.Fighters).Sum(g => g.Count)
        ?? (entry.Type == EquipmentType.Fighters ? entry.Count ?? 0 : 0);

    // A named model with a known type and grade does not need an estimated breakdown.
    internal static IReadOnlyList<EquipmentTechGroup> AircraftGroups(EquipmentInventoryEntry entry) =>
        entry.Groups ?? (entry is { Category: EquipmentCategory.Aircraft, Type: { } type, Level: { } level, Count: > 0 }
            ? [new(type, entry.Count.Value, level)] : []);

    internal static int Serviceable(EquipmentTechGroup group) =>
        Math.Clamp(group.ReadyCount ?? group.Count, 0, group.Count);

    internal static int ReadyFighters(EquipmentInventoryEntry entry)
    {
        if (entry.Category != EquipmentCategory.Aircraft) return 0;
        var groups = AircraftGroups(entry);
        var count = 0;
        for (int i = 0; i < groups.Count; i++)
            if (groups[i].Type == EquipmentType.Fighters) count += Serviceable(groups[i]);
        return count;
    }

    // Reserve the entire ship's complement before apportioning aircraft to land regions.
    // Aircraft in flight remain assigned to their ship.
    private static IEnumerable<EquipmentInventoryEntry> ShoreInventory(IEnumerable<EquipmentInventoryEntry> inventory, int reserved)
    {
        foreach (var entry in inventory)
        {
            var take = reserved > 0 ? Math.Min(reserved, ReadyFighters(entry)) : 0;
            if (take == 0) { yield return entry; continue; }
            reserved -= take;
            var remaining = take;
            var groups = entry.Groups?.Select(group =>
            {
                if (group.Type != EquipmentType.Fighters) return group;
                var removed = Math.Min(remaining, Serviceable(group));
                remaining -= removed;
                return group with { Count = group.Count - removed, ReadyCount = group.ReadyCount - removed };
            }).Where(g => g.Count > 0).ToArray();
            yield return entry with { Count = entry.Count - take, Groups = groups };
        }
    }

    // Merge detachments and rank regional ids only once per service.
    // The unassigned share comes last on equal remainders.
    private sealed class RegionalShares
    {
        internal readonly Dictionary<string, int> Index;
        private readonly long[] weights;
        private readonly long total;
        private readonly Dictionary<int, int[]> amounts = [];
        private Dictionary<(int Count, int Ready), int[]>? readiness;

        internal RegionalShares(IEnumerable<MilitaryPresence> regions, int? servicePersonnel)
        {
            var personnel = 0L;
            var stations = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var item in regions)
            {
                stations[item.RegionId] = stations.GetValueOrDefault(item.RegionId) + item.Personnel;
                personnel += item.Personnel;
            }
            total = Math.Max(personnel, servicePersonnel ?? 0);
            var ids = stations.Keys.ToArray();
            Array.Sort(ids, StringComparer.Ordinal);
            Index = new(ids.Length, StringComparer.Ordinal);
            weights = new long[ids.Length + (total > personnel ? 1 : 0)];
            for (int i = 0; i < ids.Length; i++)
            {
                Index.Add(ids[i], i);
                weights[i] = stations[ids[i]];
            }
            if (total > personnel) weights[^1] = total - personnel;
        }

        internal int[] Apportion(int count)
        {
            if (amounts.TryGetValue(count, out var values)) return values;
            values = new int[weights.Length];
            Span<(long Priority, int Region)> ranking = weights.Length <= 128
                ? stackalloc (long, int)[weights.Length] : new (long, int)[weights.Length];
            var remaining = count;
            for (int i = 0; i < weights.Length; i++)
            {
                var product = count * weights[i];
                values[i] = (int)(product / total);
                remaining -= values[i];
                ranking[i] = (-(product % total), i);
            }
            if (remaining > 0)
            {
                ranking.Sort();
                for (int i = 0; i < remaining; i++) values[ranking[i].Region]++;
            }
            return amounts[count] = values;
        }

        internal int[] Ready(int count, int ready)
        {
            if (ready >= count || ready <= 0) return Apportion(ready <= 0 ? 0 : count);
            readiness ??= [];
            if (readiness.TryGetValue((count, ready), out var values)) return values;
            var stock = Apportion(count);
            values = Apportion(ready);
            // Largest remainders can give a region more ready units than it
            // has equipment. Move just that excess to the largest deficits.
            int surplus = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] <= stock[i]) continue;
                if (surplus == 0) values = (int[])values.Clone();
                surplus += values[i] - stock[i];
                values[i] = stock[i];
            }
            if (surplus > 0) Redistribute(values, stock, ready, surplus);
            return readiness[(count, ready)] = values;
        }

        private void Redistribute(int[] values, int[] stock, int ready, int surplus)
        {
            Span<(long Priority, int Region)> ranking = weights.Length <= 128
                ? stackalloc (long, int)[weights.Length] : new (long, int)[weights.Length];
            while (surplus > 0)
            {
                int n = 0;
                for (int i = 0; i < stock.Length; i++)
                    if (values[i] < stock[i])
                        ranking[n++] = (values[i] * total - ready * weights[i], i);
                ranking[..n].Sort();
                for (int i = 0; i < n && surplus > 0; i++, surplus--) values[ranking[i].Region]++;
            }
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

    // The scenario inventory changes only on register dates. The cache keeps
    // one interval per country and retires with its definition. A force ledger,
    // captured equipment, purchases and losses are never part of this snapshot.
    private static readonly ConditionalWeakTable<SecurityDefinition, Register> Registers = new();

    private sealed class Register
    {
        private readonly Dictionary<string, History> countries = new(StringComparer.Ordinal);

        internal Register(SecurityDefinition rules)
        {
            var dates = (rules.NavalInventories ?? []).Select(x => (x.CountryId, x.EffectiveOn))
                .Concat((rules.EquipmentInventories ?? []).Select(x => (x.CountryId, x.EffectiveOn)))
                .Concat((rules.EquipmentModelInventories ?? []).Select(x => (x.CountryId, x.EffectiveOn)))
                .ToLookup(x => x.CountryId, x => x.EffectiveOn);
            foreach (var id in rules.Defense.Select(d => d.CountryId).Concat(dates.Select(g => g.Key))
                .Concat(rules.EquipmentEstimates?.Keys ?? []).Distinct())
                countries.Add(id, new(dates[id].Distinct().Order().ToArray()));
        }

        internal EquipmentInventoryEntry[] Read(SecurityDefinition rules, string id, DateOnly date)
        {
            if (!countries.TryGetValue(id, out var history)) return Opening(rules, id, date);
            var estimate = rules.EquipmentEstimates?.GetValueOrDefault(id);
            if (estimate?.EffectiveOn > date) estimate = null;
            var index = Array.BinarySearch(history.Dates, date);
            int interval = index >= 0 ? index + 1 : ~index;
            lock (history)
            {
                if (history.Inventory == null || history.Interval != interval || !ReferenceEquals(history.Estimate, estimate))
                {
                    history.Inventory = Opening(rules, id, date);
                    history.Interval = interval;
                    history.Estimate = estimate;
                }
                return history.Inventory;
            }
        }

        private sealed class History(DateOnly[] dates)
        {
            internal readonly DateOnly[] Dates = dates;
            internal EquipmentEstimate? Estimate;
            internal int Interval;
            internal EquipmentInventoryEntry[]? Inventory;
        }
    }

    public static IReadOnlyList<EquipmentInventoryEntry> DetailedAt(SecurityDefinition rules, string countryId, DateOnly date,
        DefenseState? forceState = null)
    {
        var opening = Registers.GetValue(rules, static definition => new(definition)).Read(rules, countryId, date);
        var inventory = forceState?.Armaments is { Changes.IsEmpty: false } factory && factory.On <= date
            ? factory.Apply(opening) : (EquipmentInventoryEntry[])opening.Clone();
        if (forceState?.AircraftLosses is { IsEmpty: false })
            for (int i = 0; i < inventory.Length; i++)
                inventory[i] = DeductLosses(inventory[i], forceState, date);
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

    private static EquipmentInventoryEntry[] Opening(SecurityDefinition rules, string countryId, DateOnly date)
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
        return entries.Select(item => item is { Model: null, Count: > 0 } &&
                (estimate is not null || force?.Equipment is not null)
            ? item with
            {
                Groups = EquipmentBreakdown.Estimate(item with
                { Level = item.Level ?? technology?.Grade(item.Category) }, estimate).ToImmutableArray()
            } : item).ToArray();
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
