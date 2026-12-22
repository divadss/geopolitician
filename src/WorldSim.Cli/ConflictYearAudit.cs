using WorldSim.Core;

namespace WorldSim.Cli;

// Count flows at their actual date. A mandate may lapse without any episode.
// As with DomainAudit the January 1 settlement closes the preceding year.
internal sealed class ConflictYearAudit
{
    private Dictionary<string, int> _events = new(), _domestic = new(), _international = new();
    private Dictionary<(string Id, DateOnly Since), Episode> _episodes = new();

    private sealed class Episode(DisputeState d, DateOnly first, string status)
    {
        public string Dispute { get; } = d.Id;
        public bool Domestic { get; } = d.DomesticOpposition != null;
        public DateOnly FirstContact { get; } = first;
        public string Status { get; } = status;
        public ContactKind Actions { get; } = d.Chronicle!.OpeningActions;
        public bool Acute { get; } = d.Politics?.Acute == true;
        public int Days { get; set; }
        public int PeakIntensity { get; set; }
        public int PeakFronts { get; set; }
        public int Participants { get; set; }
        public long Military { get; set; }
        public long Civilian { get; set; }
    }

    internal void Day(WorldState previous, WorldState world)
    {
        foreach (var e in world.Events)
            if (e.Type is "political_crisis" or "domestic_crisis" or "international_crisis" or "war_declared" or
                "reserve_callup" or "mandate_opened" or "war_mandate_expired" or "crisis_spreads" or "coalition_joined"
                or "war_entry" or "campaign_joined" or "war_opened" or "war_renewed")
                _events[e.Type] = _events.GetValueOrDefault(e.Type) + 1;

        var prior = previous.Security!.Disputes;
        foreach (var (index, d) in world.Security!.Disputes.Index())
        {
            if (d.Politics?.LastBlock is { } block && block.On == world.Date && d.WarSince != world.Date)
            {
                var reasons = d.DomesticOpposition == null ? _international : _domestic;
                reasons[block.Reason] = reasons.GetValueOrDefault(block.Reason) + 1;
            }
            if (d.Chronicle is not { FirstContact: { } first } h || d.PeaceOn < world.Date) continue;
            var old = index < prior.Length && prior[index].Id == d.Id ? prior[index] : prior.FirstOrDefault(x => x.Id == d.Id);
            var baseline = old?.WarSince == d.WarSince ? old?.Chronicle : null;
            var military = h.ServiceDeaths - (baseline?.ServiceDeaths ?? 0);
            var civilian = h.CivilDeaths - (baseline?.CivilDeaths ?? 0);
            if (h.LastContact != world.Date && military == 0 && civilian == 0) continue;
            if (!_episodes.TryGetValue((d.Id, first), out var row))
            {
                var opening = first == world.Date ? world.Events.FirstOrDefault(e =>
                    e.Type is "war_opened" or "war_renewed" && e.Id == $"{world.Date:yyyyMMdd}/contact-{d.Id}") : null;
                _episodes[(d.Id, first)] = row = new(d, first, opening?.Type ?? "ongoing");
            }
            if (h.LastContact == world.Date) row.Days++;
            row.PeakIntensity = Math.Max(row.PeakIntensity, h.Intensity);
            row.PeakFronts = Math.Max(row.PeakFronts, h.FrontDays - (baseline?.FrontDays ?? 0));
            row.Participants = Math.Max(row.Participants, Math.Max(2, h.Participants?.Length ?? 0));
            row.Military += military;
            row.Civilian += civilian;
        }
    }

    internal object CloseYear()
    {
        var result = new { events = _events, domesticBlocks = _domestic, internationalBlocks = _international, episodes = _episodes.Values.ToArray() };
        _events = new();
        _domestic = new();
        _international = new();
        _episodes = new();
        return result;
    }
}
