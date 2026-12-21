using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Fictional civil protection bulletins. No orders, locations of strikes or unit-level outcomes.
// A single bulletin affects only its own region.
internal sealed class CivilDamageNews(Scenario scenario)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(c => c.Id);
    private readonly HashSet<(string, string)> _maritime = (scenario.Security?.Disputes ?? [])
        .SelectMany(d => d.Fronts.Where(f => f.IncludesNavalEquipment).Select(f => (d.Id, f.RegionId))).ToHashSet();

    // Older saves and inland expeditions may have no mapped destination.
    internal static string Hub(Scenario scenario, CountryDefinition country, IReadOnlyDictionary<string, string> owners, bool sea) =>
        (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == (sea ? "port" : "airport") &&
            owners.GetValueOrDefault(t.RegionId) == country.Id).OrderByDescending(t => t.MonthlyCapacity.Passengers)
            .ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault()?.RegionId ?? country.Regions.MaxBy(r => r.Population)!.Id;

    internal IEnumerable<(string Region, CivilDamageReport Notice)> Read(SecurityState state, SecurityState previous,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!scenario.GlobalCalibration) yield break;
        var active = state.BattleUpdates.Where(b => b.Date == date && b.Intensity > BattleIntensity.Quiet)
            .Select(b => b.BattleId).ToHashSet();
        var published = new HashSet<string>();
        double Draw(string key) => RandomEventCalendar.Sample(scenario.EventSeed, date, "civil-damage", key);
        foreach (var dispute in state.Disputes)
        {
            if (dispute.WarSince is null || dispute.PeaceOn != null) continue;
            if (dispute.Campaign is { Engaged.IsEmpty: false, Theatre: null } campaign && dispute.Initiator is { } origin)
            {
                var old = previous.Disputes.FirstOrDefault(d => d.Id == dispute.Id)?.Campaign;
                var sea = campaign.MaritimeDays > (old?.MaritimeDays ?? 0);
                foreach (var id in campaign.Engaged)
                {
                    var exposure = id == origin || id == campaign.Defender ? .035 : .0035;
                    if (!_countries.TryGetValue(id, out var country) ||
                        Draw($"{campaign.Id}/{id}") >= exposure || !published.Add(id)) continue;
                    var region = campaign.Destination ?? Hub(scenario, country, _owners, sea);
                    if (!country.Regions.Any(r => r.Id == region)) continue;
                    yield return (region, Publish(dispute.Id, id, region, sea && Draw($"source/{campaign.Id}/{id}") < .5));
                }
            }
            foreach (var battle in dispute.Battles)
            {
                if (!active.Contains(battle.Id) || !_maritime.Contains((dispute.Id, battle.RegionId)) ||
                    Draw(battle.Id) >= .02 || !published.Add(battle.RegionId)) continue;
                var country = _countries.Values.First(c => c.Regions.Any(r => r.Id == battle.RegionId));
                yield return (battle.RegionId, Publish(dispute.Id, country.Id, battle.RegionId, true));
            }
        }

        CivilDamageReport Publish(string dispute, string country, string? region, bool sea)
        {
            var source = sea ? "sea" : "air";
            var type = $"civil_damage_{source}";
            var id = $"{date:yyyyMMdd}/{type}/{region ?? country}";
            events.Add(new(id, type, date, country, region,
                sea ? "Civil damage after naval bombardment" : "Civil damage after an air raid",
                "Civil authorities reported disruption to infrastructure. The loss is included in the monthly regional accounts.", null));
            return new(date, dispute, source, id);
        }
    }
}
