using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class CollectiveDefense(Scenario scenario)
{
    internal const string Military = WarCoalition.Military;
    internal const string Relief = "Humanitarian assistance";
    internal const string Finance = "Financial assistance";
    internal const string Declined = "Declined allied assistance";
    private readonly Dictionary<string, NeutralityRule> _neutral = scenario.Countries
        .Where(c => c.Charter is { Neutrality: not NeutralityRule.None })
        .ToDictionary(c => c.Id, c => c.Charter!.Neutrality, StringComparer.Ordinal);
    private readonly SecurityAssurance[] _rules = (scenario.History?.Assurances ?? [])
        .Where(DefensePact.Covers).ToArray();

    public ImmutableArray<DefensePact> Open() => [.. _rules.Select(t => new DefensePact(t.Source, t.Name, t.Since, t.Kind == "Collective defense",
        [.. t.Providers.Union(t.Recipients).Order(StringComparer.Ordinal)], 75, [])
        {
            ExcludedRegions = t.ExcludedRegions == null ? null : [.. t.ExcludedRegions],
            Providers = t.Providers.ToHashSet().SetEquals(t.Recipients) ? null : [.. t.Providers],
            Recipients = t.Providers.ToHashSet().SetEquals(t.Recipients) ? null : [.. t.Recipients]
        })];

    public SecurityState Review(SecurityState security, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> forces, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        ConstitutionalState? constitution = null)
    {
        var annual = date is { Day: 1, Month: 1 } && date > scenario.Start;
        if (!annual && security.DefensePacts != null && !security.Disputes.Any(Pending)) return security;

        var pacts = (security.DefensePacts ?? Open()).ToBuilder();
        var disputes = security.Disputes.ToBuilder();
        var pairs = BilateralDiplomacy.IndexDisputes(security.Disputes, new HashSet<string>());
        double Affinity(string a, string b) => BilateralDiplomacy.Score(a, b,
            BilateralDiplomacy.Opening(scenario.Security, a, b),
            pairs.GetValueOrDefault(BilateralDiplomacy.Key(a, b)), security.DiplomaticRelations).FromFirst +
            (countries.TryGetValue(a, out var first) && countries.TryGetValue(b, out var second)
                ? DiplomaticHistory.Affinity(first, second) : 0);
        bool Enemies(string a, string b) => disputes.Any(d => d.Opposes(a, b));

        foreach (var (index, d) in security.Disputes.Index())
        {
            if (!Pending(d)) continue;
            var consulted = d.Councils ?? [];
            var refusals = (d.Refusals ?? []).ToDictionary(r => r.CountryId);
            var councils = ImmutableArray.CreateBuilder<DefenseCouncil>();
            var decisions = new Dictionary<string, ForeignResponse>(StringComparer.Ordinal);
            var defender = d.Initiator == d.SideA ? d.SideB : d.SideA;
            var attacker = d.Initiator!;
            var episode = d.ActiveWarId ?? d.Id;
            var signatories = d.Members().Where(m => m.Ally == attacker).Select(m => m.CountryId).Prepend(attacker)
                .ToHashSet(StringComparer.Ordinal);
            bool ConflictingObligation(string id) =>
                pacts.Any(other => other.DissolvedOn == null && other.Since <= date && other.Members.Contains(id) &&
                    signatories.Overlaps(other.Members)) ||
                constitution?.Federations.Any(f => f.Members.Contains(id) && signatories.Overlaps(f.Members)) == true;
            // Hear external claims first. One government can make only one commitment per episode.
            foreach (var i in Enumerable.Range(0, pacts.Count).OrderBy(n => pacts[n].Members.Contains(attacker)))
            {
                var pact = pacts[i];
                if (!pact.Protects(defender) || pact.Since > d.WarSince ||
                    !pact.AppliesTo(d)) continue;
                var external = !signatories.Overlaps(pact.Members);
                var session = $"{date:yyyyMMdd}/council/{episode}/{pact.Id}";
                var prior = consulted.FirstOrDefault(c => c.Treaty == pact.Name);
                if (prior is { Consulting: false })
                {
                    councils.Add(prior);
                    foreach (var vote in prior.Decisions) decisions[vote.CountryId] = vote;
                    continue;
                }
                if (prior == null)
                    events.Add(new(session, "defense_council", date, defender, null,
                        "Emergency treaty consultations", pact.Name, null, PartnerCountryId: attacker));
                if (external)
                {
                    // A declaration alone can open consultations. A mandate for assistance needs contact and consent.
                    var request = d.Chronicle?.FirstContact != null && countries.TryGetValue(defender, out var cabinet)
                        && cabinet.Institutions?.HasState != false && cabinet.GovernmentSupport >= 25 &&
                        forces.GetValueOrDefault(defender)?.Governance?.CanAuthorize != false;
                    if (!request)
                    {
                        councils.Add(prior ?? new(pact.Name, date, defender, false, [], Consulting: true));
                        continue;
                    }
                    events.Add(new(session + "/request", "defense_requested", date, defender, null,
                        "Collective assistance requested", pact.Name, null, PartnerCountryId: attacker));
                }
                if (external)
                    events.Add(new(session + "/activation", "collective_defense", date, defender, null,
                        pact.Id == "natoTreaty" ? "NATO Article 5 invoked" : "Collective defense invoked",
                        pact.Name, session + "/request", PartnerCountryId: attacker));

                var votes = ImmutableArray.CreateBuilder<ForeignResponse>();
                foreach (var id in pact.Members.Where(id => pact.Owes(id, defender)))
                {
                    if (id == defender || id == attacker || decisions.ContainsKey(id) ||
                        d.Partners?.Any(m => m.CountryId == id) == true ||
                        !countries.TryGetValue(id, out var member)) continue;
                    var decision = !external ? (member.Institutions?.HasState == false ? "Neutral" : "Offered mediation") :
                        Enemies(id, defender) || ConflictingObligation(id) ? Declined :
                        Decide(member, forces.GetValueOrDefault(id), pact, Affinity(id, defender), d, date);
                    if (decision == Declined)
                    {
                        var ties = Affinity(id, defender);
                        var score = .55 * member.GovernmentSupport + .35 * pact.Credibility + .25 * ties - 20 * (member.Politics?.Direction?.Isolation ?? 0)
                            - .35 * (forces.GetValueOrDefault(id)?.Service?.Weariness ?? 0);
                        refusals[id] = new(id, defender, score, date, ConflictingObligation(id) || Enemies(id, defender)
                            ? "Conflicting obligations" : "Insufficient support");
                    }
                    var partner = decision == "Economic sanctions" ? attacker : defender;
                    var mediation = decision switch { "Offered mediation" => 5, "Backed diplomatic consultations" => 2, _ => 0 };
                    var response = new ForeignResponse(id, partner, decision, pact.Name, date, mediation)
                    {
                        Constrained = decision == Declined && (member.Institutions?.HasState == false ||
                            forces.GetValueOrDefault(id)?.Governance?.CanAuthorize == false ||
                            member.Budget?.PaymentArrears > 0 || ConflictingObligation(id))
                    };
                    votes.Add(response);
                    decisions.Add(id, response);
                    events.Add(new(session + "/" + id, decision == Declined ? "allied_refusal" : "foreign_response",
                        date, id, null, decision, pact.Name, external ? session + "/activation" : session, PartnerCountryId: partner));
                }
                councils.Add(new(pact.Name, date, defender, external, votes.ToImmutable()));
                if (external && votes.Count > 0)
                {
                    var adjustment = votes.Average(v => v.Constrained ? -3d : v.Decision == Declined ? -16d : 3d);
                    pacts[i] = pact with { Credibility = Math.Clamp(pact.Credibility + adjustment, 0, 100) };
                }
            }
            var politics = d.Politics;
            if (councils.Any(c => c.On == date && !c.Consulting))
            {
                politics ??= new(d.Name, 0, 0, d.ObjectiveA, d.ObjectiveB, [], []);
                politics = politics with
                {
                    Responses = [.. politics.Responses.Where(r => !decisions.ContainsKey(r.CountryId)),
                    .. decisions.Values]
                };
                foreach (var c in councils.Where(c => c.On == date && !c.Consulting))
                    politics = ConflictCalendar.Mark(politics, date, c.Treaty);
            }
            disputes[index] = d with
            {
                Councils = councils.ToImmutable(),
                Politics = politics,
                Refusals = refusals.Count > 0 ? [.. refusals.Values] : null
            };
        }

        if (annual)
        {
            var atWar = disputes.Where(d => d.WarSince != null && d.PeaceOn == null)
                .SelectMany(d => d.Members().Select(m => m.CountryId).Append(d.SideA).Append(d.SideB)).ToHashSet();
            var changed = new HashSet<string>();
            bool Unavailable(string id) => atWar.Contains(id) || changed.Contains(id);
            for (var i = 0; i < pacts.Count; i++)
            {
                var pact = pacts[i];
                if (pact.DissolvedOn != null || disputes.Any(d => d.PeaceOn == null &&
                    d.Councils?.Any(c => c.Treaty == pact.Name) == true)) continue;
                pacts[i] = Membership(pact, countries, date, events, Affinity, Unavailable);
                if (pacts[i] != pact) changed.Add(pacts[i].Changes[^1].CountryId);
            }
            Found(pacts, countries, date, events, Affinity, Unavailable);
        }
        return security with { DefensePacts = pacts.ToImmutable(), Disputes = disputes.ToImmutable() };

        bool Pending(DisputeState d) => d.WarSince != null && d.PeaceOn == null &&
            (d.Councils == null || d.Councils.Value.Any(c => c.Consulting) && d.Chronicle?.FirstContact != null &&
                (d.Chronicle.FirstContact == date.AddDays(-1) || date.Day == 1)) &&
            d.DomesticOpposition == null && d.SideA != d.SideB && (d.Initiator == d.SideA || d.Initiator == d.SideB);
    }

    private string Decide(CountryState member, DefenseState? force, DefensePact pact, double affinity, DisputeState d, DateOnly date)
    {
        if (member.Institutions?.HasState == false || member.GovernmentSupport < 25 || affinity < -35) return Declined;
        var draw = RandomEventCalendar.Sample(scenario.EventSeed, d.WarSince!.Value, "allied-response",
            $"{d.ActiveWarId ?? d.Id}/{member.Id}");
        var will = .55 * member.GovernmentSupport + .35 * pact.Credibility + .2 * affinity - 20 * (member.Politics?.Direction?.Isolation ?? 0)
            - .35 * (force?.Service?.Weariness ?? 0) + (draw - .5) * 32;
        if (will < 32) return Declined;
        if (will >= 64 && (d.Battles.Length > 0 || OverseasCalendar.CanLift(scenario, member.Id)) && force is { ActivePersonnel: > 0 } &&
            force.Governance?.CanAuthorize != false && force.Governance?.CanContinue != false &&
            DeploymentAuthorization.Decide(member,
                member.Institutions?.Government == null ? scenario.Countries.FirstOrDefault(c => c.Id == member.Id)?.Charter : null,
                date, DeploymentMission.CollectiveDefence) is not { Permitted: false })
            return Military;
        if (will < 42) return "Backed diplomatic consultations";
        if (member.Budget?.PaymentArrears > 0 || draw < .32) return "Economic sanctions";
        return will >= 56 ? Finance : Relief;
    }

    // Existing collective treaties have regional candidate pools. New pacts are open worldwide.
    internal static bool CanCommit(CountryState country, NeutralityRule opening = NeutralityRule.None)
    {
        var order = country.Institutions?.Government;
        var neutrality = order == null ? opening : order.Charter?.Neutrality ?? NeutralityRule.None;
        return order?.Suspended != true && (neutrality == NeutralityRule.None || country.Politics?.DefenseMandate == true);
    }

    private DefensePact Membership(DefensePact pact, Dictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, Func<string, string, double> affinity, Func<string, bool> atWar)
    {
        bool Recent(string id) => pact.Changes.Any(c => c.CountryId == id && c.On.AddYears(5) > date);
        double Draw(string id) => RandomEventCalendar.Sample(scenario.EventSeed, date, "treaty-review", pact.Id + "/" + id);
        if (pact.Members.Length >= 2)
            foreach (var id in pact.Members)
            {
                if (Recent(id) || atWar(id) || countries[id].Institutions?.HasState == false) continue;
                var trust = pact.Members.Where(m => m != id).Average(m => affinity(id, m));
                var withdrawal = countries[id].Politics?.Direction?.Isolation ?? 0;
                if ((trust < -10 + 35 * withdrawal || pact.Credibility < 40 && trust < 25) && Draw(id) < .15)
                    return Change(id, false);
            }
        if (!pact.Expandable) return pact;
        var newPact = pact.Id.StartsWith("pact-", StringComparison.Ordinal);
        string[] candidates = pact.Id switch
        {
            "natoTreaty" => ["ALB", "BGR", "EST", "LTU", "LVA", "MKD", "ROU", "SVK", "SVN",
                "AUT", "BIH", "CHE", "FIN", "HRV", "IRL", "MDA", "SWE", "UKR", "GEO"],
            "tashkentTreaty" => ["AZE", "GEO", "UZB", "TKM", "MDA", "UKR"],
            _ => countries.Keys.Order(StringComparer.Ordinal).ToArray()
        };
        foreach (var id in candidates.Concat(pact.Changes.Where(c => !c.Joined).Select(c => c.CountryId))
            .Distinct().OrderBy(Draw))
        {
            if (countries[id].Politics?.Direction?.Isolation > .55 || pact.Members.Contains(id) || Recent(id) || Draw(id) >= (newPact ? .025 : .08) || pact.Credibility < 55 ||
                !countries.TryGetValue(id, out var c) || c.Institutions?.HasState == false ||
                !CanCommit(c, _neutral.GetValueOrDefault(c.Id)) || c.GovernmentSupport < 50 || atWar(id)) continue;
            if (pact.Members.All(m => countries[m].Institutions?.HasState != false && affinity(m, id) >= 0) &&
                pact.Members.Average(m => affinity(id, m)) >= (newPact ? 35 : 15)) return Change(id, true);
        }
        return pact;

        DefensePact Change(string id, bool joined)
        {
            events.Add(new($"{date:yyyyMMdd}/pact/{pact.Id}/{id}", "defense_membership", date, id, null,
                joined ? "Joined defense pact" : "Left defense pact", pact.Name, null));
            var dissolve = !joined && pact.Members.Length == 2;
            var changes = pact.Changes.Add(new(date, id, joined));
            if (dissolve)
            {
                changes = changes.Add(new(date, pact.Members.Single(m => m != id), false));
                events.Add(new($"{date:yyyyMMdd}/dissolved/{pact.Id}", "defense_dissolved", date,
                    pact.Members.Single(m => m != id), null, "Defense pact dissolved", pact.Name, null));
            }
            return pact with
            {
                DissolvedOn = dissolve ? date : null,
                Members = dissolve ? [] : joined ? pact.Members.Add(id) : pact.Members.Remove(id),
                Changes = changes
            };
        }
    }

    private void Found(ImmutableArray<DefensePact>.Builder pacts, Dictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, Func<string, string, double> affinity,
        Func<string, bool> unavailable)
    {
        var eligible = countries.Values.Where(c => CanCommit(c, _neutral.GetValueOrDefault(c.Id)) && !unavailable(c.Id) && c.Institutions?.HasState == true &&
            c.GovernmentSupport >= 50 && !pacts.Any(p => p.Changes.Any(x => x.CountryId == c.Id && x.On.AddYears(5) > date)))
            .Select(c => c.Id).Order(StringComparer.Ordinal).ToArray();
        // One proposal per pair, independent of dictionary order. Select at most one founding pair per year.
        var offers = from a in eligible
                     from b in eligible
                     where string.CompareOrdinal(a, b) < 0
                     let roll = RandomEventCalendar.Sample(scenario.EventSeed, date, "defense-pact", a + "/" + b)
                     where roll < .002 && !pacts.Any(p => p.Members.Contains(a) && p.Members.Contains(b))
                         && affinity(a, b) >= 45 && affinity(b, a) >= 45
                     orderby roll
                     select (a, b);
        foreach (var (a, b) in offers.Take(1))
        {
            var id = $"pact-{a}-{b}-{date.Year}";
            var name = $"{a}–{b} · {date.Year}";
            pacts.Add(new(id, name, date, true, [a, b], 65, [new(date, a, true), new(date, b, true)]));
            events.Add(new(id, "defense_founded", date, a, null, "New defense pact", name, null, PartnerCountryId: b));
        }
    }

    internal static ImmutableArray<CoalitionMandate>? Mandates(DisputeState dispute)
    {
        if (dispute.Councils is not { Length: > 0 } && dispute.Partners is not { Length: > 0 }) return null;
        var mandates = ImmutableArray.CreateBuilder<CoalitionMandate>(dispute.Partners?.Length ?? 0);
        var seen = new HashSet<string>(mandates.Capacity);
        foreach (var member in dispute.Members())
        {
            if (!seen.Add(member.CountryId)) continue;
            mandates.Add(new(member.CountryId, member.Ally == dispute.SideA ? ConflictSide.A : ConflictSide.B,
                member.On, null, member.JointDeclaration ? .1 : member.Sponsor == member.Ally ? .06 : .03, member.Basis));
        }
        return mandates.DrainToImmutable();
    }

    public static FrontDefinition IncludeAllies(DisputeState dispute, FrontDefinition front) =>
        IncludeAllies(Mandates(dispute), front);

    internal static FrontDefinition IncludeAllies(ImmutableArray<CoalitionMandate>? allies, FrontDefinition front)
    {
        if (allies == null) return front;
        if (front.Coalition is not { Length: > 0 } existing) return front with { Coalition = allies };
        // Front-specific mandates take precedence over a joint declaration.
        var assigned = existing.Select(m => m.CountryId).ToHashSet();
        return front with { Coalition = existing.AddRange(allies.Value.Where(m => !assigned.Contains(m.CountryId))) };
    }

    public static WorldState ApplyPoliticalCosts(WorldState world)
    {
        world = WarStrategyCalendar.PoliticalCosts(world);
        if (!world.Events.Any(e => e.Type == "allied_refusal")) return world;
        var refusals = world.Events.Where(e => e.Type == "allied_refusal").CountBy(e => e.CountryId).ToDictionary();
        return world with
        {
            Countries = [.. world.Countries.Select(c => refusals.TryGetValue(c.Id, out var count)
            ? c with { GovernmentSupport = Math.Max(0, c.GovernmentSupport - Math.Min(5, 2 * count)) } : c)]
        };
    }
}
