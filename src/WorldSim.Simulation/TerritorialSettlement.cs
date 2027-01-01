using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A civil or military footprint does not transfer a legal title or a second set of tax accounts.
internal static class TerritorialSettlement
{
    internal static bool Reintegration(int seed, DateOnly date, string area, double autonomy, double support) =>
        RandomEventCalendar.Sample(seed, date, "autonomy-settlement", area) <
            Math.Clamp(.006 + (autonomy - .88) * .006 + (72 - support) * .0002, .001, .04);

    private static bool CanAnnex(Scenario scenario, WorldState world, RegionalMovement m, RegionalRivalry offer)
    {
        if (m.Phase is not ("Frozen" or "Insurgency") || m.Support < 65 || m.Control < 75 || m.Years < 2 ||
            offer.HybridMonths < 6 || offer.Pressure < 25 || offer.Actor == m.Parent) return false;
        var security = world.Security!;
        var actor = offer.Actor;
        var order = world.Constitution!.Order!;
        var parent = world.Countries.First(c => c.Id == m.Parent);
        var home = scenario.Countries.First(c => c.Id == m.Parent);
        var claimant = world.Countries.First(c => c.Id == actor);
        if (parent.Politics?.Power is not ({ Stability: < 34 } or { Legitimacy: < 28 }) ||
            claimant.GovernmentSupport < 45 || claimant.Budget?.Cash is not > 0 ||
            security.Geopolitics!.Policies.FirstOrDefault(p => p.Country == actor)?.Revisionism is not >= 60 ||
            security.Defense.FirstOrDefault(f => f.CountryId == actor) is not { ActivePersonnel: > 0 } or
            { Governance.CanAuthorize: false } ||
            order.Status(actor)?.Lost == true || order.Status(m.Parent)?.Lost == true ||
            world.Constitution.Federations.Any(f => f.Members.Contains(actor) || f.Members.Contains(m.Parent)) ||
            (security.DefensePacts ?? []).Any(p => p.DissolvedOn == null && p.Members.Contains(actor) && p.Members.Contains(m.Parent)) ||
            security.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null &&
                (d.Involves(actor) || d.Involves(m.Parent))) ||
            !home.Regions.Any(r => r.Id == m.Region) || home.Regions.MaxBy(r => r.Population)?.Id == m.Region ||
            !home.Regions.Any(r => r.Id != m.Region && !(security.Administration ?? []).Any(a => a.RegionId == r.Id) &&
                !(security.Occupations ?? []).Any(o => o.RegionId == r.Id) &&
                !world.Constitution.States.Any(s => s.Parent == m.Parent && s.Regions.Contains(r.Id)))) return false;
        var tie = HistoricalInterest.World2000.Any(h => h.Actor == actor && h.Region == m.Region &&
            (h.Claim > 0 || h.Memory >= .5));
        if (!tie && m.Partner != actor && (m.FundingUsd <= 0 || m.Memory < .5)) return false;
        var land = scenario.Countries.First(c => c.Id == actor).Regions.Select(r => r.Id).ToHashSet();
        var adjacent = (scenario.Security?.FormationNetwork?.Links ?? []).Any(l => !l.SeaCrossing &&
            (l.From == m.Region && land.Contains(l.To) || l.To == m.Region && land.Contains(l.From)));
        var nearby = security.Stations?.Agreements.Any(a => a.Guest == actor && a.Host == m.Parent &&
            a.Region == m.Region && a.Ended == null && a.From <= world.Date && a.Until >= world.Date) == true;
        return (adjacent || nearby && offer.BaseValue > 0) &&
            RandomEventCalendar.Sample(scenario.EventSeed, world.Date, "unilateral-annexation", m.Region) < .02;
    }

    internal static WorldState Close(Scenario scenario, WorldState world)
    {
        if (world.Security is not { } security) return world;
        // A war can settle before the first annual constitutional review.
        if (world.Constitution?.Order == null && security.Administration?.Any(a => a.ResidualResistance > 0) == true)
            world = world with { Constitution = (world.Constitution ?? new([], [], [])) with { Order = TerritorialOrder.Empty } };
        if (world.Constitution?.Order is not { } order) return world;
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
        var offers = (security.Geopolitics?.Rivalries ?? []).Where(r => r.Sponsoring && r.Region != null)
            .ToDictionary(r => (r.Target, r.Region!));
        var transferred = new HashSet<string>();
        for (int i = 0; i < movements.Count; i++)
        {
            var m = movements[i];
            var offer = offers.GetValueOrDefault((m.Parent, m.Region));
            if (security.Geopolitics != null)
            {
                if (m.Phase is not ("Insurgency" or "Frozen" or "Petition" or "Autonomy") ||
                    administrators.ContainsKey(m.Region) || occupied.ContainsKey(m.Region) ||
                    (security.ContestedControl ?? []).Any(c => c.RegionId == m.Region) ||
                    previousBuffers.Contains(m.Region) || previous.GetValueOrDefault(m.Region)?.Demilitarized == true ||
                    world.Constitution.States.Any(s => s.Parent == m.Parent && s.Regions.Contains(m.Region))) offer = null;
                movements[i] = m = m with { Sponsor = offer?.Actor };
            }
            if (offer != null && !transferred.Contains(m.Parent) && CanAnnex(scenario, world, m, offer))
            {
                // Civil accounts change hands once. International title remains with the parent.
                administrators[m.Region] = new(m.Region, m.Parent, offer.Actor, offer.Actor,
                    "unilateral-" + m.Region, date, "Unilateral territorial claim", m.Parent);
                security = security with { Administration = [.. administrators.Values] };
                transferred.Add(m.Parent);
                movements.RemoveAt(i--);
                events.Add(new($"{date:yyyyMMdd}/annex/{m.Region}", "annexation_claim", date, offer.Actor, m.Region,
                    "Unilateral territorial claim", "Regional control changed without a declaration of war. Sovereignty remains disputed.",
                    null, PartnerCountryId: m.Parent));
                continue;
            }
            if ((offer != null || m.Phase == "Insurgency") && m.Sponsor != null)
            {
                var country = countries.FirstOrDefault(c => c.Id == m.Sponsor);
                if (country?.Budget is { Cash: > 0 } budget)
                {
                    var quote = world.Currencies.First(u => u.Id == scenario.Countries.First(c => c.Id == country.Id).CurrencyId).UnitsPerDollar;
                    var grant = Math.Min(.0001 * budget.GrantCapacity / quote, 1 + .02 * m.LocalRevenueUsd);
                    countries[countries.IndexOf(country)] = country.PayGrant(grant * quote);
                    movements[i] = m with { FundingUsd = m.FundingUsd + grant };
                }
            }
            if (m.Control <= 0 || m.Phase == "Self-government" || m.Phase == "Accession") continue;
            Zone(m.Region, m.Parent, m.Id, m.Control / 100, m.Phase, m.Name, m.Phase == "Peace agreement", [m.Parent, m.Id]);
        }
        foreach (var war in security.Disputes)
        {
            if (war.PeaceOn == null || war.Chronicle?.Agreement is not { BufferRegions: { } buffer } peace ||
                peace.DemilitarizedUntil is not { } until || until <= date) continue;
            foreach (var region in buffer)
            {
                if (occupied.ContainsKey(region) || zones.ContainsKey(region) ||
                    security.Disputes.Any(w => w.PeaceOn == null && w.WarSince != null &&
                        w.Battles.Any(b => b.RegionId == region && b.ClosedOn == null))) continue;
                var home = administrators.GetValueOrDefault(region)?.Sovereign ??
                    war.Battles.FirstOrDefault(b => b.RegionId == region)?.Administrator;
                if (home != null) Zone(region, home, home, 0, "Buffer zone", null, true, [war.SideA, war.SideB]);
            }
        }
        foreach (var war in security.Disputes.Where(d => d.WarSince != null && d.PeaceOn == null && d.DomesticOpposition == null))
        {
            foreach (var battle in war.Battles.Where(b => b.ClosedOn == null && (b.Line != null || Math.Abs(b.Score) > 0)))
            {
                var home = administrators.GetValueOrDefault(battle.RegionId)?.Sovereign ?? battle.Administrator;
                var winner = battle.Line != null ? (home == war.SideA ? war.SideB : war.SideA) :
                    battle.Score > 0 ? war.SideA : war.SideB;
                var control = battle.Line is { } line ? (home == war.SideA ? line.ControlB : line.ControlA) :
                    Math.Abs(battle.Score) / 100;
                if (control <= 0 || occupied.ContainsKey(battle.RegionId)) continue;
                var buffer = battle.CeasefireUntil >= date;
                if (winner == home && !buffer) continue;
                Zone(battle.RegionId, home, winner, Math.Min(.99, control),
                    buffer ? "Buffer zone" : "Front", null, buffer, [war.SideA, war.SideB]);
            }
        }
        foreach (var o in occupied.Values)
        {
            var days = date.DayNumber - o.Since.DayNumber;
            var earlier = previous.GetValueOrDefault(o.RegionId);
            var administration = days >= 365 && !o.Disrupted && o.Resistance < .6;
            bool annex = earlier?.Status == "Annexation claimed" && earlier.Controller == o.Controller ||
                days >= 730 && administration && date.Month == 1 && o.Resistance < .45 &&
                RandomEventCalendar.Sample(scenario.EventSeed, date, "annexation", o.RegionId) < .14;
            Zone(o.RegionId, o.Sovereign, o.Controller, Math.Clamp(1 - .35 * o.Resistance, .50, 1),
                annex ? "Annexation claimed" : administration ? "Local administration" : o.Disrupted || o.Resistance >= .6 ? "Contested" : "Occupation",
                administration ? "Local council" : null, false, [o.Sovereign, o.Controller]);
            if (annex && earlier?.Status != "Annexation claimed")
                events.Add(new($"{date:yyyyMMdd}/annex/{o.RegionId}", "annexation_claim", date, o.Controller, o.RegionId,
                    "Unilateral territorial claim", "The occupying government claims sovereignty. Recognition remains disputed.",
                    null, PartnerCountryId: o.Sovereign));
        }
        foreach (var a in administrators.Values.Where(a => a.Administrator != (a.Sovereign ?? a.RecognizedTerritory) &&
            !occupied.ContainsKey(a.RegionId)))
        {
            var unilateral = a.Unilateral;
            Zone(a.RegionId, a.Sovereign ?? a.RecognizedTerritory, a.Administrator, 1,
                unilateral ? "Annexation claimed" : "Civil administration", a.Administrator,
                !unilateral && date.DayNumber - a.EffectiveOn.DayNumber < 365, [a.RecognizedTerritory, a.Administrator]);
        }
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
            Constitution = world.Constitution with
            {
                Order = order with
                {
                    Governments = [.. status.Values],
                    Movements = movements.ToImmutable(),
                    Zones = [.. zones.Values]
                }
            }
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
