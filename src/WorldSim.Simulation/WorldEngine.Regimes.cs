using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private readonly HashSet<string> _protectiveGuards;
    // Faction.Defection is a fraction of the local garrison. Summing those
    // fractions over districts made a small outpost count as a whole army.
    internal static double DefectionShare(DefenseState? force, IEnumerable<Faction> factions)
    {
        if (force?.ActivePersonnel is not > 0) return 0;
        var risk = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var group in factions)
            if (group.Host == force.CountryId && group.Defection > risk.GetValueOrDefault(group.Region))
                risk[group.Region] = Math.Min(1, group.Defection);
        if (risk.Count == 0) return 0;
        double present = 0, exposed = 0;
        foreach (var post in ArmyFormations.RegionalPersonnel(force))
        {
            present += post.Personnel;
            exposed += post.Personnel * risk.GetValueOrDefault(post.RegionId);
        }
        return exposed / Math.Max(present, force.ActivePersonnel.Value);
    }

    // The party that declared a coalition war can itself be invaded. Use the
    // local opponents and the sovereign of the battlefield, not the original
    // declaration or a contact report from another continent.
    internal static IEnumerable<(string Country, string Attacker, int Days)> LocalInvasions(
        DisputeState war, DateOnly date, Func<string, string> owner)
    {
        if (war.DomesticOpposition != null || war.WarSince == null || war.PeaceOn != null) yield break;
        foreach (var front in war.Battles)
        {
            if (!CoalitionSettlement.RecentEngagement(front, date))
            {
                // Older single-front battles can lack a field report. Only in
                // that case can the war's last contact be attributed locally.
                if (front.Line != null || war.Battles.Length != 1 || front.ClosedOn != null ||
                    front.CeasefireUntil != null || front.Suspended || front.ActiveDays == 0 ||
                    war.Chronicle?.LastContact is not { } last || date.DayNumber - last.DayNumber is < 0 or > 7)
                    continue;
            }
            var home = owner(front.RegionId);
            var a = front.LocalParties?.SideA ?? war.SideA;
            var b = front.LocalParties?.SideB ?? war.SideB;
            if ((home == a || home == b) && war.Opposes(a, b))
                yield return (home, home == a ? b : a, front.ActiveDays);
        }
    }

    // Use the same settled snapshot for all governments. Political contagion takes
    // at least one month and cannot depend on the ordering of countries.
    private WorldState CloseGovernments(WorldState world)
    {
        if (_scenario.Id != "world-2000" || world.Security is not { } security || world.Date.Day != 1) return world;
        var date = world.Date;
        var changed = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var defense = security.Defense.ToDictionary(f => f.CountryId);
        var occupations = (security.Occupations ?? []).Where(o => !o.Disrupted).ToLookup(o => o.Sovereign);
        var civil = (security.CivilConflicts ?? []).ToDictionary(c => c.CountryId);
        var unrest = security.Disputes.Where(d => d.DomesticOpposition != null && d.WarSince != null &&
            (d.PeaceOn == null || d.PeaceOn >= date.AddMonths(-1))).ToLookup(d => d.SideA);
        var foreign = security.Disputes.Where(d => d.WarSince != null && d.PeaceOn == null && d.DomesticOpposition == null)
            .SelectMany(d => LocalInvasions(d, date, Owner)).ToLookup(x => x.Country);
        var relations = BilateralDiplomacy.IndexDisputes(security.Disputes,
            _scenario.Security!.Disputes.Where(d => d.Modeled).Select(d => d.Id).ToHashSet());
        var policies = security.Geopolitics?.Policies.ToDictionary(p => p.Country);
        var groups = (security.Geopolitics?.Organizations ?? []).ToLookup(g => g.Host);
        var movements = (world.Constitution?.Order?.Movements ?? [])
            .Where(m => m.Phase == "Insurgency" || m.Control >= 5 && m.Phase is "Frozen" or "Peace agreement" or "Disarming")
            .ToLookup(m => m.Parent);
        var localFactions = (world.International?.Factions ?? []).Where(f => f.Control >= .35).ToLookup(f => f.Host);
        string Owner(string region) => world.Countries[_regionCountries[_regionIndex[region]]].Id;
        var neighbours = (_scenario.Security!.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing)
            .Select(l => (A: Owner(l.From), B: Owner(l.To))).Where(p => p.A != p.B)
            .SelectMany(d => new[] { (d.A, d.B), (d.B, d.A) }).Distinct().ToLookup(x => x.Item1, x => x.Item2);
        // Resolve a personal union once on the pre-review snapshot. Local
        // changes of government cannot trigger extra accessions abroad.
        var intelligence = (security.Intelligence ?? []).ToDictionary(x => x.CountryId, x => x.Quality);
        var campaigns = security.Disputes.Where(w => WarAccountability.Severe(w) &&
            (w.PeaceOn == null || w.PeaceOn.Value.AddMonths(18) >= date)).ToLookup(w => w.Initiator!);
        var households = CrownCalendar.Shared(world.Countries, _scenario.Countries, date, _scenario.EventSeed);
        var authorityRegions = AccountingRegions(security);
        var grants = new Dictionary<string, double>();
        Dictionary<string, long>? presence = null;
        Dictionary<string, long>? inCare = null;
        List<UnrestImpact>? losses = null;
        foreach (var (index, c) in world.Countries.Index())
        {
            if (c.Politics == null || c.Institutions?.HasState != true || c.Institutions.Government?.Reviewed == date) continue;
            var def = _scenario.Countries[index];
            var prior = c.Institutions.Government;
            var localWar = unrest[c.Id].MaxBy(d => d.Chronicle?.Days ?? 0);
            var invasion = foreign[c.Id].DefaultIfEmpty().MaxBy(x => x.Days);
            var control = occupations[c.Id].GroupBy(o => o.Controller)
                .Select(g => (Id: g.Key, Share: g.Sum(o => (double)_regions[_regionIndex[o.RegionId]].Population) /
                    Math.Max(1, def.Regions.Sum(r => (double)r.Population))))
                .DefaultIfEmpty().MaxBy(x => x.Share);
            var armed = groups[c.Id].Where(g => g.Rival == c.Id).MaxBy(g => g.Strength);
            var movement = movements[c.Id].Where(m => m.Phase == "Insurgency").MaxBy(m => m.Control);
            var insurgents = 0d;
            var defeated = false;
            var incumbent = PoliticalMonth.IncumbentId(c);
            var challenger = c.Politics.Parties.Where(p => p.Id != incumbent)
                .MaxBy(p => p.Support)?.Id;
            var sponsor = movement?.Sponsor ?? armed?.Patron;
            var funds = (movement?.FundingUsd ?? 0) + (armed?.FundingUsd ?? 0);
            var exposure = 0d;
            var coupWave = 0d;
            string? refuge = null;
            foreach (var id in neighbours[c.Id])
            {
                if (!_countryIndex.TryGetValue(id, out var other)) continue;
                var neighbour = world.Countries[other];
                if (neighbour.Institutions?.Government?.LastRevolt is { } revolt && revolt < date && revolt >= date.AddMonths(-12))
                    exposure += 1 - (date.DayNumber - revolt.DayNumber) / 400d;
                if (neighbour.Institutions?.Government?.LastCoup is { } coup && coup < date && coup >= date.AddMonths(-18))
                    coupWave += 1 - (date.DayNumber - coup.DayNumber) / 550d;
                if (neighbour.Institutions?.HasState != true || neighbour.Institutions.Government?.Suspended == true) continue;
                var relation = relations.GetValueOrDefault(BilateralDiplomacy.Key(id, c.Id));
                var opinion = relation?.SideA == id ? relation.AttitudeA : relation?.AttitudeB ?? 0;
                if (opinion >= 15) refuge ??= id;
                var aligned = neighbour.Politics?.Direction is { Power: > .45 } patron &&
                    c.Politics.Parties.FirstOrDefault(p => p.Id == challenger) is { } opposition &&
                    patron.ForeignPolicy.Distance(opposition.Program) < 14 && c.Politics.Direction is { } domestic &&
                    patron.Platform.Distance(domestic.Platform) > 25;
                if (sponsor != null || prior is not { Protest: >= 38 } || challenger == null || opinion > (aligned ? -12 : -35) ||
                    neighbour.Budget is not { Cash: > 0 } budget || policies?.GetValueOrDefault(id)?.Revisionism < 45 ||
                    RandomEventCalendar.Sample(_scenario.EventSeed, date, "political-grant", id + "/" + c.Id) > (aligned ? .28 : .14)) continue;
                var quote = world.Currencies[_countryCurrencies[other]].UnitsPerDollar;
                var grant = Math.Min(.5, Math.Max(0, .0001 * budget.GrantCapacity - grants.GetValueOrDefault(id)) / quote);
                if (grant <= 0) continue;
                grants[id] = grants.GetValueOrDefault(id) + grant * quote;
                sponsor = id;
                funds += grant;
            }
            // Established diaspora ties can also carry protest waves across sea borders.
            foreach (var link in c.Progress?.Diaspora ?? [])
            {
                if (link.Residents < 1000 || neighbours[c.Id].Contains(link.Host) ||
                    !_countryIndex.TryGetValue(link.Host, out var host)) continue;
                if (world.Countries[host].Institutions?.Government?.LastRevolt is { } uprising &&
                    uprising < date && uprising >= date.AddMonths(-12))
                    exposure += Math.Min(.5, 12 * link.Residents / Math.Max(1d, c.Development?.Observation.Population ?? 1)) *
                        (1 - (date.DayNumber - uprising.DayNumber) / 400d);
            }
            var factions = localFactions[c.Id];
            var strongest = factions.MaxBy(f => f.Control);
            var divided = strongest != null && factions.Any(f => f.Network != strongest.Network);
            var nationalForce = defense.GetValueOrDefault(c.Id);
            var defection = strongest == null ? 0 : DefectionShare(nationalForce, factions);
            ImmutableArray<RegionalClaim> claims = [];
            if (strongest != null || movements.Contains(c.Id) || localWar != null || occupations.Contains(c.Id))
            {
                var local = ImmutableArray.CreateBuilder<RegionalClaim>();
                foreach (var occupation in occupations[c.Id])
                    local.Add(new(occupation.RegionId, occupation.Controller, 1, LocalRule.Foreign));
                var lastMonth = date.AddMonths(-1);
                foreach (var episode in unrest[c.Id])
                    foreach (var front in episode.Battles)
                    {
                        if (front.ActiveDays == 0 || front.ClosedOn < lastMonth) continue;
                        insurgents = Math.Max(insurgents, -front.Score);
                        defeated |= episode == localWar && movement == null && strongest == null &&
                            front.Score <= -99 && front.ClosedOn >= lastMonth;
                        local.Add(new(front.RegionId, episode.DomesticOpposition!.Id,
                            Math.Clamp(-front.Score / 100, 0, 1), LocalRule.Rival,
                            Fighting: front.ClosedOn >= lastMonth || front.CeasefireUntil == null && !front.Suspended));
                    }
                foreach (var group in factions)
                    local.Add(new(group.Region, group.Network, group.Control, LocalRule.Rival,
                        group.RecognizedBy == null ? 0 : 25));
                foreach (var regional in movements[c.Id])
                    local.Add(new(regional.Region, regional.Id, regional.Control / 100, LocalRule.Rival,
                        regional.Sponsor == null ? 0 : 15, Fighting: regional.Phase == "Insurgency"));
                claims = local.DrainToImmutable();
            }
            var crown = (prior?.Charter ?? (prior?.NewConstitution == true ? null : def.Charter))?.Crown;
            var shared = crown?.SharedHouse is { } house ? households.GetValueOrDefault(house) : null;
            DateOnly? accession = null;
            if (crown?.LinkedOffice is { } linkedCountry && _countryIndex.TryGetValue(linkedCountry, out var partner))
            {
                var foreignHead = world.Countries[partner];
                var order = foreignHead.Institutions?.Government;
                if (foreignHead.Institutions?.HasState == true && order?.Suspended != true)
                    accession = order?.Presidency?.Since ?? order?.Indirect?.Since ?? order?.Crown?.Acceded ??
                        foreignHead.ExecutiveCycle?.Officeholder.TermStarted ??
                        foreignHead.ParliamentaryOffices?.HeadOfState.InOfficeSince ?? foreignHead.NationalOffice?.InOfficeSince;
            }
            double need = 0, affected = 0;
            var known = false;
            var disaster = false;
            var governed = authorityRegions?[index] ?? _countryRegions[index].RegionIndexes;
            var exposed = prior?.Protest >= 30 || governed.Any(i =>
                world.Regions[i].Community?.Resilience is { Unrest: >= .65, Months: >= 2 });
            ImmutableArray<UnrestSignal>.Builder? districts = null;
            foreach (var region in governed)
            {
                var row = world.Regions[region];
                var unrestLevel = row.Community?.Resilience;
                if (exposed &&
                    !occupations[c.Id].Any(x => x.RegionId == row.Id))
                {
                    presence ??= DisplacementLedger.PresenceChanges(security, world.Migration);
                    inCare ??= (security.CivilianCasualties ?? []).ToDictionary(x => x.RegionId, x => x.AwaitingCare);
                    var residents = _regions[region].Population + presence.GetValueOrDefault(row.Id) - inCare.GetValueOrDefault(row.Id);
                    (districts ??= ImmutableArray.CreateBuilder<UnrestSignal>()).Add(new(row.Id, Math.Max(0, residents),
                        unrestLevel?.Unrest ?? 0, unrestLevel?.Tension ?? 0, unrestLevel?.Months ?? 0));
                }
                disaster |= world.Regions[region].Hazard is { Damage: > .05 } or { Homeless: > 50000 } or { Water: > .4 };
                if (world.Regions[region].Accounts?.Food is not { Demand: > 0 } food) continue;
                need += food.Demand;
                if (food.Nutrition is not { Stage: >= 4, Months: >= 2 } nutrition) continue;
                affected += food.Demand;
                known |= nutrition.ReportedStage >= 4 || nutrition.Months >= 5;
            }
            var backlash = 0d;
            foreach (var war in campaigns[c.Id])
                if (war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == c.Id) is { } mandate &&
                    mandate.Term == c.GovernmentTerm)
                    backlash = Math.Max(backlash, WarAccountability.DefeatPressure(war, mandate, date));
            // Open systems can express dissent through the ballot box. In a closed
            // regime the existing officer and security service reviews absorb more of it.
            backlash *= 1 - .007 * c.Institutions.Practice.Axes.Competition;
            var backing = new PoliticalSignals(!_protectiveGuards.Contains(c.Id) && nationalForce?.ActivePersonnel > 0,
                Math.Min(2, exposure), claims.Any(x => x.Rule == LocalRule.Rival && x.Fighting),
                Math.Max(Math.Max(insurgents, movement?.Control ?? 0), 100 * (strongest?.Control ?? 0)), defeated, control.Id ?? invasion.Attacker,
                Math.Min(1, control.Share), invasion.Days >= 15,
                sponsor ?? strongest?.RecognizedBy, funds, movement?.Id ?? strongest?.Network ?? localWar?.DomesticOpposition?.Id ?? armed?.Id ?? challenger,
                refuge, civil.GetValueOrDefault(c.Id), Parameters(date.AddMonths(-1)), Math.Min(2, coupWave + (c.Bureau?.Subversion ?? 0) / 20d), defection, divided, shared, accession,
                c.Bureau?.Skills?.Counter ?? intelligence.GetValueOrDefault(c.Id), claims, need > 0 ? affected / need : 0, known, nationalForce, _capitalRegions, backlash, disaster, districts?.DrainToImmutable() ?? []);
            changed[index] = RegimeCalendar.Review(def, c, backing, date, _scenario.EventSeed, events);
            if (changed[index].PublicOrder?.Last is { } report && report.On == date)
                foreach (var impact in report.Impacts)
                    if (impact.Injuries + impact.Deaths > 0) (losses ??= []).Add(impact);
        }
        foreach (var (donor, amount) in grants)
        {
            var index = _countryIndex[donor];
            var c = changed[index];
            changed[index] = c.PayGrant(amount);
        }
        var countries = changed.ToImmutable();
        if (losses != null) security = ApplyUnrestLosses(security, losses);
        security = SecurityModel?.GovernmentsSettled(security, countries, date, events) ?? security;
        return world with { Countries = countries, Security = security, Events = events.ToImmutable() };
    }

    internal static SecurityState ApplyUnrestLosses(SecurityState security, IEnumerable<UnrestImpact> impacts)
    {
        var ledger = (security.CivilianCasualties ?? []).ToDictionary(x => x.RegionId);
        var care = (security.CivilianImpacts ?? []).ToDictionary(x => x.RegionId);
        foreach (var impact in impacts)
        {
            var id = impact.Region;
            var old = ledger.GetValueOrDefault(id) ?? new CivilianCasualtyLedger(id);
            ledger[id] = old with
            {
                Deaths = old.Deaths + impact.Deaths,
                Injuries = old.Injuries + impact.Injuries,
                AwaitingCare = old.AwaitingCare + impact.Injuries,
                DeathsThisMonth = old.DeathsThisMonth + impact.Deaths,
                InjuriesThisMonth = old.InjuriesThisMonth + impact.Injuries
            };
            care.TryAdd(id, new(id, 0, []));
        }
        return security with { CivilianCasualties = [.. ledger.Values], CivilianImpacts = [.. care.Values] };
    }
}
