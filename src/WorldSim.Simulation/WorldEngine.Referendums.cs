using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // On the second day of a quarter the preceding month is closed and
    // both civilian and security registers reflect the latest settlement.
    internal WorldState ReviewStatusBallots(WorldState world)
    {
        if (world.Constitution?.Order is not { Ballots.Length: > 0 } order || world.Security == null ||
            !order.Ballots.Value.Any(b => b.Active && b.Changed < world.Date)) return world;

        var voters = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var observers = OrganizationPolicy.Roster(_scenario, world, "UN");
        var movements = order.Movements.ToDictionary(m => m.Region);
        var ballots = order.Ballots.Value.ToBuilder();
        var events = world.Events.ToBuilder();
        foreach (var (index, original) in order.Ballots.Value.Index())
        {
            if (!original.Active || original.Changed >= world.Date || world.PlayerStates?.Holds(original.Region) == true) continue;
            var movement = movements.GetValueOrDefault(original.Region);
            var revised = ReviewBallot(world, original, movement, voters, observers);
            if (revised == original) continue;
            ballots[index] = revised;
            if (revised.Stage != original.Stage || revised.Reason != original.Reason)
                PublishBallot(revised, events);
        }
        return world with
        {
            Events = events.ToImmutable(),
            Constitution = world.Constitution with { Order = order with { Ballots = ballots.ToImmutable() } }
        };
    }

    private static void PublishBallot(StatusBallot ballot, ImmutableArray<WorldEvent>.Builder events)
    {
        var title = ballot.Interrupted != null ? "Territorial vote postponed" : ballot.Stage switch
        {
            "Petition" => "Petition for a territorial vote",
            "Authorized" => "Territorial vote authorized",
            "Certified" => "Regional voters approve the proposal",
            "Recount" => "Close result requires a recount",
            "Ratified" => "Territorial settlement ratified",
            "Enacted" => "Territorial settlement takes effect",
            "Rejected" => "Regional voters reject the proposal",
            "Declined" => "Government declines territorial settlement",
            _ => "Territorial vote cancelled"
        };
        var detail = ballot.Reason == null ? ballot.Name : $"{ballot.Name} · {ballot.Reason}";
        events.Add(new($"{ballot.Changed:yyyyMMdd}/status-vote/{ballot.Region}/{ballot.Stage}", "territorial_vote",
            ballot.Changed, ballot.Parent, ballot.Region, title, detail, null, PartnerCountryId: ballot.Recipient));
    }

    private string BorderSovereign(WorldState world, string region) =>
        world.Security?.SovereignAt(region, world.Date) ?? _scenario.Countries[_regionCountries[_regionIndex[region]]].Id;

    private bool SharesBorder(WorldState world, string area, string recipient)
    {
        foreach (var link in _scenario.Security?.FormationNetwork?.Links ?? [])
        {
            if (link.SeaCrossing) continue;
            var adjacent = link.From == area ? link.To : link.To == area ? link.From : null;
            if (adjacent != null && _regionIndex.ContainsKey(adjacent) && BorderSovereign(world, adjacent) == recipient) return true;
        }
        return false;
    }

    private StatusBallot ReviewBallot(WorldState world, StatusBallot old, RegionalMovement? movement,
        Dictionary<string, long> presence, HashSet<string> observers)
    {
        var date = world.Date;
        var security = world.Security!;
        var constitution = world.Constitution!;
        var area = old.Region;
        var parties = old.Recipient is { } recipient ? new[] { old.Parent, recipient } : [old.Parent];
        StatusBallot Close(string reason) => old with
        {
            Stage = "Cancelled",
            Changed = date,
            Reason = reason,
            Interrupted = null,
            QuietSince = null
        };
        if (old.Opened.AddYears(4) <= date) return Close("Territorial mandate expired");
        if (!_regionIndex.TryGetValue(area, out var region) || !_countryIndex.TryGetValue(old.Parent, out var home) ||
            _regionCountries[region] != home || constitution.States.LastOrDefault(s => s.Regions.Contains(area)) is { } title && title.Id != old.Parent ||
            security.Administration?.Any(a => a.RegionId == area && a.EffectiveOn <= date) == true ||
            constitution.Federations.Any(f => parties.Any(f.Members.Contains)) ||
            parties.Any(id => !_countryIndex.ContainsKey(id) || constitution.Order?.Status(id)?.Status == "Dissolved"))
            return Close("Territorial jurisdiction changed");

        if (old.Recipient is { } neighbour && !SharesBorder(world, area, neighbour))
            return Close("No shared land border");
        if (movement != null && (movement.Parent != old.Parent || movement.Id != old.Movement))
            return Close("Territorial jurisdiction changed");

        var parent = world.Countries[home];
        CountryState State(string id) => world.Countries[_countryIndex[id]];
        if (old.Stage != "Ratified" && old.Decisions.Any(d => State(d.Country).GovernmentTerm != d.Term))
            return Close("Mandate changed");

        bool Fighting(string id) => security.Disputes.Any(w => w.WarSince <= date && w.PeaceOn == null && w.Involves(id, date));
        var control = security.Occupations?.Any(o => o.RegionId == area && o.Since <= date) == true ||
            security.ContestedControl?.Any(r => r.RegionId == area && r.Since <= date) == true ||
            world.International?.Factions.Any(f => f.Region == area && f.Control >= .10) == true ||
            constitution.Order?.Zones.Any(z => z.Region == area && z.Status == "Front") == true ||
            movement?.Control >= 10 || movement?.Phase is "Insurgency" or "Frozen";
        var disabled = parties.Any(id => State(id).Institutions?.HasState != true || State(id).Politics == null ||
            constitution.Order?.Status(id)?.Lost == true || State(id).Institutions?.Government?.Suspended == true ||
            State(id).Assembly is { Caretaker: true } or { ConfidenceLostOn: not null } or { Constituent: true });
        var residents = Math.Max(0, _regions[region].Population + presence.GetValueOrDefault(area));
        var displaced = (security.Displacement ?? []).Where(d => d.OriginRegionId == area).Sum(d => (long)d.Away);
        var refugees = (world.Migration?.Refugees ?? []).Where(d => d.Origin == area).Sum(d => (long)d.Away);
        var visitors = (security.Displacement ?? []).Where(d => d.HostRegionId == area).Sum(d => (long)d.Away) +
            (world.Migration?.Refugees ?? []).Where(d => d.Shelter == area).Sum(d => (long)d.Away);
        var away = displaced + refugees;
        var roll = Math.Max(0, residents - visitors) + away;
        var seat = parent.Politics?.Regions.FirstOrDefault(r => r.Id == area);
        var eligible = Math.Clamp(seat?.Eligible ?? (long)Math.Round(roll * .65), 0, roll);
        var displacedVoters = (long)Math.Round(eligible * (double)away / Math.Max(1, roll));
        // Independent teams can run limited out-of-district polling. A
        // foreign camp is harder to reach than a domestic shelter.
        var administration = (parent.Society?.Administration ?? 50) / 100;
        var access = Math.Clamp((.7 * displaced + .35 * refugees) / Math.Max(1, away) * administration, 0, 1);
        var unreachable = (long)Math.Round(displacedVoters * (1 - access));
        var neutral = old.Vote != null ? old.Observers : observers.Where(id => _countryIndex.ContainsKey(id) && !parties.Contains(id) &&
            id != movement?.Sponsor && State(id).Institutions?.HasState == true &&
            constitution.Order?.Status(id)?.Lost != true && !Fighting(id) &&
            !(security.DefensePacts ?? []).Any(p => p.Since <= date && parties.Any(m => p.Owes(id, m) || p.Owes(m, id))))
            .OrderByDescending(id => old.Observers.Contains(id))
            .ThenByDescending(id => State(id).Society?.Administration ?? 0)
            .ThenBy(id => id, StringComparer.Ordinal).Take(3).ToImmutableArray();
        var obstacle = control ? "Military control prevents a free vote" : parties.Any(Fighting) ? "Fighting continues" :
            disabled || movement == null ? "Civil authorities unavailable" :
            parent.Politics?.Power.Competition < (old.PeaceSettlement ? 25 : 40) ? "Political competition restricted" :
            neutral.Length < 3 ? "Independent observers unavailable" :
            old.Vote == null && (eligible == 0 || unreachable > eligible * .15) ? "Voters cannot reach polling stations" : null;

        if (obstacle != null && old.Reason == obstacle && old.Interrupted != null && old.QuietSince == null) return old;
        if (obstacle != null) return old with
        {
            Changed = date,
            Reason = obstacle,
            Interrupted = old.Interrupted ?? date,
            QuietSince = null
        };
        if (old.Interrupted != null && (old.QuietSince == null || old.QuietSince.Value.AddMonths(6) > date))
            return old with { Changed = date, QuietSince = old.QuietSince ?? date, Reason = "Restoring civilian access" };
        var current = old with
        {
            Reason = null,
            Interrupted = null,
            QuietSince = null,
            Observers = neutral,
            Changed = old.Interrupted == null ? old.Changed : date
        };
        if (old.Stage == "Ratified") return current;
        if (date < old.Changed.AddMonths(3)) return current;
        var district = world.Regions[region];
        var proposal = movement!;
        var government = parent.Politics!;
        var bilateral = old.Recipient == null ? 0 : Math.Min(AccessModel.Affinity(_scenario, world, old.Parent, old.Recipient),
            AccessModel.Affinity(_scenario, world, old.Recipient, old.Parent));
        if (old.Stage is "Petition" or "Certified")
        {
            var binding = old.Stage == "Certified";
            var approvals = ImmutableArray.CreateBuilder<TreatyDecision>();
            foreach (var id in parties)
            {
                var country = State(id);
                var share = current.Vote is { } count ? 100d * count.Yes / Math.Max(1, count.Yes + count.No) : proposal.Support;
                var checks = country.Institutions!.Practice.Axes.ExecutiveChecks;
                var local = country.Institutions.Practice.Axes.Decentralization;
                var incentive = id == old.Parent ? .22 * local + .18 * checks + .16 * country.GovernmentSupport +
                    .44 * share - 13 * proposal.ResourceShare + 6 * proposal.Dependency + (old.PeaceSettlement ? 12 : 0)
                    : .33 * share + .32 * country.GovernmentSupport + .35 * (50 + bilateral * .5) -
                        12 * proposal.Dependency - 12 * (country.EconomyReport?.Funding?.Stress ?? 0);
                var willing = incentive >= (binding ? 50 : 46) && (old.Recipient == null || bilateral >= 20);
                approvals.Add(TreatyBallots.Decide(country, date, "Autonomy", incentive, willing, binding));
            }
            var accepted = approvals.All(a => a.Approved);
            return current with
            {
                Stage = !accepted ? "Declined" : binding ? "Ratified" : "Authorized",
                Changed = date,
                Decisions = approvals.ToImmutable(),
                Reason = accepted ? null : binding ? "Ratification refused" : "Government objection"
            };
        }

        if (old.Stage == "Recount") return Certify(current.Vote!);
        if (date < old.Changed.AddMonths(6)) return current;
        double Draw(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, date, "territorial-vote-" + key, area);
        var mobilization = .77 * (seat?.Turnout ?? government.Turnout) + .23 * government.Power.Legitimacy +
            6 + .10 * Math.Abs(proposal.Support - 50) + 8 * (Draw("participation") - .5);
        var cast = (long)Math.Round((eligible - unreachable) * Math.Clamp(mobilization / 100, .05, .96));
        var invalid = (long)Math.Round(cast * Math.Clamp(.004 + .027 * (1 - administration), .002, .05));
        var backing = proposal.Support + .12 * (50 - district.Satisfaction) - 7 * proposal.Dependency +
            (proposal.Transit ? 1 : -4) + (old.Recipient == null ? 0 : (bilateral - 50) * .12) + 7 * (Draw("support") - .5);
        var yes = (long)Math.Round((cast - invalid) * Math.Clamp(backing / 100, .01, .99));
        var vote = new TerritorialVote(date, eligible, displacedVoters, unreachable, yes, cast - invalid - yes, invalid);
        if (cast > 0 && Math.Abs(vote.Yes - vote.No) <= .005 * (vote.Yes + vote.No))
            return current with { Stage = "Recount", Changed = date, Vote = vote };
        return Certify(vote);

        StatusBallot Certify(TerritorialVote result)
        {
            var quorum = result.Cast * 5 >= result.Electorate * 2;
            var approved = quorum && result.Yes > result.No;
            return current with
            {
                Stage = approved ? "Certified" : "Rejected",
                Changed = date,
                Vote = result,
                Reason = approved ? null : quorum ? "No local majority" : "Turnout below quorum"
            };
        }
    }
}
