using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Application;

public sealed record IdentityReport(Guid Branch, string StateId, string Subject, string Reason);
public sealed record IdentityCase(Guid Ticket, string StateId, string Subject, string Reason, string Name, StateFlag Flag);
public sealed record IdentityReview(Guid Branch, Guid Ticket, string Decision);

public sealed partial class WorldRunner
{
    // Reports originate outside simulation time. Only an accepted review changes
    // the public identity. No reporter or moderator ID enters a world checkpoint.
    public void ReportIdentity(Guid account, IdentityReport request)
    {
        if (account == Guid.Empty || request == null || request.Subject is not ("name" or "flag") ||
            request.Reason is not ("offensive" or "impersonation" or "private" or "appeal") ||
            _store is not IFoundingStore store)
            throw new InvalidOperationException("Neplatné hlášení.");
        lock (_gate)
        {
            if (request.Branch != _current.BranchId ||
                _current.World.PlayerStates?.Find(request.StateId) is not { Status: "Founded" } state)
                throw new InvalidOperationException("Stát už není v této větvi dostupný.");
            var hidden = request.Subject == "name" ? state.NameHidden : state.FlagHidden;
            if (hidden != (request.Reason == "appeal") || hidden && store.Founding(account)?.StateId != state.Id)
                throw new InvalidOperationException("O přezkum může požádat pouze zakladatel po skrytí názvu nebo vlajky.");
            store.Report(account, _clock.GetUtcNow(), request);
        }
    }

    public void ReviewIdentity(Guid reviewer, IdentityReview request)
    {
        if (reviewer == Guid.Empty || request == null || request.Ticket == Guid.Empty || _store is not IFoundingStore store)
            throw new InvalidOperationException("Neplatné rozhodnutí.");
        lock (_gate)
        {
            var world = _current.World;
            if (request.Branch != _current.BranchId || store.Reports(request.Branch, request.Ticket).FirstOrDefault() is not { } issue ||
                world.PlayerStates?.Find(issue.StateId) is not { Status: "Founded" } state)
                throw new InvalidOperationException("Toto hlášení už není dostupné.");
            var appeal = issue.Reason == "appeal";
            if ((issue.Subject == "name" ? state.NameHidden : state.FlagHidden) != appeal ||
                request.Decision != "dismiss" && request.Decision != (appeal ? "restore" : "hide"))
                throw new InvalidOperationException("Neplatné rozhodnutí.");
            RunState? next = null;
            if (request.Decision != "dismiss")
            {
                var revised = issue.Subject == "name"
                    ? state with { NameHidden = !appeal, Name = appeal ? issue.Name : state.Id }
                    : state with { FlagHidden = !appeal, Flag = appeal ? issue.Flag : new StateFlag("bands", "536775", "E7E8DE", "82919C") };
                next = _current with { World = Rename(world, state, revised) with { Revision = world.Revision + 1, Events = [] } };
            }
            store.Resolve(reviewer, _clock.GetUtcNow(), issue, request.Decision, next);
            if (next != null)
            {
                _speedSampleRevision++;
                _current = next;
            }
        }
    }

    private static WorldState Rename(WorldState world, PlayerState before, PlayerState after)
    {
        var constitution = world.Constitution!;
        var order = constitution.Order;
        var id = before.Id;
        string Label(string text) => text.StartsWith(before.Name + " · ", StringComparison.Ordinal)
            ? after.Name + text[before.Name.Length..]
            : text.EndsWith(" · " + before.Name, StringComparison.Ordinal) ? text[..^before.Name.Length] + after.Name : text;
        var state = constitution.States.FirstOrDefault(x => x.Id == id);
        if (state != null)
            constitution = constitution with
            {
                States = constitution.States.Replace(state, state with { Name = after.Name, Flag = after.Flag.Symbol })
            };
        if (order?.Status(id) is { } member)
            constitution = constitution with
            {
                Order = order with
                {
                    Governments = order.Governments.Replace(member, member with { Name = after.Name, Flag = after.Flag.Symbol })
                }
            };
        if (constitution.Federations.Any(x => x.Members.Contains(id)))
            constitution = constitution with
            {
                Federations = constitution.Federations.Select(x => !x.Members.Contains(id) ? x : x with
                {
                    Name = Label(x.Name),
                    Flag = x.Id == "F-" + id ? after.Flag.Symbol : x.Flag
                }).ToImmutableArray()
            };
        var security = world.Security;
        if (security?.DefensePacts is { } pacts && pacts.Any(x => x.Members.Contains(id)))
            security = security with
            {
                DefensePacts = pacts.Select(x => !x.Members.Contains(id) ? x : x with { Name = Label(x.Name) }).ToImmutableArray()
            };
        return world with
        {
            PlayerStates = world.PlayerStates! with { States = world.PlayerStates.States.Replace(before, after) },
            Constitution = constitution,
            Security = security
        };
    }

    private static WorldEvent PublishedName(WorldEvent entry, FoundingLedger? ledger)
    {
        if (ledger == null || entry.Type is not ("state_negotiations" or "state_founded" or "leadership_change" or "constitutional_change"))
            return entry;
        var slash = entry.Id.IndexOf('/');
        var separator = entry.Title.IndexOf(" · ", StringComparison.Ordinal);
        return slash > 0 && separator > 0 && ledger.Find(entry.Id[..slash]) is { NameHidden: true } owner
            ? entry with { Title = owner.Name + entry.Title[separator..] }
            : entry;
    }

    private IReadOnlyList<WorldEvent> PublishedNames(IReadOnlyList<WorldEvent> events)
    {
        var ledger = Current.World.PlayerStates;
        return ledger?.States.Any(x => x.NameHidden) == true
            ? events.Select(e => PublishedName(e, ledger)).ToArray()
            : events;
    }

    // Filter the presentation of older snapshots without mutating their facts
    // or cache. Only the matching identity is taken from the moderation decision.
    private static RunState VisibleIdentity(RunState snapshot, RunState live)
    {
        if (live.World.PlayerStates == null || snapshot.World.PlayerStates == null) return snapshot;
        foreach (var active in live.World.PlayerStates.States)
        {
            if (active.Status != "Founded" ||
                snapshot.World.PlayerStates?.Find(active.Id) is not { Status: "Founded" } historic ||
                (active.NameHidden == historic.NameHidden && active.FlagHidden == historic.FlagHidden)) continue;
            var revised = historic with
            {
                Name = active.Name,
                Flag = active.Flag,
                NameHidden = active.NameHidden,
                FlagHidden = active.FlagHidden
            };
            snapshot = snapshot with
            {
                World = Rename(snapshot.World, historic, revised) with
                {
                    Events = snapshot.World.Events.Select(e => PublishedName(e, live.World.PlayerStates)).ToImmutableArray()
                }
            };
        }
        return snapshot;
    }
}
