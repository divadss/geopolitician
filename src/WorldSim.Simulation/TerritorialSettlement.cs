using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A civil or military footprint does not transfer a legal title or a second set of tax accounts.
internal static class TerritorialSettlement
{
    internal static bool Reintegration(int seed, DateOnly date, string area, double autonomy, double support) =>
        RandomEventCalendar.Sample(seed, date, "autonomy-settlement", area) <
            Math.Clamp(.006 + (autonomy - .88) * .006 + (72 - support) * .0002, .001, .04);

    internal static WorldState Close(Scenario scenario, WorldState world)
    {
        if (world.Security is not { } security || world.Constitution?.Order is not { } order) return world;
        var date = world.Date;
        var previous = order.Zones.ToDictionary(z => z.Region);
        var zones = new Dictionary<string, ControlZone>();
        var status = order.Governments.ToDictionary(g => g.Id);
        var events = world.Events.ToBuilder();
        var administrators = (security.Administration ?? []).ToDictionary(a => a.RegionId);
        var occupied = (security.Occupations ?? []).ToDictionary(o => o.RegionId);
        // A durable peace permits a new vote. A government in exile can also return
        // immediately after liberation, without reopening a ratified cession.
        if (date.Month == 1)
        {
            foreach (var g in status.Values.Where(g => g.Status == "Dissolved" && date.Year - g.Since.Year >= 5))
            {
                var former = administrators.Values.Where(a => a.RecognizedTerritory == g.Id &&
                    a.Sovereign != null && a.Sovereign != g.Id && a.Administrator == a.Sovereign &&
                    !occupied.ContainsKey(a.RegionId) && !(security.ContestedControl ?? []).Any(d => d.RegionId == a.RegionId))
                    .GroupBy(a => a.Administrator).ToArray();
                foreach (var group in former)
                {
                    if (security.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null && d.Involves(group.Key))) continue;
                    var host = world.Countries.First(c => c.Id == group.Key);
                    var regions = group.Select(a => a.RegionId).ToHashSet();
                    double support = 100 - world.Regions.Where(r => regions.Contains(r.Id)).Average(r => r.Satisfaction);
                    if (support < 55 || host.Politics?.Power is not { Competition: > 45 } ||
                        RandomEventCalendar.Sample(scenario.EventSeed, date, "restoration/" + group.Key, g.Id) >= .02) continue;
                    foreach (var region in regions) administrators.Remove(region);
                    security = security with { Administration = [.. administrators.Values] };
                }
            }
        }
        var previousBuffers = security.BufferRegions ?? [];
        var movements = order.Movements.ToBuilder();
        var countries = world.Countries.ToBuilder();
        for (int i = 0; i < movements.Count; i++)
        {
            var m = movements[i];
            if (m.Phase == "Insurgency" && m.Sponsor != null)
            {
                var country = countries.FirstOrDefault(c => c.Id == m.Sponsor);
                if (country?.Budget is { Cash: > 0 } budget)
                {
                    var quote = world.Currencies.First(u => u.Id == scenario.Countries.First(c => c.Id == country.Id).CurrencyId).UnitsPerDollar;
                    var grant = Math.Min(.0001 * budget.Cash / quote, 1 + .02 * m.LocalRevenueUsd);
                    countries[countries.IndexOf(country)] = country with { Budget = budget with { Cash = budget.Cash - grant * quote } };
                    movements[i] = m with { FundingUsd = m.FundingUsd + grant };
                }
            }
            if (m.Control <= 0 || m.Phase == "Self-government" || m.Phase == "Accession") continue;
            Zone(m.Region, m.Parent, m.Id, m.Control / 100, m.Phase, m.Name, m.Phase == "Peace agreement", [m.Parent, m.Id]);
        }
        foreach (var war in security.Disputes.Where(d => d.WarSince != null && d.PeaceOn == null && d.DomesticOpposition == null))
        {
            foreach (var battle in war.Battles.Where(b => b.ClosedOn == null && Math.Abs(b.Score) > 0))
            {
                var winner = battle.Score > 0 ? war.SideA : war.SideB;
                var home = administrators.GetValueOrDefault(battle.RegionId)?.Sovereign ?? battle.Administrator;
                var buffer = battle.CeasefireUntil >= date;
                if (winner == home && !buffer) continue;
                Zone(battle.RegionId, home, winner, Math.Min(.99, Math.Abs(battle.Score) / 100),
                    buffer ? "Buffer zone" : "Front", null, buffer, [war.SideA, war.SideB]);
            }
        }
        foreach (var o in occupied.Values)
        {
            var days = date.DayNumber - o.Since.DayNumber;
            var earlier = previous.GetValueOrDefault(o.RegionId);
            var administration = days >= 365 && !o.Disrupted;
            bool annex = earlier?.Status == "Annexation claimed" && earlier.Controller == o.Controller ||
                days >= 730 && administration && date.Month == 1 && o.Resistance < .45 &&
                RandomEventCalendar.Sample(scenario.EventSeed, date, "annexation", o.RegionId) < .14;
            Zone(o.RegionId, o.Sovereign, o.Controller, Math.Clamp(1 - .35 * o.Resistance, .50, 1),
                annex ? "Annexation claimed" : administration ? "Local administration" : "Occupation",
                administration ? "Local council" : null, false, [o.Sovereign, o.Controller]);
            if (annex && earlier?.Status != "Annexation claimed")
                events.Add(new($"{date:yyyyMMdd}/annex/{o.RegionId}", "annexation_claim", date, o.Controller, o.RegionId,
                    "Unilateral territorial claim", "The occupying government claims sovereignty. Recognition remains disputed.",
                    null, PartnerCountryId: o.Sovereign));
        }
        foreach (var a in administrators.Values.Where(a => a.Administrator != (a.Sovereign ?? a.RecognizedTerritory) &&
            !occupied.ContainsKey(a.RegionId)))
            Zone(a.RegionId, a.Sovereign ?? a.RecognizedTerritory, a.Administrator, 1, "Civil administration",
                a.Administrator, date.DayNumber - a.EffectiveOn.DayNumber < 365, [a.RecognizedTerritory, a.Administrator]);
        foreach (var contest in security.ContestedControl ?? [])
        {
            var claims = contest.Claimants.ToImmutableArray();
            if (claims.Length < 2) continue;
            var legal = administrators.GetValueOrDefault(contest.RegionId)?.Sovereign ??
                scenario.Countries.First(c => c.Regions.Any(r => r.Id == contest.RegionId)).Id;
            Zone(contest.RegionId, legal, claims[0], 1d / claims.Length, "Contested", null, false, [legal, .. claims]);
        }
        if (occupied.Count > 0 || administrators.Count > 0 || order.Governments.Any(g => g.Lost))
        {
            var owners = ArmyFormations.RegionOwners(scenario);
            var legal = owners.ToDictionary(k => k.Key, k => administrators.GetValueOrDefault(k.Key)?.Sovereign ?? k.Value);
            var land = legal.ToLookup(k => k.Value, k => k.Key);
            foreach (var c in scenario.Countries)
            {
                var former = status.GetValueOrDefault(c.Id);
                bool gone = !land.Contains(c.Id);
                bool exile = !gone && land[c.Id].All(r => occupied.ContainsKey(r) && occupied[r].Controller != c.Id);
                if (!gone && !exile && former?.Lost != true) continue;
                var stage = gone ? "Dissolved" : exile ? "In exile" : "Restored";
                if (former?.Status == stage) continue;
                if (stage == "Restored" && former?.PreviousStatus is "Partial recognition" or "Unrecognized")
                    stage = former.PreviousStatus;
                var host = exile ? world.Countries.Where(p => p.Id != c.Id && land[p.Id].Any(r => !occupied.ContainsKey(r)) &&
                    !occupied.Values.Any(o => o.Sovereign == c.Id && o.Controller == p.Id))
                    .MaxBy(p => AccessModel.Affinity(scenario, world, p.Id, c.Id))?.Id : null;
                var identity = former ?? new PoliticalStatus(c.Id, c.Name, c.Flag, stage, date, null, null, []);
                status[c.Id] = identity with
                {
                    Status = stage,
                    Host = host,
                    Since = date,
                    PreviousStatus = gone || exile ? former?.Lost == true ? former.PreviousStatus : former?.Status : null,
                    ExiledOn = exile ? date : null,
                    UnitedNations = !gone && identity.UnitedNations
                };
                events.Add(new($"{date:yyyyMMdd}/continuity/{c.Id}", "constitutional_change", date, c.Id, null,
                    identity.Name + " · " + stage, "The territorial basis of government changed.", null, PartnerCountryId: host));
            }
        }
        var buffers = zones.Values.Where(z => z.Demilitarized).Select(z => z.Region).ToImmutableArray();
        if (!buffers.SequenceEqual(previousBuffers)) security = security with { BufferRegions = buffers };
        return world with
        {
            Countries = countries.ToImmutable(),
            Events = events.ToImmutable(),
            Security = security,
            Constitution = world.Constitution with { Order = new([.. status.Values], movements.ToImmutable(), [.. zones.Values]) }
        };

        void Zone(string region, string legal, string controller, double share, string stage, string? civil,
            bool buffer, ImmutableArray<string> claims)
        {
            var old = previous.GetValueOrDefault(region);
            zones[region] = new(region, legal, controller, share, old?.Controller == controller ? old.Since : date,
                stage, civil, buffer, [.. claims.Distinct()], date);
        }
    }
}
