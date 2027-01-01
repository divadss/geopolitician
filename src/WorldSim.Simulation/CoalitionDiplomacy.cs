using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Each round uses the signatories at its start. A new partner can invite others
// in the next round, never recursively on the day it enters.
internal sealed class CoalitionDiplomacy(Scenario scenario, SecurityState security, ConstitutionalState? constitution,
    Dictionary<string, CountryState> countries, Dictionary<string, DefenseState> forces, DateOnly date,
    ImmutableArray<WorldEvent>.Builder events)
{
    private readonly List<DisputeState> _wars = [.. security.Disputes.Where(d =>
        d.WarSince != null && d.PeaceOn == null && d.DomesticOpposition == null)];
    private Dictionary<string, DisputeState>? _pairs;

    public bool Opposed(string a, string b) => _wars.Any(w => w.Opposes(a, b));

    public static bool Due(DisputeState war, DateOnly date) =>
        war.WarSince is { } start && war.PeaceOn == null && war.DomesticOpposition == null &&
        war.SideA != war.SideB && date > start && (date.DayNumber - start.DayNumber) % 30 == 0 &&
        (war.Campaign != null || war.Battles.IsEmpty || war.Battles.Any(b => b.ClosedOn == null && b.CeasefireUntil == null));

    private BilateralScore Relations(string a, string b)
    {
        _pairs ??= BilateralDiplomacy.IndexDisputes(security.Disputes,
            scenario.Security!.Disputes.Where(d => d.Modeled).Select(d => d.Id).ToHashSet(StringComparer.Ordinal));
        var key = BilateralDiplomacy.Key(a, b);
        var pair = _pairs.GetValueOrDefault(key);
        var opening = pair == null && security.DiplomaticRelations?.ContainsKey(key) != true
            ? BilateralDiplomacy.Opening(scenario.Security, a, b) : null;
        return BilateralDiplomacy.Score(a, b, opening, pair, security.DiplomaticRelations, key);
    }

    private bool Authorized(string id) => countries.TryGetValue(id, out var government) &&
        government.Mandate is not ({ ExternalDefense: true } or { ExternalDiplomacy: true }) &&
        government.Institutions?.HasState != false && government.GovernmentSupport >= 45 &&
        forces.GetValueOrDefault(id) is { ActivePersonnel: > 0 } force &&
        force.Governance?.CanAuthorize != false && force.Governance?.CanContinue != false &&
        !scenario.Security!.Defense.Any(d => d.CountryId == id && d.ProtectiveGuard);

    // An invitation is observable during the crisis. Cabinets still have to approve at declaration.
    public ImmutableArray<string> Invite(string sponsor, string target)
    {
        if (!Authorized(sponsor)) return [];
        return [.. countries.Keys.Where(id => id != sponsor && id != target && Authorized(id) &&
            Relations(id, target).FromFirst <= -60 && Relations(id, sponsor).FromFirst >= 0 &&
            !Opposed(id, sponsor) && !Opposed(id, target)).Order(StringComparer.Ordinal)];
    }

    public DisputeState Negotiate(DisputeState war, bool opening, OpinionCrisis? crisis = null)
    {
        if (war.DomesticOpposition != null || war.SideA == war.SideB ||
            opening && (war.Initiator == null || !Authorized(war.Initiator))) return war;
        var episode = war.ActiveWarId ?? war.Id;
        var sides = war.Members().ToDictionary(p => p.CountryId, p => p.Ally, StringComparer.Ordinal);
        sides.Add(war.SideA, war.SideA);
        sides.Add(war.SideB, war.SideB);
        var sponsors = sides.Where(s => (!opening || s.Key == war.Initiator) && Authorized(s.Key))
            .OrderBy(s => s.Key, StringComparer.Ordinal).GroupBy(s => s.Value).ToArray();
        var pacts = (security.DefensePacts ?? []).Where(p => p.DissolvedOn == null && p.Since <= date)
            .OrderBy(p => p.Id, StringComparer.Ordinal).SelectMany(p => p.Members.Select(id => (id, pact: p)))
            .ToLookup(x => x.id, x => x.pact, StringComparer.Ordinal);
        var reserved = (scenario.Security!.Disputes.FirstOrDefault(d => d.Id == war.Id)?.Fronts ?? [])
            .SelectMany(f => f.Coalition ?? []).Select(m => m.CountryId).ToHashSet(StringComparer.Ordinal);
        var partners = war.Partners ?? [];
        var refusals = (war.Refusals ?? []).ToDictionary(r => r.CountryId);
        // A nearby active front changes an invited government's assessment.
        // Treaties, hostility and government authorization still bind.
        var exposed = new HashSet<string>();
        if (!opening && WarEffort.Level(war) >= .6)
        {
            var fighting = war.Battles.Where(b => b.ClosedOn == null && b.CeasefireUntil == null &&
                b.Line?.Sectors.Any(s => s.Hours > 0) == true).Select(b => b.RegionId).ToHashSet();
            if (fighting.Count > 0)
            {
                var owners = ArmyFormations.RegionOwners(scenario);
                foreach (var link in scenario.Security?.FormationNetwork?.Links ?? [])
                {
                    if (link.FleetOnly || link.SeaCrossing) continue;
                    if (fighting.Contains(link.From) && owners.TryGetValue(link.To, out var a)) exposed.Add(a);
                    if (fighting.Contains(link.To) && owners.TryGetValue(link.From, out var b)) exposed.Add(b);
                }
            }
        }
        var proposals = new List<(string Country, string Sponsor, string Ally, string Basis, double Score, double Draw)>();
        bool Incompatible(string a, string b) => pacts[a].Any(p => p.Members.Contains(b)) ||
            constitution?.Federations.Any(f => f.Members.Contains(a) && f.Members.Contains(b)) == true;
        foreach (var id in countries.Keys.Order(StringComparer.Ordinal))
        {
            if (crisis?.Invited?.Contains(id) == false || sides.ContainsKey(id) || partners.Any(p => p.CountryId == id) || reserved.Contains(id) || !Authorized(id) ||
                war.Campaign is { } campaign && (campaign.Initiators.Contains(id) || campaign.Allies.Contains(id))) continue;
            var offers = new List<(string Sponsor, string Ally, string Basis, double Score)>();
            foreach (var side in sponsors)
            {
                var ally = side.Key;
                var opponent = ally == war.SideA ? war.SideB : war.SideA;
                var incidents = 0;
                foreach (var clash in security.WarRelations?.Incidents ?? [])
                    if (clash.Country == id && clash.Belligerent == opponent && clash.Applies(war, date)) incidents += clash.Count;
                var assurance = security.WarRelations?.Assurances.FirstOrDefault(a => a.Sponsor == id && a.Protected == ally &&
                    a.Against == opponent && a.From <= war.WarSince && a.From <= date && a.Until >= date && war.Initiator == opponent);
                var guarantee = assurance == null ? 0 :
                    DiplomaticHistory.Guarantee(assurance.Credibility, countries[ally], countries[id]);
                var spill = Math.Min(80, 30 * incidents);
                var hostility = -Relations(id, opponent).FromFirst + spill + 80 * guarantee;
                var defending = !opening && war.Initiator == opponent && war.Chronicle?.FirstContact != null;
                var pledged = defending && guarantee > 0;
                if (!pledged && hostility < 60 && (!defending || !pacts.Contains(id) || hostility < -35)) continue;
                if (Opposed(id, opponent) || sides.Any(s => s.Value == ally ? Opposed(id, s.Key) :
                    Incompatible(id, s.Key))) continue;
                foreach (var (sponsor, _) in side)
                {
                    var pact = pacts[id].FirstOrDefault(p => p.Owes(id, sponsor) &&
                        p.AppliesTo(war));
                    var defensive = defending && pact != null && sponsor == ally &&
                        war.Councils?.Any(c => c.Activated && c.Treaty == pact.Name) == true;
                    // Solidarity with an ally of an ally is voluntary, not an invocation of its treaty.
                    var voluntary = defending && pact != null && sponsor != ally && countries[id].GovernmentSupport >= 65;
                    if (!defensive && !voluntary && !pledged && hostility < 60) continue;
                    var ties = Relations(id, sponsor);
                    var affinity = Math.Min(ties.FromFirst, ties.FromSecond);
                    if (affinity < (assurance != null || spill >= 60 ? 0 : voluntary ? 65 : pact == null ? 40 : 0)) continue;
                    var willingness = .55 * countries[id].GovernmentSupport + .35 * (defensive ? pact!.Credibility : voluntary ? .5 * pact!.Credibility : hostility)
                        + .25 * affinity - .35 * (forces[id].Service?.Weariness ?? 0);
                    willingness += .3 * spill + 22 * guarantee - 4 * (forces[opponent].Sustainment?.Alert ?? 0);
                    willingness += DiplomaticHistory.Affinity(countries[id], countries[sponsor]);
                    if (exposed.Contains(id)) willingness += defending && pact != null ? 9 : -6;
                    offers.Add((sponsor, ally, defensive ? pact!.Name : voluntary ? "Voluntary support" : "Diplomatic agreement", willingness));
                }
            }
            if (offers.Count == 0) continue;
            var offer = offers.MaxBy(o => o.Score);
            var draw = RandomEventCalendar.Sample(scenario.EventSeed, date, "coalition-talks", $"{episode}/{id}");
            if (refusals.TryGetValue(id, out var refusal) && refusal.Ally == offer.Ally &&
                (date.DayNumber - refusal.On.DayNumber < 90 || offer.Score < refusal.Score + 8)) continue;
            proposals.Add((id, offer.Sponsor, offer.Ally, offer.Basis, offer.Score, draw));
        }

        // Resolve competing offers simultaneously. Incompatible candidates cannot win by country code.
        var acceptedThisRound = new List<(string Id, string Ally)>();
        foreach (var offer in proposals.OrderByDescending(o => o.Score + (o.Draw - .5) * 32).ThenByDescending(o => o.Draw))
        {
            var id = offer.Country;
            var conflict = acceptedThisRound.Any(p => p.Ally == offer.Ally ? Opposed(p.Id, id) : Incompatible(p.Id, id));
            var willing = !conflict && offer.Score + (offer.Draw - .5) * 32 >= 64;
            var cabinet = countries[id];
            // An invitation to join the aggressor cannot bypass the constitutional mandate.
            var openingLaw = cabinet.Institutions?.Government == null ?
                scenario.Countries.FirstOrDefault(c => c.Id == id)?.Charter : null;
            var accepted = willing && (offer.Ally == war.Initiator
                ? !CommandLaw.DefensiveOnly(cabinet) && DeploymentAuthorization.Opening(cabinet, openingLaw, date) is not { Permitted: false }
                : DeploymentAuthorization.Decide(cabinet, openingLaw, date, DeploymentMission.CollectiveDefence) is not { Permitted: false });
            var declined = conflict ? "Conflicting obligations" :
                willing ? "Deployment authorization denied" : "Insufficient support";
            var talk = $"{date:yyyyMMdd}/talks/{episode}/{id}";
            var target = offer.Ally == war.SideA ? war.SideB : war.SideA;
            events.Add(new(talk, "negotiation", date, offer.Sponsor, null,
                    accepted ? "Coalition agreement reached" : declined,
                    $"{offer.Sponsor} + {id} · {target} · {offer.Basis}", crisis?.Invited is { Length: > 0 }
                        ? crisis.EventId + "/invitations" : null, PartnerCountryId: id));
            if (!accepted)
            {
                refusals[id] = new(id, offer.Ally, offer.Score, date, declined);
                continue;
            }
            refusals.Remove(id);
            partners = partners.Add(new(id, offer.Ally, offer.Sponsor, date, offer.Basis, opening,
                JointPeace: opening && offer.Score >= 90));
            acceptedThisRound.Add((id, offer.Ally));
            events.Add(new(talk + "/entry", "war_entry", date, id, null,
                opening ? "Joint declaration of war" : "Joined an ongoing war",
                $"{offer.Ally} + {id} · {target} · {offer.Basis}", talk, PartnerCountryId: target));
        }
        if (partners.Length > (war.Partners?.Length ?? 0))
            war = war with { Partners = partners };
        if (war.Refusals != null || refusals.Count > 0)
            war = war with { Refusals = refusals.Count == 0 ? null : [.. refusals.Values] };
        _wars.RemoveAll(d => d.Id == war.Id);
        _wars.Add(war);
        return war;
    }
}
