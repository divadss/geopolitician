using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class ConflictViews
{
    internal sealed class ConflictIndicators(SecurityState security, DateOnly date)
    {
        private readonly ILookup<string, string> _wars = security.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null)
            .SelectMany(w => w.Members().Where(p => p.On <= date).Select(p => p.CountryId)
                .Append(w.SideA).Append(w.SideB).Distinct().Select(id => (Country: id, w.Id)))
            .ToLookup(x => x.Country, x => x.Id);

        private readonly Dictionary<string, double>? _pressure = security.Network is { } network && network.Reviewed <= date
            ? network.Exposures.GroupBy(e => e.Country).ToDictionary(g => g.Key, g => g.Max(e => e.Pressure))
            : null;

        internal (int? Count, double? Pressure) For(System.Collections.Immutable.ImmutableArray<string> members)
        {
            if (members.Length == 1) return (_wars[members[0]].Count(), _pressure?.GetValueOrDefault(members[0]));
            return (members.SelectMany(m => _wars[m]).Distinct().Count(), _pressure == null ? null :
                members.Select(m => _pressure.GetValueOrDefault(m)).DefaultIfEmpty().Max());
        }
    }

    internal static ConflictIndicators? Indicators(WorldState world) =>
        world.Security is { } security ? new(security, world.Date) : null;

    // One projection per selected state. Historical views are read-only.
    // In particular, do not expose future votes, arrival times, or the
    // contents of shipments between third countries.
    internal static object? Network(WorldState world, string country, bool editable, Dictionary<string, string> regions)
    {
        if (world.Security?.Network is not { } network || network.Reviewed > world.Date) return null;
        var security = world.Security;
        var date = world.Date;
        var sessions = network.Conferences.Where(c => c.Opened <= date && c.Changed <= date &&
            c.Agenda.Parties.Contains(country)).OrderByDescending(c => c.Changed).ToArray();
        var borders = network.Exposures.Where(e => e.Country == country || e.Belligerent == country)
            .OrderByDescending(e => e.Pressure).ToArray();
        var aid = (security.WarRelations?.Missions ?? []).Where(m => m.Departure <= date && m.Release > date &&
            (m.Donor == country || m.Recipient == country)).OrderByDescending(m => m.Departure).ToArray();
        if (network.Connections.IsEmpty && sessions.Length == 0 && borders.Length == 0 && aid.Length == 0) return null;
        var disputes = security.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null).ToDictionary(w => w.Id);
        var supplied = aid.Select(m => m.War).ToHashSet();
        var selected = disputes.Values.Where(w => w.Involves(country, date) || supplied.Contains(w.ActiveWarId ?? w.Id))
            .Select(w => w.Id).ToHashSet();
        var byMission = disputes.Values.ToDictionary(w => w.ActiveWarId ?? w.Id);
        var connections = network.Connections.Where(l => (selected.Contains(l.First.Id) || selected.Contains(l.Second.Id)) &&
            Current(l.First) && Current(l.Second)).ToArray();
        var frontier = borders.Where(e => Current(e.War)).ToArray();
        var missions = aid.Where(m => byMission.ContainsKey(m.War)).ToArray();
        var agenda = network.Agendas.FirstOrDefault(a => a.Convenor == country && a.Wars.All(Current));
        var canConvene = editable && agenda != null && RegionalConferences.CanConvene(world, agenda);
        if (!canConvene && sessions.Length == 0 && frontier.Length == 0 && connections.Length == 0 && missions.Length == 0)
            return null;

        bool Current(WarEpisode episode) => disputes.TryGetValue(episode.Id, out var d) && episode.Matches(d);
        object Front(DisputeState war, string? region = null)
        {
            var live = war.Battles.Where(b => b.ClosedOn == null && b.OpenedOn <= date);
            var battle = live.FirstOrDefault(b => b.RegionId == region) ?? live.FirstOrDefault();
            return new
            {
                war.Id, war.SideA, war.SideB, Internal = war.DomesticOpposition != null,
                BattleId = battle?.Id, RegionId = battle?.RegionId,
                Region = battle == null ? null : regions.GetValueOrDefault(battle.RegionId)
            };
        }
        return new
        {
            network.Reviewed,
            Invite = canConvene ? new { Dispute = agenda!.Wars[0].Id, Count = agenda.Wars.Length, agenda.Parties } : null,
            Connections = connections.Select(link => new
            {
                First = Front(disputes[link.First.Id], link.FirstRegion),
                Second = Front(disputes[link.Second.Id], link.SecondRegion),
                link.Since, link.Belligerents, link.Suppliers,
                Adjacent = link.FirstRegion != null
            }),
            Borders = frontier.Select(e => new
            {
                e.Country, e.Belligerent, e.Incidents, e.Since, e.Pressure,
                Region = regions.GetValueOrDefault(e.Region, e.Region), Front = Front(disputes[e.War.Id], e.Across)
            }),
            Missions = missions.Select(m => new
            {
                m.Donor, m.Recipient, m.Departure, m.Delivered, m.Kits, m.Volunteers, m.Trainees,
                m.DefenceOnly, m.Proxy, Front = Front(byMission[m.War])
            }),
            Conferences = sessions.Select(c => new
            {
                c.Id, c.Agenda.Convenor, c.Agenda.Parties, c.Opened, c.Changed, c.Phase, c.Objection,
                Dispute = c.Agenda.Wars[0].Id, Count = c.Agenda.Wars.Length, c.Effective, c.Until,
                Signed = c.Signatures.Where(s => s.On <= date).Select(s => s.Country),
                CanVote = editable && RegionalConferences.CanVote(world, c, country)
            })
        };
    }
}
