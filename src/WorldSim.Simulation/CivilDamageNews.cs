using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Fictional civil protection bulletins. No orders, locations of strikes or unit-level outcomes.
// The national estimate is spread over all regions in proportion to their opening capital.
internal sealed class CivilDamageNews(Scenario scenario)
{
    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(c => c.Id);
    private readonly HashSet<(string, string)> _maritime = (scenario.Security?.Disputes ?? [])
        .SelectMany(d => d.Fronts.Where(f => f.IncludesNavalEquipment).Select(f => (d.Id, f.RegionId))).ToHashSet();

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
            if (dispute.Campaign is { Engaged.IsEmpty: false } campaign && dispute.Initiator is { } origin)
            {
                var old = previous.Disputes.FirstOrDefault(d => d.Id == dispute.Id)?.Campaign;
                var sea = campaign.MaritimeDays > (old?.MaritimeDays ?? 0);
                foreach (var id in campaign.Engaged)
                {
                    var exposure = id == origin || id == campaign.Defender ? .035 : .0035;
                    if (!_countries.TryGetValue(id, out var country) ||
                        Draw($"{campaign.Id}/{id}") >= exposure || !published.Add(id)) continue;
                    var notice = Publish(dispute.Id, id, null, sea && Draw($"source/{campaign.Id}/{id}") < .5);
                    foreach (var region in country.Regions) yield return (region.Id, notice);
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
