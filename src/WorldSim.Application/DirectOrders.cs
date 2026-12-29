using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Application;

public readonly record struct DirectOrderAccess(bool Army, bool Peace, bool Trade);

public sealed partial class WorldRunner
{
    // The administrative clock is independent of the character. Direct orders skip
    // the cabinet, so a player must be able to decide the matter without approval.
    private bool CanExecute(Guid administrator, WorldCommand command) =>
        administrator != Guid.Empty && command switch
        {
            { Army: { } order } => DirectOrders(_current, administrator, order.CountryId).Army,
            { Ceasefire: { } order } => DirectOrders(_current, administrator, order.CountryId).Peace,
            { Peace: { } order } => DirectOrders(_current, administrator, order.CountryId).Peace,
            { Trade: { } order } => DirectOrders(_current, administrator, order.CountryId).Trade,
            { Kind: "play" or "pause" or "step" or "month" or "speed" } => true,
            _ => false
        };

    public DirectOrderAccess DirectOrders(RunState run, Guid? administrator, string countryId)
    {
        if (administrator is not { } account || account == Guid.Empty || _store is not IFoundingStore store)
            return default;
        var link = store.Career(account);
        if (link is null || link.Ready) return new(true, true, true);
        if (link.AvailableOn != null || link.Branch != run.BranchId || link.Scenario != Scenario.Id ||
            link.Country != countryId || run.World.PlayerStates?.Find(countryId) is not
                { Status: "Founded" or "Cabinet", InOffice: true, Office: not null } player ||
            run.World.Countries.FirstOrDefault(c => c.Id == countryId) is not { } country)
            return default;

        var scenario = Scenario.At(run.World);
        if (link.Role == "founder")
        {
            if (player.Status != "Founded" || player.Retired || link.Seat != player.Id) return default;
        }
        else if (link.Role != GovernmentMarket.Executive ||
            player.Seats?.FirstOrDefault(s => s.Role == link.Role && s.Id.ToString("D") == link.Seat) is not { } seat ||
            scenario.Countries.FirstOrDefault(c => c.Id == countryId) is not { } definition ||
            !GovernmentMarket.Valid(seat, run.World, country, definition))
            return default;

        var actions = PlayerAuthority.Powers(run.World, player, country, scenario);
        bool Decides(string id) => actions.Any(a => a.Id == id && a.Power == Power.Decide &&
            a.Approval == null && a.Obstacle == null);
        return new(Decides("doctrine"), Decides("peace"), Decides("tradeCase"));
    }
}
