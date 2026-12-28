using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Keep historical rosters intact. Regional economic treaties have a separate living membership.
    internal ImmutableArray<EconomicBloc> ReviewBlocs(WorldState previous, WorldState world, ImmutableArray<WorldEvent>.Builder events)
    {
        var delegated = previous.Europe != world.Europe && world.Europe?.Countries.Any(p =>
            p.Value.Member != (previous.Europe?.Countries.GetValueOrDefault(p.Key)?.Member ?? false)) == true;
        if (!delegated && previous.Blocs is { } current && world.Date.Month != 1 &&
            (world.Date.Month is not (4 or 7 or 10) || !current.Any(b => b.Treaty?.Pending != null)))
            return current.All(b => OrganizationPolicy.Active(b.Id)) ? current : [.. current.Where(b => OrganizationPolicy.Active(b.Id))];

        var active = world.Date > _scenario.Start && _scenario.GlobalCalibration;
        var round = active ? new RegionalTrade(_scenario, world, events) : null;
        var states = world.Countries.Select(c => c.Id).ToHashSet();
        var result = ImmutableArray.CreateBuilder<EconomicBloc>();
        foreach (var treaty in _scenario.History?.Organizations ?? [])
        {
            if (treaty.Preference == null && treaty.Id is not ("EU" or "ASEAN" or "GCC")) continue;
            if (treaty.Id == "EU" && world.Europe is { } europe)
            {
                result.Add(europe.Bloc());
                continue;
            }
            var old = previous.Blocs?.FirstOrDefault(b => b.Id == treaty.Id) ??
                new EconomicBloc(treaty.Id, [.. treaty.Members.Where(states.Contains)], [], 70, 0, null);
            result.Add(round?.Membership(old, treaty.Members.Length, treaty.Preference != null) ?? old);
        }
        foreach (var old in previous.Blocs ?? [])
        {
            if (old.Treaty is not { New: true } charter) continue;
            if (old.Dissolved is { } ended && charter.SignedOn == null && world.Date.Year - ended.Year > 5) continue;
            result.Add(round?.Membership(old, charter.Founders.Length) ?? old);
        }
        var blocs = result.ToImmutable();
        return round?.Review(blocs) ?? blocs;
    }
}
