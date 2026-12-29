using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Server;

internal static class TerritorialViews
{
    // A live atlas needs only the public review dates. Partners and reasons
    // are read on demand for the single state whose map is open.
    internal static IReadOnlyDictionary<string, DateOnly>? RecognitionReviews(WorldState world)
    {
        Dictionary<string, DateOnly>? reviews = null;
        foreach (var state in world.PlayerStates?.States ?? [])
            if (state is { Status: "Founded", Diplomacy: { } office })
                (reviews ??= new(StringComparer.Ordinal))[state.Id] = office.Reviewed;
        return reviews;
    }

    internal static ConstitutionalState? PublicOrder(WorldState world)
    {
        bool Visible(StatusBallot b) => b.Opened <= world.Date && b.Changed <= world.Date && !(b.Vote?.On > world.Date)
            && !(b.Interrupted > world.Date || b.QuietSince > world.Date);
        if (world.Constitution?.Order is not { } order ||
            !order.Movements.Any(m => m.Sponsor != null || m.FundingUsd > 0 || m.PeaceYear != 0) &&
            (order.Ballots == null || order.Ballots.Value.All(Visible))) return world.Constitution;
        var disclosed = world.Security?.Geopolitics?.Rivalries.Where(r => r.Exposed && r.Sponsoring)
            .Select(r => (r.Actor, r.Target, r.Region)).ToHashSet();
        return world.Constitution with
        {
            Order = order with
            {
                Ballots = order.Ballots?.Where(Visible).ToImmutableArray(),
                Movements = [.. order.Movements.Select(m => m.Sponsor != null &&
                    disclosed?.Contains((m.Sponsor, m.Parent, m.Region)) == true ? m with { PeaceYear = 0 } :
                    m with { Sponsor = null, FundingUsd = 0, PeaceYear = 0 })]
            }
        };
    }
}
