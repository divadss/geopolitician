using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static readonly string[] PermanentCouncil = ["CHN", "FRA", "GBR", "RUS", "USA"];

    // Retain a separate local ledger. RegionalAdministration is reserved for
    // actual transfers of civil authority, not the underlying legal title.
    private WorldState RestoreMandates(WorldState world)
    {
        if (_scenario.History is not { } history) return world;
        var countries = world.Countries;
        for (var i = 0; i < countries.Length; i++)
        {
            var c = countries[i];
            if (c.Mandate != null || history.Territories.GetValueOrDefault(c.Id) is not { Mandate: { } opening } identity)
                continue;
            var stage = world.Constitution?.Processes.FirstOrDefault(p => p.Id == c.Id)?.Stage;
            if (stage is "Declared" or "Transferred" or "Independent" or "Reintegrated" ||
                world.Constitution?.Order?.Status(c.Id)?.Status is "Independent" or "Partial recognition" or "Unrecognized")
                continue;
            countries = countries.SetItem(i, c with { Mandate = opening with { Sovereign = identity.Sovereign } });
        }
        return countries == world.Countries ? world : world with { Countries = countries };
    }

    private IEnumerable<StatusPath> StatusPaths(WorldState world)
    {
        foreach (var path in StatusPath.All)
            if (path.Split) yield return path;
        foreach (var c in world.Countries)
        {
            if (c.Mandate is not { } m || !_countryIndex.TryGetValue(c.Id, out var i)) continue;
            var territory = _scenario.Countries[i];
            var flag = _scenario.History?.Territories.GetValueOrDefault(c.Id)?.StateFlag ?? territory.Flag;
            var kind = m.Claimant != null ? "Negotiated settlement" :
                m.Sovereign == null ? "Mandate handover" : "Unilateral declaration";
            yield return new(c.Id, territory.Name, c.Id, flag, kind, world.Date.Year, 0, 0, 50, 40, 0);
        }
    }

    internal static ConstitutionalProcess ReviewAlternative(ConstitutionalProcess p, TerritorialMandate mandate,
        double bilateralSupport, bool parentConsent)
    {
        if (p.Stage != "Rejected" || mandate.Sovereign == null || !parentConsent ||
            bilateralSupport < 10 || p.Mandates is not [{ Turnout: >= 40, Support: < 50 } vote]) return p;
        // A defeated independence motion is not consent to direct rule.
        // Require an additional affirmative mandate for a negotiated return.
        var direct = Math.Clamp(100 - vote.Support - 25 + .24 * bilateralSupport, 0, 100);
        var restore = direct >= 60;
        return p with
        {
            Stage = restore ? "Reintegrated" : "Autonomy",
            Reason = restore ? "A separate local majority approved the negotiated return of civil administration."
                : "The parties agreed to local self-government under the existing sovereign.",
            Mandates = [vote, new(mandate.Sovereign, direct, vote.Turnout, restore)]
        };
    }

    internal WorldState ReviewStatehood(WorldState world)
    {
        if (world.Constitution is not { } constitution || world.Security == null) return world;
        var date = world.Date;
        var previous = constitution.Order ?? TerritorialOrder.Empty;
        var governments = previous.Governments.ToDictionary(g => g.Id);
        var processes = constitution.Processes.ToDictionary(p => p.Id);
        var states = constitution.States.ToBuilder();
        var events = world.Events.ToBuilder();
        var busy = states.Where(s => s.Since == date).Select(s => s.Parent).ToHashSet();
        foreach (var request in world.PlayerStates?.States ?? [])
            if (request.Status == "Preparing") busy.Add(request.Parent);
        var blocked = (world.Security.Administration ?? []).Select(a => a.RegionId)
            .Concat((world.Security.Occupations ?? []).Select(a => a.RegionId))
            .Concat((world.Security.ContestedControl ?? []).Select(a => a.RegionId)).ToHashSet();
        var memberCountries = constitution.Federations.SelectMany(f => f.Members).ToHashSet();
        void Register(string id, string name, string flag, string status, string? claimant, string? predecessor)
        {
            governments[id] = new(id, name, flag, status, date, claimant, null, [], Predecessor: predecessor);
        }
        foreach (var s in states.Where(s => !governments.ContainsKey(s.Id)))
            Register(s.Id, s.Name, s.Flag, "Independent", null, s.Parent);
        foreach (var path in StatusPaths(world))
        {
            if (world.PlayerStates?.Reserved(path.Parent) == true) continue;
            if (!_countryIndex.TryGetValue(path.Parent, out var pi) || path.Split && _countryIndex.ContainsKey(path.Id)) continue;
            var prior = processes.GetValueOrDefault(path.Id);
            var parent = world.Countries[pi];
            if (parent.Mandate != null && path.Split) continue;
            var regions = _scenario.Countries[pi].Regions.Where(r => path.Id switch
            {
                "SDS" => r.Id.StartsWith("SS-", StringComparison.Ordinal),
                "MNE" => r.Id.StartsWith("ME-", StringComparison.Ordinal),
                "BOU" => r.Id == "PG-NSB",
                _ => true
            }).Select(r => r.Id).ToImmutableArray();
            if (regions.IsEmpty || prior?.Stage is "Declared" or "Transferred" or "Independent") continue;
            if (path.Kind == "Union withdrawal" && prior?.Stage == "Negotiations" && !governments.ContainsKey(path.Parent) && parent.Institutions?.HasState == true)
                Register("SRB", "Serbia and Montenegro", "rs-2000", "Union", null, null);
            var conflict = regions.Any(blocked.Contains) || world.Security!.Disputes.Any(d =>
                d.PeaceOn == null && d.WarSince != null && d.Involves(parent.Id) &&
                (parent.Mandate != null || d.Battles.Any(b => b.ClosedOn == null && regions.Contains(b.RegionId))));
            var live = regions.Select(r => world.Regions[_regionIndex[r]]).ToArray();
            double pressure = Math.Clamp((50 - live.Average(r => r.Satisfaction)) * .045, -2, 2);
            var capacity = Math.Clamp(((parent.Politics?.Power.Stability ?? 50) - 50) / 5, -10, 10);
            var viable = previous.Status(path.Parent)?.Lost != true && parent.Institutions?.HasState == true && parent.Development != null &&
                !busy.Contains(parent.Id) && !memberCountries.Contains(parent.Id) && live.Sum(r => r.NominalOutput) > 0;
            // Observers have to come from functioning administrations outside the conflict.
            var observers = path.Observer is not { } body || OrganizationPolicy.Roster(_scenario, world, body)
                .Where(id => id != parent.Id && _countryIndex.TryGetValue(id, out var i) &&
                    world.Countries[i].Institutions?.HasState == true && previous.Status(id)?.Lost != true &&
                    !world.Security!.Disputes.Any(d => d.Opposes(id, parent.Id)))
                .Take(3).Count() == 3;
            var autonomy = parent.Institutions?.Practice.Axes.Decentralization ?? 0;
            var constituencies = parent.Politics?.Regions.Where(r => regions.Contains(r.Id)).ToArray() ?? [];
            var representation = constituencies.Length == 0 ? 50 : constituencies.Average(r => r.Authority);
            var identity = (path.Split ? 50 : 75) + (constituencies.Any(r => r.Council != null) ? 10 : 0);
            var gap = Math.Clamp((parent.Development?.Observation.Employment ?? .8) - live.Average(r => r.Employment), -.3, .3);
            double affinity = 0;
            var consent = false;
            if ((parent.Mandate?.Sovereign ?? parent.Mandate?.Claimant) is { } sovereign && _countryIndex.TryGetValue(sovereign, out var si))
            {
                var center = world.Countries[si];
                affinity = Math.Min(AccessModel.Affinity(_scenario, world, parent.Id, sovereign),
                    AccessModel.Affinity(_scenario, world, sovereign, parent.Id));
                consent = center.Institutions?.HasState == true && center.Mandate == null && previous.Status(sovereign)?.Lost != true &&
                    !busy.Contains(sovereign) && !world.Security!.Disputes.Any(d => d.Opposes(parent.Id, sovereign));
                if (parent.Mandate?.Sovereign != null) pressure -= Math.Clamp(affinity * .28, -6, 28);
            }
            var terms = path.Live(date.Year, prior, identity, autonomy, representation, gap, capacity);
            if (path.Kind == "Negotiated settlement")
            {
                viable &= consent && affinity >= 0;
                terms = terms with { Approval = terms.Approval * Math.Clamp(.25 + affinity / 100, .25, 1) };
            }
            if (prior == null && (path.Split && terms.Center + pressure < 45 || !viable || conflict ||
                RandomEventCalendar.Sample(_scenario.EventSeed, date, "initiative", path.Id) >
                    Math.Clamp((terms.Center + (path.Split ? pressure : Math.Abs(pressure)) - 40) / 60, .03, .75))) continue;
            var p = terms.Step(_scenario.EventSeed, date, regions, prior, pressure, capacity, conflict, viable, observers);
            if (parent.Mandate is { } current && p.Updated == date && p.Updated != prior?.Updated)
                p = ReviewAlternative(p, current, affinity, consent);
            if (p.Stage != prior?.Stage && p.Stage != "Monitoring")
            {
                var cause = string.IsNullOrEmpty(prior?.EventId) ? null : prior.EventId;
                p = p with { EventId = $"{date:yyyyMMdd}/status/{p.Id}" };
                events.Add(new(p.EventId, "constitutional_change", date, path.Parent, regions[0],
                    p.Name + " · " + p.Stage, p.Reason, cause, PartnerCountryId: p.Stage == "Independent" ? p.Id : null));
            }
            processes[p.Id] = p;
            if (p.Stage is "Autonomy" or "Reintegrated" && p.Updated == date && parent.Mandate is { Sovereign: { } legal } mandate)
            {
                if (p.Stage == "Autonomy")
                {
                    var local = mandate with { Kind = "Autonomy", Civil = parent.Id, Military = legal };
                    world = world with { Countries = world.Countries.SetItem(pi, parent with { Mandate = local }) };
                }
                else
                {
                    var security = world.Security!;
                    var transfer = regions.Select(r => new RegionalAdministration(r, parent.Id, legal, legal,
                        p.EventId, date, "Treaty", legal));
                    world = world with
                    {
                        Security = security with { Administration = [.. security.Administration ?? [], .. transfer] },
                        Countries = world.Countries.SetItem(pi, parent with { Mandate = null })
                    };
                    Register(parent.Id, path.Name, _scenario.Countries[pi].Flag, "Dissolved", null, null);
                    blocked.UnionWith(regions);
                }
                continue;
            }
            if (p.Stage is not ("Independent" or "Transferred" or "Declared")) continue;
            if (path.Split)
            {
                var state = Settlement(world, new(path.Id, path.Name, path.Flag, path.Parent, regions, date));
                states.Add(state);
                busy.Add(path.Parent);
                world = Separate(world, state, p.Mandates);
            }
            else
            {
                var released = parent with { Mandate = null };
                if (parent.Institutions is { Government: { Charter: { } charter } g } institutions &&
                    (charter.DelegationMandate || charter.CommandLaw?.Control == CommandOffice.External ||
                     charter.Executive == ExecutiveModel.Transitional && charter.CommandLaw?.Declaration.Vote == MilitaryVote.Unavailable))
                {
                    var rules = charter with { DelegationMandate = false, CommandLaw = null };
                    released = released with { Institutions = institutions with { Government = g with { Charter = rules } } };
                }
                world = world with { Countries = world.Countries.SetItem(pi, released) };
            }
            Register(path.Id, path.Name, path.Flag, p.Stage == "Declared" ? "Partial recognition" : "Independent",
                p.Stage == "Declared" ? parent.Mandate?.Sovereign ?? parent.Mandate?.Claimant : null, path.Split ? path.Parent : null);
            if (path.Id == "MNE") Register("SRB", "Serbia", "rs", "Independent", null, "SRB");
        }

        world = world with
        {
            Events = events.ToImmutable(),
            Constitution = constitution with
            {
                Processes = [.. processes.Values],
                States = states.ToImmutable(),
                Order = previous with { Governments = [.. governments.Values] }
            }
        };
        world = ReviewMovements(world, busy, blocked);
        return ReviewRecognition(world);
    }

    private WorldState ReviewRecognition(WorldState world)
    {
        var order = world.Constitution!.Order!;
        var security = world.Security!;
        var date = world.Date;
        var memberships = (security.Memberships ?? []).ToBuilder();
        var un = OrganizationPolicy.Roster(_scenario, world, "UN");
        var events = world.Events.ToBuilder();
        var governments = order.Governments.ToBuilder();
        var pacts = (security.DefensePacts ?? []).ToBuilder();
        for (var i = 0; i < governments.Count; i++)
        {
            var g = governments[i];
            if (g.Lost || world.Countries.Any(c => c.Id == g.Id && c.Mandate != null) || world.PlayerStates?.Protected(g.Id) == true) continue;
            if ((g.Status == "Union" || g.Predecessor == g.Id) && un.Contains(g.Id))
            {
                governments[i] = g with { UnitedNations = true };
                continue;
            }
            bool disputed = g.Claimant != null && !g.UnitedNations;
            var peers = world.Countries.Where(c => c.Id != g.Id && c.Mandate?.ExternalDiplomacy != true && c.Institutions?.HasState == true &&
                order.Status(c.Id)?.Lost != true).ToArray();
            var supporters = new List<string>();
            foreach (var c in peers)
            {
                if (disputed && c.Id == g.Claimant && !(CivilRelations.Link(c, g.Id)?.Recognized == true &&
                    AccessModel.Affinity(_scenario, world, c.Id, g.Id) > 40)) continue;
                var affinity = AccessModel.Affinity(_scenario, world, c.Id, g.Id);
                var alignment = disputed ? AccessModel.Affinity(_scenario, world, c.Id, g.Claimant!) : 0;
                var threshold = (disputed ? g.Status == "Partial recognition" ? .42 : .003 : .97) + .0025 * (affinity - alignment) +
                    (g.Recognition.Contains(c.Id) ? .06 : 0);
                if (c.Id == g.Guarantor || !disputed && PermanentCouncil.Contains(c.Id) && affinity > -65 ||
                    RandomEventCalendar.Sample(_scenario.EventSeed, g.Since, "recognition/" + g.Id, c.Id) < threshold)
                    supporters.Add(c.Id);
            }
            var sponsor = g.Guarantor;
            if (disputed && sponsor == null)
                sponsor = PermanentCouncil.Where(supporters.Contains)
                    .OrderByDescending(id => AccessModel.Affinity(_scenario, world, id, g.Id)).FirstOrDefault();
            if (sponsor != null && disputed && !pacts.Any(p => p.Id == "guarantee-" + g.Id))
                pacts.Add(new("guarantee-" + g.Id, g.Name + " · Security guarantee", date, false, [g.Id, sponsor], 65, [])
                { Providers = [sponsor], Recipients = [g.Id] });
            bool admitted = un.Contains(g.Id);
            if (!admitted && un.Count > 0 && supporters.Count(un.Contains) * 3 >= 2 * un.Count &&
                PermanentCouncil.All(supporters.Contains) && (!disputed || supporters.Contains(g.Claimant!)))
            {
                Admit("UN", g.Id);
                admitted = true;
            }
            if (admitted && date.Year >= g.Since.Year + 2 && !memberships.Any(m => m.CountryId == g.Id && m.BodyId == "IMF") &&
                world.Countries.First(c => c.Id == g.Id).Budget is { PaymentArrears: <= 0 })
                Admit("IMF", g.Id);
            governments[i] = g with
            {
                Recognition = [.. supporters],
                UnitedNations = admitted,
                Claimant = admitted ? null : g.Claimant,
                Guarantor = sponsor,
                Status = admitted ? g.Status == "Union" ? "Union" : "Independent" : disputed ? supporters.Count < 3 ? "Unrecognized" : "Partial recognition" : g.Status
            };
        }
        return world with
        {
            Constitution = world.Constitution with { Order = order with { Governments = governments.ToImmutable() } },
            Security = security with { Memberships = memberships.ToImmutable(), DefensePacts = pacts.ToImmutable() },
            Events = events.ToImmutable()
        };

        void Admit(string body, string id)
        {
            string key = $"{date:yyyyMMdd}/admission/{body}/{id}";
            memberships.Add(new(key, body, id, date, MembershipStatus.Member, date, "Membership approved", "simulation", false));
            events.Add(new(key, "organization_membership", date, id, null, body + " · Membership approved",
                "The government was admitted following international consultations.", null));
        }
    }
}
