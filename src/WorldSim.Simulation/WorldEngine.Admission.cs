using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // A recommendation is distinct from recognition, and abstentions are not
    // counted among members present and voting in the General Assembly.
    internal static AdmissionVote CountAdmission(DateOnly date, IEnumerable<(VoteChoice Vote, string Id, bool Permanent)> council,
        IEnumerable<VoteChoice> assembly)
    {
        var votes = council.ToArray();
        var yes = votes.Count(v => v.Vote == VoteChoice.For);
        var no = votes.Count(v => v.Vote == VoteChoice.Against);
        var vetoes = votes.Where(v => v.Vote == VoteChoice.Against && v.Permanent).Select(v => v.Id).ToImmutableArray();
        if (yes < 9 || !vetoes.IsEmpty) return new(date, yes, no, vetoes, 0, 0, 0, false);
        var general = assembly.ToArray();
        int ayes = general.Count(v => v == VoteChoice.For);
        int nays = general.Count(v => v == VoteChoice.Against);
        return new(date, yes, no, vetoes, ayes, nays, general.Count(v => v == VoteChoice.Abstain),
            ayes > 0 && ayes >= 2 * nays && general.Count(v => v != VoteChoice.Absent) * 2 > general.Length);
    }

    private WorldState ConsiderAdmission(WorldState world, PlayerState player)
    {
        var order = world.Constitution?.Order;
        var status = order?.Status(player.Id);
        if (status == null && player.Status != "Cabinet" || status is { UnitedNations: true } or { Lost: true } ||
            player.Diplomacy == null) return world;
        var roster = OrganizationPolicy.Roster(_scenario, world, "UN");
        if (roster.Contains(player.Id)) return world;
        var positions = player.Diplomacy.Positions.ToDictionary(p => p.Country, StringComparer.Ordinal);
        // Keep all actual permanent members. Where a rotating seat has no
        // sitting member, elect its replacement from the current roster.
        var body = _scenario.Security!.VotingBodies?.FirstOrDefault(b => b.Seats.Count(s => s.Permanent) == 5);
        var permanent = body == null ? PermanentCouncil.Where(roster.Contains).ToArray() :
            body.Seats.Where(s => s.Permanent && roster.Contains(s.CountryId)).Select(s => s.CountryId).Distinct().ToArray();
        var period = new DateOnly(Math.Max(1, world.Date.Year - world.Date.Year % 2), 1, 1);
        var rotating = (body?.Seats ?? []).Where(s => !s.Permanent && s.IsHeld(_scenario.Start) &&
            s.IsHeld(world.Date) && period <= _scenario.Start && roster.Contains(s.CountryId)).Select(s => s.CountryId)
            .Concat(roster.Except(permanent).OrderBy(id => RandomEventCalendar.Sample(_scenario.EventSeed, period, "UN/rotation", id))
                .ThenBy(id => id, StringComparer.Ordinal)).Distinct().Take(10);
        VoteChoice Decide(string country)
        {
            if (!positions.TryGetValue(country, out var position)) return VoteChoice.Absent;
            if (position.Basis is "war" or "claim" or "sanctions") return VoteChoice.Against;
            var ties = AccessModel.Affinity(_scenario, world, country, player.Id);
            if (position.Recognition && ties > -40) return VoteChoice.For;
            if (position.Basis == "pressure" || ties < -25) return VoteChoice.Against;
            return ties > 20 || player.Diplomacy.Active("embassy", country, world.Date) ? VoteChoice.For : VoteChoice.Abstain;
        }
        var vote = CountAdmission(world.Date, permanent.Concat(rotating).Select(id =>
            (Decide(id), id, permanent.Contains(id))), roster.Select(Decide));
        var after = player with { Diplomacy = player.Diplomacy with { UnitedNations = vote } };
        world = ReplaceState(world, after);
        if (!vote.Admitted) return world;
        if (status != null)
            order = order! with { Governments = order.Governments.Replace(status, status with { UnitedNations = true, Status = "Independent" }) };
        var membership = new OrganizationMembership($"UN/{player.Id}/admission", "UN", player.Id, world.Date,
            MembershipStatus.Member, world.Date, "Membership approved", "simulation", false);
        return world with
        {
            Constitution = order == null ? world.Constitution : world.Constitution! with { Order = order },
            Security = world.Security! with { Memberships = (world.Security.Memberships ?? []).Add(membership) },
            Events = world.Events.Add(new(membership.Id, "organization_membership", world.Date, player.Id, null,
                player.Name + " · Přijetí do OSN", "Po doporučení Rady bezpečnosti schválilo členství Valné shromáždění.",
                player.PreviousEvent))
        };
    }
}
