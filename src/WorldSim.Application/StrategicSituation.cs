using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Application;

public sealed record StrategicStatus(string CountryId, int Alert, bool Pledged, bool InSession, bool Available,
    double? Credibility, DateOnly? ReviewStarted, DateOnly? BreachOn,
    DateOnly? RegimeChangedOn = null, PledgeStatement? Statement = null,
    int Warheads = 0, int Accessible = 0, int Destroyed = 0, int InTransit = 0);
public sealed record StrategicStore(string CountryId, string RegionId, int Available, int Sealed, int Destroyed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? LastHit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LastDestroyed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int LastSealed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? SecuredOn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Blocked,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WarheadCustody? Custody = null);
public sealed record StrategicReport(string EventId, DateOnly On, string Actor, string Other, string? RegionId,
    bool Intercepted, NuclearAction? Action);
public sealed record CrisisArea(string CountryId, string RegionId, string EventId, DateOnly On,
    double Contamination, double Damage, double Recovery, PlantExposure? Plant = null);
public sealed record AmmunitionLoss(string CountryId, string? RegionId, SeaPosition? AtSea, DateOnly On,
    double Tons, AmmunitionLoad Rounds, int Incidents, bool Shipment);

// The world stream carries a short, geographically honest summary. Detailed
// journal entries stay in the historical profile, including when a marker expires.
public sealed record StrategicSituation(IReadOnlyList<StrategicStatus> Countries, IReadOnlyList<StrategicReport> Reports,
    IReadOnlyList<CrisisArea> Areas, IReadOnlyList<AmmunitionLoss> Losses)
{
    public IReadOnlyList<StrategicStore> Stores { get; init; } = [];
    public IReadOnlyList<DepotReport> DepotReports { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LogisticsSituation? Logistics { get; init; }

    public static StrategicSituation? Read(SecurityState? state, DateOnly on, SecurityDefinition? rules = null)
    {
        if (state == null) return null;
        var affairs = state.NuclearAffairs;
        List<StrategicStatus> countries = [];
        List<StrategicStore> stores = [];
        List<StrategicReport> reports = [];
        List<CrisisArea> areas = [];
        if (affairs != null)
        {
            foreach (var force in state.Defense)
            {
                var country = force.CountryId;
                if (affairs.Countries.GetValueOrDefault(country)?.Doctrine is not { } policy ||
                    policy.Since > on || policy.Inventory?.AsOf > on) continue;
                var reviewing = affairs.Councils?.Any(c => c.Country == country && c.Since <= on && !c.Decided) == true;
                var pledged = policy.PledgeOn <= on;
                countries.Add(new(country, force.Sustainment?.Alert ?? 0, pledged, reviewing, policy.Available > 0,
                    pledged ? policy.Credibility : null, policy.ReviewStarted <= on ? policy.ReviewStarted : null,
                    policy.BreachOn <= on ? policy.BreachOn : null,
                    policy.RegimeChangedOn <= on ? policy.RegimeChangedOn : null,
                    policy.Statement?.On <= on ? policy.Statement : null, policy.Reserve, policy.Available,
                    policy.Lost - (policy.Inventory?.LegacyLost ?? 0), policy.InTransit));
                if (policy.Inventory is not { } inventory) continue;
                foreach (var store in inventory.Stores)
                    if (store.Available + store.Sealed + store.Destroyed > 0 && !(store.LastHit > on) && !(store.SecuredOn > on))
                        stores.Add(new(country, store.RegionId, store.Available, store.Sealed, store.Destroyed,
                            store.LastHit, store.LastDestroyed, store.LastSealed, store.SecuredOn, store.Blocked,
                            store.Custody?.ReviewedOn <= on ? store.Custody : null));
            }
            foreach (var notice in affairs.Emergencies)
                if (notice.On <= on && !(notice.Plant?.On > on) && notice.Aftermath is { } area)
                    areas.Add(new(notice.CountryId, notice.RegionId, notice.CauseId, notice.On,
                        area.Contamination, area.Damage, area.Recovery, notice.Plant));
            // No geographical marker for a rumour or for a pre-migration report
            // that did not have a recorded outcome.
            if (affairs.Reports is { } entries)
                for (var i = entries.Length - 1; i >= 0; i--)
                {
                    var note = entries[i];
                    if (on.DayNumber - note.On.DayNumber >= 30) break;
                    if (note.On > on || note.Action is not { } action) continue;
                    var other = action.Actor == note.CountryA ? note.CountryB : note.CountryA;
                    reports.Add(new(note.EventId, note.On, action.Actor, other,
                        action.Reached > 0 ? action.RegionId : null, action.Reached == 0, action));
                }
        }
        // Group only reports at the same place. In particular a ship is never
        // placed at its destination until it actually arrives there.
        Dictionary<(string Owner, string? Area, SeaPosition? Sea, bool Shipment), AmmunitionLoss>? losses = null;
        var history = state.StrategicHistory ?? [];
        for (var i = history.Length - 1; i >= 0; i--)
        {
            var record = history[i];
            var incident = record.Incident;
            var age = on.DayNumber - incident.On.DayNumber;
            if (age >= 30) break;
            if (age < 0) continue;
            if (incident.Kind == StrategicIncidentKind.NuclearUse)
            {
                if (state.Disputes.FirstOrDefault(d => d.Id == incident.DisputeId) is not { } war) continue;
                var stopped = record.MissileFlight is { Reached: 0 };
                var other = war.SideA == incident.CountryId ? war.SideB : war.SideA;
                reports.Add(new(record.EventId, incident.On, incident.CountryId, other,
                    stopped ? null : incident.RegionId, stopped, null));
                continue;
            }
            if (age >= 7 || record.Mission is not { Hits: > 0, Supplies.Ammunition: > 0 } mission) continue;
            var contact = mission.Contact;
            var shipment = contact.Target == StrikeTarget.Convoy;
            // A legacy afloat shipment can lack a position. Its destination is
            // an accounting address, not a confirmed location for the map.
            if (shipment && contact.Position == null) continue;
            var sea = contact.Underway ? contact.Position : null;
            var region = sea == null ? incident.RegionId : null;
            var key = (contact.Enemy, region, sea, shipment);
            losses ??= [];
            var old = losses.GetValueOrDefault(key);
            losses[key] = new(contact.Enemy, region, sea, old?.On ?? incident.On,
                (old?.Tons ?? 0) + mission.Supplies.Ammunition, mission.Supplies.Rounds.Add(old?.Rounds ?? default),
                (old?.Incidents ?? 0) + 1, shipment);
        }

        var depots = state.DepotReports?.Where(report => report.VisibleOn(on)).ToArray() ?? [];
        var logistics = LogisticsSituation.Read(state, on, rules);
        if (countries.Count + reports.Count + areas.Count + depots.Length == 0 && losses == null && logistics == null) return null;
        return new(countries, reports, areas, losses?.Values.ToArray() ?? [])
        { Stores = stores, DepotReports = depots, Logistics = logistics };
    }
}
