using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal static OrganizedOpposition? OpeningOpposition(CountryDefinition definition, CountryState country)
    {
        if (definition.Authority?.Opposition is not { } rival ||
            country.Institutions?.Government is { NewConstitution: true } or { Suspended: true } or { LastRevolt: not null } ||
            country.Institutions?.Government is { } order && order.Authority != definition.Authority.Regime)
            return null;
        var affiliation = country.NationalOffice?.Affiliation ?? country.ParliamentaryOffices?.HeadOfGovernment.Affiliation ??
            definition.Affiliations?.Leader;
        return affiliation == rival.Incumbent ? rival : null;
    }

    // Close only the month just completed. Today's new contacts belong to next month's accounts.
    private WorldState CloseCivilConflicts(WorldState opening, WorldState world)
    {
        if (_scenario.Id != "world-2000" || opening.Security is not { } prior || world.Security is not { } security)
            return world;
        var date = world.Date;
        var previous = prior.CivilConflicts ?? [];
        var hosts = prior.Disputes.Where(d => d.Campaign is { Operation: null } && d.Chronicle?.FirstContact != null &&
            (d.PeaceOn == null || d.PeaceOn >= date.AddMonths(-1))).ToLookup(d => d.Campaign!.Defender);
        if (hosts.Count == 0 && previous.All(c => c.ResolvedOn != null)) return world;
        // A confirmed raid can disrupt local administration even without a ground front.
        // Match the war as well as the region and never count two reports on the same day twice.
        var contacts = (prior.CivilianImpacts ?? []).Where(i => i.Reports != null)
            .ToDictionary(i => i.RegionId, i => i.Reports!.Value.Where(r =>
                r.On >= date.AddMonths(-1) && r.On < date && r.Source is "civil" or "air" or "sea").ToArray());
        var events = world.Events.ToBuilder();
        var countries = world.Countries.ToBuilder();
        var conflicts = previous.ToDictionary(c => c.CountryId);
        var territory = (security.Administration ?? []).ToDictionary(a => a.RegionId);
        var occupied = (security.Occupations ?? []).ToDictionary(o => o.RegionId);
        foreach (var id in hosts.Select(g => g.Key).Union(previous.Where(c => c.ResolvedOn == null)
            .Select(c => c.CountryId)).Order(StringComparer.Ordinal))
        {
            var old = conflicts.GetValueOrDefault(id);
            if (old?.AsOf >= date || !_countryIndex.TryGetValue(id, out var index)) continue;
            var host = countries[index];
            var definition = _scenario.Countries[index];
            var war = hosts[id].OrderByDescending(d => d.PeaceOn == null)
                .ThenBy(d => d.WarSince).ThenBy(d => d.Id, StringComparer.Ordinal).FirstOrDefault();
            var active = war != null && security.Disputes.Any(d => d.Campaign?.Defender == id && d.PeaceOn == null);
            var locals = territory.Count == 0 ? definition.Regions.ToArray() : _regions.Where((r, i) =>
                (territory.GetValueOrDefault(r.Id)?.Sovereign ?? _scenario.Countries[_regionCountries[i]].Id) == id).ToArray();
            if (locals.Length == 0) continue;
            var people = locals.ToDictionary(r => r.Id, r => r.Population);
            int AffectedDays(string region) => contacts.TryGetValue(region, out var reports)
                ? reports.Where(r => r.DisputeId == war?.Id).Select(r => r.On).Distinct().Count() : 0;
            var intensity = locals.Max(r => AffectedDays(r.Id));
            if ((old == null || old.ResolvedOn != null) && (war == null || intensity == 0)) continue;

            var politics = host.Politics?.Power;
            var domestic = security.Disputes.FirstOrDefault(d => d.SideA == id && d.DomesticOpposition != null &&
                d.WarSince != null && d.PeaceOn == null);
            var alliance = OpeningOpposition(definition, host);
            var organized = alliance != null || domestic != null;
            var start = old == null || old.ResolvedOn != null;
            if (start)
            {
                var name = alliance?.Movement ?? domestic?.DomesticOpposition?.Name ?? "Regional opposition";
                old = new(id, war!.ActiveWarId ?? war.Id, war.Initiator!, date, date.AddDays(-1), name,
                    organized ? CivilTransition.Change : CivilTransition.Limited, alliance?.Recognition ?? (organized ? 50 : 75),
                    0, CivilTransition.Active, [], 0, 0);
            }
            var current = old!;
            if (war is { PeaceOn: null, Initiator: { } sponsor } && current.WarId != (war.ActiveWarId ?? war.Id))
                current = current with { WarId = war.ActiveWarId ?? war.Id, Sponsor = sponsor };
            var former = current.Regions.ToDictionary(r => r.RegionId);
            double Draw(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, date, "civil-transition", id + "/" + key) - .5;
            var finances = host.Budget is { } budget
                ? 100 * Math.Clamp(1 - budget.PaymentArrears / Math.Max(1, budget.Revenue), 0, 1) : 50;
            var conditions = new CivilConditions(host.Institutions?.HasState == false ? 0 : host.Society?.Administration ?? 50,
                politics?.Loyalty ?? 50, host.GovernmentSupport, finances,
                100 * locals.Average(r => world.Regions[_regionIndex[r.Id]].HealthCoverage),
                politics?.Corruption ?? 50, politics?.Competition ?? 50,
                100 * locals.Average(r => world.Regions[_regionIndex[r.Id]].Employment));
            var areas = ImmutableArray.CreateBuilder<LocalAuthority>(locals.Length);
            foreach (var region in locals)
            {
                var r = world.Regions[_regionIndex[region.Id]];
                var last = former.GetValueOrDefault(r.Id);
                var foreign = occupied.ContainsKey(r.Id) ||
                    territory.TryGetValue(r.Id, out var mandate) && mandate.Administrator != id ? 100d : 0;
                var burden = AffectedDays(r.Id);
                var confidence = Math.Clamp(.55 * host.GovernmentSupport + .45 * r.Satisfaction -
                    (last?.Intensity ?? 0) * .3 - 25 * Nutrition.Risk(r), 0, 100);
                var services = 100 * Math.Clamp(1 - (r.Infrastructure?.CapitalShare ?? 0), 0, 1);
                var local = new LocalAuthority(r.Id, last?.Opposition ?? alliance?.Control ??
                    domestic?.DomesticOpposition?.PublicSupport * .5 ?? 0, foreign, confidence,
                    last?.Administration ?? conditions.Administration,
                    Math.Clamp((host.Safety?.SenseOfSafety ?? 50) - 3 * burden, 0, 100),
                    services, last?.Intensity ?? 0);
                areas.Add(CivilTransition.Review(local, conditions, Math.Min(75, 12 * burden), current.Recognition,
                    organized, current.TransferOn != null, 10 * Draw(r.Id)));
            }
            var result = CivilTransition.Settle(current, date, conditions, areas.MoveToImmutable(), people, active,
                politics != null && host.Institutions?.HasState == true && host.ElectionCycle?.ReviewOn == null,
                10 * Draw("politics"));
            if (result.TransferOn == date)
            {
                var outgoing = host.NationalOffice?.Affiliation ?? definition.Affiliations?.Leader ?? politics!.Pillar;
                result = result with { FormerGovernment = outgoing, Opposition = outgoing, Objective = CivilTransition.Stabilize };
                countries[index] = TransferGovernment(host, definition, date, CivilTransition.Interim);
            }
            else if (result.RestorationOn == date)
            {
                countries[index] = TransferGovernment(host, definition, date, current.Opposition);
                result = result with { Opposition = "Regional opposition", Objective = "Preserve civil authority" };
            }
            else if (result.ResolvedOn == date && host.NationalOffice is { Affiliation: CivilTransition.Interim } office &&
                host.Politics is { } life)
            {
                // A national caretaker becomes a civilian administration without another succession.
                // Elected offices retain their acting status until their own constitutional review.
                countries[index] = host with
                {
                    NationalOffice = office with { Affiliation = CivilTransition.Civilian },
                    Politics = life with
                    {
                        Agreement = CivilTransition.Civilian,
                        Power = life.Power with { Pillar = CivilTransition.Civilian, Regime = CivilTransition.Civilian }
                    }
                };
            }
            if (start || result.Phase != current.Phase)
            {
                var type = result.TransferOn == date || result.RestorationOn == date ? "civil_transfer" : "civil_conflict_phase";
                events.Add(new($"{date:yyyyMMdd}/{type}/{id}", type, date, id, null,
                    result.Phase, result.TransferOn == date ? "A domestic interim administration assumed office." :
                        "Civil authorities reviewed regional control and public services.",
                    result.WarId, PartnerCountryId: result.Sponsor));
            }
            conflicts[id] = result;
        }
        return world with
        {
            Countries = countries.ToImmutable(),
            Events = events.ToImmutable(),
            Security = security with { CivilConflicts = conflicts.Count == 0 ? null : [.. conflicts.Values] }
        };
    }

    private static CountryState TransferGovernment(CountryState host, CountryDefinition definition, DateOnly date, string authority)
    {
        var life = host.Politics!;
        var outgoing = life.Power.Leader.Name;
        var name = definition.Leadership?.NameFor(date, authority, outgoing) ??
            LeadershipProfile.OfficeKey(date, authority, outgoing);
        var internalOffice = host.NationalOffice != null || definition.Leadership?.SeparateOffice == true ||
            host.ExecutiveCycle == null && host.ParliamentaryOffices == null;
        var power = life.Power with
        {
            Leader = new(name, 50, 80, 50, 50, 50),
            Pillar = authority,
            Regime = authority == CivilTransition.Interim ? "Transitional government" : PoliticalMonth.Profile(definition).Regime,
            Contest = null,
            CrisisMonths = 0
        };
        var term = host.GovernmentTerm + 1;
        return host with
        {
            GovernmentTerm = term,
            NationalOffice = internalOffice ? new(name, date, authority) : host.NationalOffice,
            ExecutiveCycle = !internalOffice && host.ExecutiveCycle is { } cycle ?
                cycle with { Officeholder = new(name, date, 0, Acting: true) } : host.ExecutiveCycle,
            ParliamentaryOffices = !internalOffice && host.ExecutiveCycle == null && host.ParliamentaryOffices is { } offices ?
                offices with { HeadOfGovernment = new(name, date, authority) } : host.ParliamentaryOffices,
            Assembly = host.Assembly is { } chamber ? chamber with { Caretaker = true, Confidence = null } : null,
            Politics = life with
            {
                Power = power,
                Term = term,
                Agreement = authority,
                History = [.. life.History.Append(new(date, authority, authority)).TakeLast(24)]
            }
        };
    }
}
