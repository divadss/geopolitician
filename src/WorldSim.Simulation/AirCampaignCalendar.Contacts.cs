using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    internal static bool Maritime(StrikeTarget target) =>
        target is StrikeTarget.Fleet or StrikeTarget.Transport or StrikeTarget.Convoy;

    private readonly IReadOnlyDictionary<string, CivilTerminal> _terminals = ScenarioIndex.For(scenario).Terminals;

    internal double DistanceTo(string site, AirContact task) => task.Position is { } position ?
        _routes.Distance(site, position) : _routes.Distance(site, task.Region);

    private SeaPosition? Position(string origin, string? receiving, string destination, int remaining, int days, NavalStop? stop = null)
    {
        if (!_terminals.TryGetValue(origin, out var from)) return null;
        var to = receiving == null ? destination : _terminals.GetValueOrDefault(receiving)?.RegionId;
        if (to == null || !_owners.ContainsKey(to)) return null;
        return AtSea(from.RegionId, to, remaining, days, stop);
    }

    internal static SeaPosition AtSea(string from, string to, int remaining, int days, NavalStop? stop)
    {
        if (stop is { DepartureDay: > 1 } && stop.DepartureDay < days)
        {
            var onward = days - stop.DepartureDay;
            if (remaining > onward)
            {
                to = stop.Region;
                days = stop.DepartureDay - 1;
                remaining -= onward + 1;
            }
            else
            {
                from = stop.Region;
                days = onward;
            }
        }
        // The middle of today's sailing leg. Ships waiting to unload are at the shore.
        return new(from, to, remaining <= 0 ? 1 : Math.Clamp(1 - (remaining - .5) / Math.Max(1, days), 0, 1));
    }

    internal IEnumerable<AirContact> Observe(DisputeState war, DefenseState enemy, DateOnly date,
        WarheadInventory? inventory = null)
        => Observe(war, enemy, date, null, new BattleAreas(war), inventory);

    internal sealed class BattleAreas
    {
        internal readonly HashSet<string> Fronts = [];
        internal readonly Dictionary<string, int> Regions = [];
        private readonly Dictionary<string, FieldFront?> lines = [];
        private readonly HashSet<string>? ceasefires;

        internal BattleAreas(DisputeState war)
        {
            foreach (var b in war.Battles)
            {
                if (b.ClosedOn != null) continue;
                lines.TryAdd(b.RegionId, b.Line);
                if (b.CeasefireUntil != null) (ceasefires ??= []).Add(b.RegionId);
                else
                {
                    Fronts.Add(b.Id);
                    Regions.TryAdd(b.RegionId, Regions.Count + 1);
                }
            }
        }

        internal bool UnderCeasefire(AirContact contact) => ceasefires != null &&
            !contact.Underway && ceasefires.Contains(contact.Region);

        internal int FrontRegion(AirContact contact) => contact.Underway ? 0 : Regions.GetValueOrDefault(contact.Region);

        internal FieldFront? Line(AirContact contact) => contact.Underway ? null : lines.GetValueOrDefault(contact.Region);
    }

    private IEnumerable<AirContact> Observe(DisputeState war, DefenseState enemy, DateOnly date, Wing? wing,
        BattleAreas areas, WarheadInventory? inventory = null)
    {
        var campaign = war.Campaign?.ForMember(enemy.CountryId);
        var coast = campaign?.Site?.Region ?? campaign?.Theatre?.Coast ?? campaign?.Destination;
        string? Shore(string key) => key == campaign?.Id ? coast :
            war.Campaign?.Commands?.FirstOrDefault(o => o.Dispatch == key && o.Country == enemy.CountryId)?.Theatre.Coast;
        var active = areas.Fronts;
        bool InArea(string region) => region == coast || areas.Regions.ContainsKey(region);
        var id = enemy.CountryId;
        AirContact At(StrikeTarget target, string region, string? formation = null) =>
            new(war.Id, id, target, region, formation, date, 1, "");
        var roster = ArmyFormations.For(enemy.Composition!);
        var offshore = false;
        foreach (var g in roster)
        {
            if (g.Personnel <= 0 || g.Branch != MilitaryBranch.Land) continue;
            var mission = g.Mission;
            var assigned = mission != null && (war.Campaign?.Owns(mission.BattleId) == true ||
                active.Contains(mission.BattleId) || mission.Lift?.LandingBattle is { } battle && active.Contains(battle));
            if (mission?.Lift is { } lift)
            {
                if (!assigned || lift.Returning) continue;
                if (lift.Arrived && lift.LandingBattle != null)
                    yield return At(lift.Landing != null ? StrikeTarget.Landing : StrikeTarget.FieldArmy, mission.RegionId, g.Id);
                else if (lift.RoadRegion is { } surface)
                    yield return At(StrikeTarget.Column, surface, g.Id);
                else if (!lift.Arrived && lift.Loaded < lift.RequiredLoad(g.Personnel))
                    yield return At(StrikeTarget.Assembly, _terminals.GetValueOrDefault(lift.Terminal)?.RegionId ?? g.RegionId, g.Id);
                else if (lift.Mode == "port" && lift.Loaded >= lift.RequiredLoad(g.Personnel) &&
                    (lift.Onward == null || lift.Remaining > lift.Onward.Value.Length))
                {
                    var road = lift.Onward?.Length ?? 0;
                    var destination = Shore(mission.BattleId) ?? mission.RegionId;
                    var position = Position(lift.Terminal, lift.ReceivingTerminal, destination,
                        lift.Remaining - road, lift.VoyageDays - road, lift.Refuelling);
                    if (position == null) continue;
                    offshore |= position.To == coast && position.Progress == 1;
                    yield return At(StrikeTarget.Transport, position.To, g.Id) with { Position = position };
                }
                continue;
            }
            if (!assigned && !InArea(g.RegionId) &&
                !(FormationDeployments.StagingOpponent(g) is { } other && war.Opposes(id, other, date))) continue;
            yield return At(g.Movement != null ? StrikeTarget.Column :
                InArea(g.RegionId) ? StrikeTarget.FieldArmy : StrikeTarget.Assembly, g.RegionId, g.Id);
            if (g.Movement?.Mode is "Rail" or "Road" or "River") yield return At(StrikeTarget.TransportLink, g.RegionId);
        }

        if (coast != null && campaign != null && (campaign.Initiators.Contains(id) || id == campaign.Defender ||
            campaign.Engaged.Contains(id)))
        {
            if ((wing?.Surface ?? OverseasCalendar.Fleet(enemy, date)) > 0 && (offshore || roster.Any(g =>
                g.Branch == MilitaryBranch.Navy && g.Movement == null && g.Personnel > 0 &&
                _routes.Distance(g.RegionId, coast) <= 350))) yield return At(StrikeTarget.Fleet, coast);
            if (campaign.Site is { Pier: true } && campaign.Initiators.Contains(id)) yield return At(StrikeTarget.Pier, coast);
        }
        foreach (var area in enemy.DeploymentSupply?.Regions ?? [])
        {
            if (area.Warehouse is not { } depot) continue;
            var relevant = InArea(area.RegionId);
            if (relevant && depot.Stock.Tons > 0) yield return At(StrikeTarget.Depot, area.RegionId);
            // Offshore reserves keep their administrative warehouse at home.
            // Limit contacts to the largest shipment per route and third of a
            // voyage so long crossings do not crowd all other intelligence out.
            var loads = depot.OnRoute.Where(p => p.Afloat(date) && (p.Leg?.OffshoreCampaign is { } operation ?
                Shore(operation) != null : relevant || p.Shore != null && InArea(p.Shore)));
            foreach (var load in loads.GroupBy(p => (p.Leg?.Terminal, p.Leg?.ReceivingTerminal, p.Leg?.OffshoreCampaign,
                Stage: p.Leg is { } l ? 3 * (date.DayNumber - l.Departure.DayNumber) / l.SailingDays : 0))
                .Select(g => g.MaxBy(p => p.Cargo.Tons)!))
            {
                if (load.Leg is not { } leg) { yield return At(StrikeTarget.Convoy, area.RegionId); continue; }
                var left = leg.SailingDays - (date.DayNumber - leg.Departure.DayNumber);
                var destination = leg.OffshoreCampaign is { } dispatch ? Shore(dispatch)! : load.Shore ?? area.RegionId;
                var position = Position(leg.Terminal, leg.ReceivingTerminal, destination, left, leg.SailingDays);
                if (position != null) yield return At(StrikeTarget.Convoy, position.To) with
                { Position = position, Shipment = leg, Warehouse = area.RegionId };
            }
        }
        // A regional supply depot may exist independently of a field warehouse.
        // The ordinary contact identity merges both. No contents or special priority
        // are communicated to the other side.
        if (inventory != null)
            foreach (var store in inventory.Stores)
                if (!store.Blocked && store.Available + store.Sealed > 0 && InArea(store.RegionId))
                    yield return At(StrikeTarget.Depot, store.RegionId);
        foreach (var baseGroup in roster.Where(g => g.Movement == null && g.Personnel > 0 &&
            g.Branch is MilitaryBranch.Air or MilitaryBranch.Navy).DistinctBy(g => (g.RegionId, g.Branch)))
        {
            if (!_owners.ContainsKey(baseGroup.RegionId) || _owners[baseGroup.RegionId] != id ||
                !_routes.CanStation(baseGroup.Branch, baseGroup.RegionId)) continue;
            yield return At(baseGroup.Branch == MilitaryBranch.Air ? StrikeTarget.Airfield : StrikeTarget.Port, baseGroup.RegionId);
        }
    }

    private static string ContactKey(AirContact item) => item.Shipment is { } leg ?
        string.Create(CultureInfo.InvariantCulture, $"{item.Warehouse}/{leg.Terminal}/{leg.ReceivingTerminal}/{leg.Departure.DayNumber}/{leg.SailingDays}{leg.OffshoreCampaign}") :
        item.Formation ?? item.Region;

    private static (string War, string Enemy, StrikeTarget Target, string Key) Identity(AirContact item) =>
        (item.War, item.Enemy, item.Target, ContactKey(item));

    private double Draw(DateOnly date, string id, string purpose) =>
        RandomEventCalendar.Sample(scenario.EventSeed, date, id, purpose);

    // Retain the original observer/enemy/region/target/formation draw,
    // including the trailing separator when no formation was identified.
    internal static uint TargetKey(uint observer, AirContact contact)
    {
        var key = RandomEventCalendar.Append(observer, contact.Enemy);
        key = RandomEventCalendar.Append(RandomEventCalendar.Append(key, "/"), contact.Region);
        var name = (uint)contact.Target < TargetNames.Length ? TargetNames[(int)contact.Target] : contact.Target.ToString();
        key = RandomEventCalendar.Append(RandomEventCalendar.Append(key, "/"), name);
        return RandomEventCalendar.Append(RandomEventCalendar.Append(key, "/"), contact.Formation);
    }

    private static readonly uint ContactRoll = RandomEventCalendar.Hash("contact");
    private static readonly uint FalseRoll = RandomEventCalendar.Hash("misidentification");
    private static readonly string[] TargetNames = Enum.GetNames<StrikeTarget>();

    // Only the name of a random channel is constant. Keep last round's
    // channel numbers by exact target and scenario observer, never an
    // observation, its quality or the result of a dated roll.
    private readonly Dictionary<string, int> _observers = scenario.Countries
        .Select((c, i) => (c.Id, i)).ToDictionary(x => x.Id, x => x.i);
    private volatile Dictionary<(string War, string Enemy, StrikeTarget Target, string Key), uint[]>? _channels;

    internal readonly record struct Signal(AirContact Contact, string Key, uint[]? Channels, double Known,
        double Concealed, double Electronic, int FrontRegion);

    private const double FixedSiteAdvantage = .34;

    private static Signal SignalFor(AirContact item, string key, uint[]? channels, Wing enemy, DateOnly date, int frontRegion) =>
        new(item, key, channels, item.Target is StrikeTarget.Airfield or StrikeTarget.Port or StrikeTarget.Pier ? FixedSiteAdvantage : 0,
            item.Formation != null && enemy.Groups.GetValueOrDefault(item.Formation)?.DispersedUntil >= date ? .25 : 0,
            .18 * enemy.Tech.Electronic, frontRegion);

    private void Detect(DisputeState war, Wing wing, DateOnly date, Observations contacts)
    {
        var available = contacts.Available;
        var observer = _observers.GetValueOrDefault(wing.Id, -1);
        var prefix = RandomEventCalendar.Append(RandomEventCalendar.Append(RandomEventCalendar.Hash(war.Id), "/"), wing.Id);
        prefix = RandomEventCalendar.Append(prefix, "/");
        string? last = null;
        double confidence = 0;
        var patrol = .1 * Math.Min(1, wing.Fleet.PatrolAircraft / 6);
        uint enemy = 0;
        const int block = 64;
        Span<double> quality = stackalloc double[block];
        Span<double> known = stackalloc double[block];
        Span<double> concealed = stackalloc double[block];
        Span<double> electronic = stackalloc double[block];
        Span<uint> keys = stackalloc uint[block];
        for (int start = 0; start < available.Length; start += block)
        {
            var n = Math.Min(block, available.Length - start);
            for (int i = 0; i < n; i++)
            {
                ref readonly var signal = ref available[start + i];
                var item = signal.Contact;
                if (last != item.Enemy)
                {
                    last = item.Enemy;
                    confidence = .22 + .58 * (FieldOperations.Confidence(wing.Intelligence, last, date) / 100d) +
                        .28 * wing.Tech.Recon + .11 * wing.Support.Satellites + (wing.Warning > 0 ? .06 : 0);
                    enemy = RandomEventCalendar.Append(RandomEventCalendar.Append(prefix, last), "/");
                }
                quality[i] = confidence + (Maritime(item.Target) ? patrol : 0);
                known[i] = signal.Known;
                concealed[i] = signal.Concealed;
                electronic[i] = signal.Electronic;
                var channels = signal.Channels;
                var channel = channels != null && observer >= 0 ? Volatile.Read(ref channels[observer]) : 0;
                if (channel == 0)
                {
                    var type = RandomEventCalendar.Append(enemy, TargetNames[(int)item.Target]);
                    channel = RandomEventCalendar.Append(RandomEventCalendar.Append(type, "/"), signal.Key);
                    if (channels != null && observer >= 0) Volatile.Write(ref channels[observer], channel);
                }
                keys[i] = channel;
            }
            NumericBatch.Add(quality[..n], known[..n]);
            NumericBatch.Subtract(quality[..n], concealed[..n]);
            NumericBatch.Subtract(quality[..n], electronic[..n]);
            for (int i = 0; i < n; i++)
            {
                var reliability = Math.Clamp(quality[i], .06, .96);
                if (RandomEventCalendar.Roll(scenario.EventSeed, date, keys[i], ContactRoll) > reliability) continue;
                ref readonly var signal = ref available[start + i];
                contacts.Add(start + i, reliability,
                    RandomEventCalendar.Roll(scenario.EventSeed, date, keys[i], FalseRoll) < .22 * (1 - reliability),
                    signal.FrontRegion);
            }
        }
    }

    private static double Priority(AirContact item, DisputeState war, WarObjective? goal)
    {
        var close = item.Region == goal?.Region || item.Region == war.Campaign?.Site?.Region;
        var strategic = goal?.Goal switch
        {
            "Maritime dominance" => Maritime(item.Target),
            "Defend territory" => item.Target is StrikeTarget.Transport or StrikeTarget.Landing or StrikeTarget.Column,
            "Territorial control" or "Control passage" or CampaignAims.Annex or CampaignAims.Several or CampaignAims.Historic or
                CampaignAims.Partition or CampaignAims.Liberate => item.Target is StrikeTarget.FieldArmy or StrikeTarget.Depot or StrikeTarget.TransportLink,
            "Weaken opponent" => item.Target is StrikeTarget.Airfield or StrikeTarget.Port or StrikeTarget.Assembly,
            _ => false
        };
        return (close ? .22 : 0) + (strategic ? .42 : 0);
    }
}
