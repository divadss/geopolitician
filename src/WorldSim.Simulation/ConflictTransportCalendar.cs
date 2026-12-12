using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class ConflictTransportCalendar(Scenario scenario, ImmutableArray<ConflictTransportRestriction> rules)
{
    private readonly Dictionary<string, CivilTerminal> _terminals =
        scenario.CivilTransport!.Terminals.ToDictionary(item => item.Id, StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);

    public SecurityState Advance(SecurityState state, IReadOnlyDictionary<string, CountryState> countries, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null, MovementDay? traffic = null)
    {
        var old = (state.Transport?.Actions ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var exposure = (state.Transport?.Exposure ?? []).ToDictionary(item => item.TerminalId, StringComparer.Ordinal);
        var wars = state.Disputes.Where(item => item.WarSince <= date && item.PeaceOn is null)
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        var actions = ImmutableArray.CreateBuilder<ConflictTransportAction>();
        var daily = new Dictionary<string, (double LostShare, string? CauseId)>(StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            if (rule.From > date) continue;
            var terminal = _terminals[rule.TerminalId];
            var previous = old.GetValueOrDefault(rule.Id);
            var active = date < rule.Until && wars.TryGetValue(rule.DisputeId, out var dispute) &&
                IsActive(state, dispute, rule, terminal.RegionId, countries, date, previous?.Active == true);
            if (rule.ScenarioTemplate && !active && previous is null) continue;
            var action = previous ?? new(rule.Id, false, rule.From, null);
            if (active != action.Active || active && action.CauseId is null && events is not null)
            {
                var blockade = rule.IssuerCountryId is not null;
                var type = blockade ? (active ? "naval_blockade_begins" : "naval_blockade_ends")
                    : (active ? "conflict_terminal_disruption_begins" : "conflict_terminal_disruption_ends");
                var title = blockade ? (active ? "Naval blockade takes effect" : "Naval blockade lifts")
                    : (active ? "Fighting disrupts civil terminal" : "Civil terminal disruption eases");
                var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{rule.Id}");
                events?.Add(new(id, type, date, rule.IssuerCountryId ?? _owners[terminal.RegionId], terminal.RegionId, title,
                    active
                        ? FormattableString.Invariant($"{terminal.Name} loses {rule.LostShare:P0} of its modeled daily commercial capacity while the restriction applies.")
                        : $"{terminal.Name} is no longer subject to this restriction.", action.CauseId));
                action = new(rule.Id, active, active == action.Active ? action.ChangedOn : date, events is null ? null : id);
            }
            actions.Add(action);
            var strongest = daily.GetValueOrDefault(rule.TerminalId);
            if (active && rule.LostShare > strongest.LostShare) daily[rule.TerminalId] = (rule.LostShare, action.CauseId);
        }
        if (traffic is not null)
            foreach (var (site, reservation) in traffic.Reservations)
            {
                var oldLoss = daily.GetValueOrDefault(site);
                daily[site] = (oldLoss.LostShare + (1 - oldLoss.LostShare) * reservation.Share,
                    oldLoss.CauseId ?? reservation.Cause);
            }
        foreach (var (terminal, (share, cause)) in daily)
        {
            var previous = exposure.GetValueOrDefault(terminal) ?? new(terminal, 0, 0, null, 0);
            var strongest = cause is not null && (previous.CauseId is null || share > previous.StrongestLoss);
            exposure[terminal] = previous with
            {
                RestrictedDays = previous.RestrictedDays + 1,
                LostCapacityDays = previous.LostCapacityDays + share,
                CauseId = strongest ? cause : previous.CauseId,
                StrongestLoss = Math.Max(share, previous.StrongestLoss)
            };
        }
        return state with { Transport = new(actions.ToImmutable(), [.. exposure.Values]) };
    }

    public Dictionary<string, double> RegionalLosses(SecurityState state)
    {
        var active = (state.Transport?.Actions ?? []).Where(item => item.Active).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        return rules.Where(rule => active.Contains(rule.Id)).GroupBy(rule => _terminals[rule.TerminalId].RegionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Max(item => item.LostShare), StringComparer.Ordinal);
    }

    private bool IsActive(SecurityState state, DisputeState dispute, ConflictTransportRestriction rule, string region,
        IReadOnlyDictionary<string, CountryState> countries, DateOnly date, bool alreadyActive)
    {
        var affected = dispute.Battles.Any(battle => battle.OpenedOn <= date && battle.ClosedOn is null &&
            battle.CeasefireUntil is null && (rule.IssuerCountryId is not null || !battle.Suspended && battle.RegionId == region));
        if (!affected || rule.IssuerCountryId is not { } issuer) return affected;
        if (rule.ScenarioTemplate && !alreadyActive && !dispute.Battles.Any(battle => !battle.Suspended && battle.ActiveDays >= 7))
            return false;
        var sovereign = state.Administration?.FirstOrDefault(item => item.RegionId == region)?.Sovereign ?? _owners[region];
        if (sovereign != (issuer == dispute.SideA ? dispute.SideB : dispute.SideA)) return false;
        var force = state.Defense.FirstOrDefault(item => item.CountryId == issuer);
        return countries[issuer].Institutions?.HasState != false &&
            force?.Composition?.Services.Any(service => service.Plan is { Branch: MilitaryBranch.Navy, Personnel: > 0 }) == true &&
            (alreadyActive ? force.Governance?.CanContinue != false : force.Governance?.CanAuthorize != false);
    }
}
