using System.Collections.Immutable;

namespace WorldSim.Core;

// Split a stock once, always give the predecessor the exact remainder.
public readonly record struct ForcePartition(double Share, double Fleet)
{
    public int Part(int count, bool child, bool naval = false)
    {
        int n = (int)Math.Round(count * (naval ? Fleet : Share));
        return child ? n : count - n;
    }

    public ServiceDefinition Plan(ServiceDefinition s, bool child) => s with
    {
        Personnel = Part(s.Personnel ?? 0, child, s.Branch == MilitaryBranch.Navy),
        Reserves = Part(s.Reserves ?? 0, child),
        Infantry = s.Infantry is int infantry ? Part(infantry, child) : null,
        SurfaceFleet = s.SurfaceFleet is int fleet ? Part(fleet, child, true) : null,
        Submarines = s.Submarines is int subs ? Part(subs, child, true) : null,
        SubmarinePersonnel = s.SubmarinePersonnel is int crew ? Part(crew, child, true) : null,
        Aircraft = s.Aircraft is int aircraft ? Part(aircraft, child) : null
    };

    public static ForcePartition From(CountryDefinition parent, Independence state, SecurityDefinition rules)
    {
        var ids = state.Regions.ToHashSet();
        var share = parent.Regions.Where(r => ids.Contains(r.Id)).Sum(r => (double)r.Population) /
            Math.Max(1, parent.Regions.Sum(r => (double)r.Population));
        var ports = rules.FormationNetwork?.Ports ?? [];
        var bases = parent.Regions.Where(r => ports.Contains(r.Id)).ToArray();
        return new(share, (double)bases.Count(r => ids.Contains(r.Id)) / Math.Max(1, bases.Length));
    }

    public SecurityDefinition Divide(SecurityDefinition rules, Independence state)
    {
        var original = rules.Defense.FirstOrDefault(d => d.CountryId == state.Parent);
        if (original == null) return rules;
        var split = this;
        DefenseDefinition Portion(bool child)
        {
            var id = child ? state.Id : state.Parent;
            var plans = original.Composition?.Services.Select(s => split.Plan(s, child)).ToImmutableArray();
            var roster = original.Composition is { } m ? m with
            {
                Services = plans!.Value,
                Presence = [.. m.Presence.Where(p => state.Regions.Contains(p.RegionId) == child)],
                Transfers = null,
                NationalExpenditure = null
            } : null;
            var equipment = original.Equipment?.Select(e => e with
            {
                Count = e.Count is int count ? split.Part(count, child,
                    e.Category is EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines) : null
            }).ToImmutableArray();
            return original with
            {
                CountryId = id,
                Composition = roster,
                Equipment = equipment,
                ActivePersonnel = plans?.Sum(s => s.Personnel) ?? split.Part(original.ActivePersonnel ?? 0, child),
                Reserves = split.Part(original.Reserves ?? 0, child),
                BranchAssignments = null,
                BudgetRevisions = null
            };
        }
        var estimates = rules.EquipmentEstimates?.ToDictionary();
        if (estimates?.GetValueOrDefault(state.Parent) is { } e)
        {
            var childMix = e.Airframes?.Portion(split.Part(e.Aircraft, true), true);
            var parentMix = e.Airframes?.Portion(split.Part(e.Aircraft, true), false);
            AircraftMix? Airframes(bool child) => child ? childMix : parentMix;
            var warships = split.Part(e.Warships, true, true);
            var surface = split.Part(e.SurfaceFleet, true, true);
            var decks = split.Part(e.AircraftCarriers, true, true);
            EquipmentEstimate Equipment(bool child) => e with
            {
                Tanks = split.Part(e.Tanks, child),
                ArmoredVehicles = split.Part(e.ArmoredVehicles, child),
                Artillery = split.Part(e.Artillery, child),
                Ground = e.Ground?.Portion(split.Part(e.Tanks, true), split.Part(e.ArmoredVehicles, true),
                    split.Part(e.Artillery, true), !child),
                Fleet = e.Fleet?.Portion(e, warships, surface, decks, split.Part(e.Submarines, true, true), !child),
                Airframes = Airframes(child),
                CombatAircraft = Airframes(child) is { } air ? air.Count(EquipmentType.Fighters) + air.Count(EquipmentType.Bombers) :
                    split.Part(e.CombatAircraft, child),
                AttackHelicopters = Airframes(child)?.Count(EquipmentType.AttackHelicopters) ?? split.Part(e.AttackHelicopters, child),
                Aircraft = split.Part(e.Aircraft, child),
                Warships = split.Part(e.Warships, child, true),
                SurfaceFleet = split.Part(e.SurfaceFleet, child, true),
                Submarines = split.Part(e.Submarines, child, true),
                AircraftCarriers = split.Part(e.AircraftCarriers, child, true)
            };
            estimates[state.Parent] = Equipment(false);
            estimates[state.Id] = Equipment(true);
        }
        static bool Ship(EquipmentCategory category) => category is EquipmentCategory.SurfaceShips
            or EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines;
        ImmutableArray<T>? Inventory<T>(ImmutableArray<T>? rows, Func<T, string> owner, Func<T, bool, string, T> divide)
        {
            if (rows is not { } items || !items.Any(r => owner(r) == state.Parent)) return rows;
            var result = ImmutableArray.CreateBuilder<T>();
            foreach (var item in items)
            {
                if (owner(item) != state.Parent) result.Add(item);
                else
                {
                    result.Add(divide(item, false, state.Parent));
                    result.Add(divide(item, true, state.Id));
                }
            }
            return result.ToImmutable();
        }
        return rules with
        {
            Defense = rules.Defense.Replace(original, Portion(false)).Add(Portion(true)),
            EquipmentEstimates = estimates,
            EquipmentInventories = Inventory(rules.EquipmentInventories, r => r.CountryId,
                (r, child, id) => r with { CountryId = id, Count = r.Count is int count ? split.Part(count, child, Ship(r.Category)) : null }),
            EquipmentModelInventories = Inventory(rules.EquipmentModelInventories, r => r.CountryId,
                (r, child, id) => r with { CountryId = id, Count = split.Part(r.Count, child, Ship(r.Category)) }),
            NavalInventories = Inventory(rules.NavalInventories, r => r.CountryId, (r, child, id) => r with
            {
                CountryId = id,
                SurfaceFleet = r.SurfaceFleet is int fleet ? split.Part(fleet, child, true) : null,
                Submarines = r.Submarines is int subs ? split.Part(subs, child, true) : null,
                AircraftCarriers = r.AircraftCarriers is int carriers ? split.Part(carriers, child, true) : null
            })
        };
    }
}
