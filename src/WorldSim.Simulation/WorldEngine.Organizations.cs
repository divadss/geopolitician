using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Review the completed month once. New rights and restrictions apply to the next settlement.
    internal WorldState CloseOrganizations(WorldState opening, WorldState world)
    {
        if (_scenario.Id != "world-2000" || world.Security is not { } security) return world;
        var date = world.Date;
        var start = date.AddMonths(-1);
        bool Recent(DateOnly? on) => on > start && on <= date;
        var previous = opening.Organizations;
        var actions = new List<OrganizationAction>();
        var suspensions = (previous?.Suspensions ?? []).ToList();
        var countries = world.Countries.ToArray();
        CountryState Get(string id) => countries[_countryIndex[id]];
        var disputes = security.Disputes.ToArray();
        var relations = (security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty).ToBuilder();
        var au = previous?.AfricanUnion;
        var partner = previous?.EftaPartner;
        var signed = previous?.AgreementOn;

        HashSet<string> Roster(string body)
        {
            var members = OrganizationPolicy.Roster(_scenario, world, body);
            members.RemoveWhere(id => !_countryIndex.ContainsKey(id));
            return members;
        }

        void Reputation(string id, double delta)
        {
            var c = Get(id);
            if (c.Progress is { } p)
                countries[_countryIndex[id]] = c with { Progress = p with { Reputation = Math.Clamp(p.Reputation + delta, 0, 100) } };
        }

        void Shift(string a, string b, double points)
        {
            if (a == b || !_countryIndex.ContainsKey(a) || !_countryIndex.ContainsKey(b)) return;
            if (string.CompareOrdinal(a, b) > 0) (a, b) = (b, a);
            var key = BilateralDiplomacy.Key(a, b);
            var baseline = BilateralDiplomacy.Opening(_scenario.Security, a, b);
            var score = BilateralDiplomacy.Score(a, b, baseline, null, relations);
            relations[key] = score.Shift(points);
            for (var k = 0; k < disputes.Length; k++)
            {
                var d = disputes[k];
                if (d.DomesticOpposition != null || !(d.SideA == a && d.SideB == b || d.SideA == b && d.SideB == a)) continue;
                disputes[k] = d with
                {
                    AttitudeA = Math.Clamp(d.AttitudeA + points, -100, 100),
                    AttitudeB = Math.Clamp(d.AttitudeB + points, -100, 100)
                };
            }
        }

        // Electoral observation follows the domestic review. Only confirmed irregularities count.
        var osce = Roster("OSCE");
        foreach (var id in osce)
        {
            var c = Get(id);
            var cycle = c.ElectionCycle;
            var violation = Recent(cycle?.RerunOrderedOn);
            var refusal = Recent(cycle?.LastElection) && c.Institutions?.Practice.Axes.InternationalOpenness < 30;
            if (!violation && !Recent(cycle?.LastElection)) continue;
            actions.Add(new("OSCE", id, date, violation ? "Election annulled" : refusal ? "Observers refused" : "Election observed"));
            Reputation(id, violation ? -3 : refusal ? -1 : .25);
        }

        // Annual transposition into business law requires a functioning legislature.
        // Leave scheduled reforms and their transition paths untouched.
        if (date.Month == 1 && world.Europe is { Dissolved: null } union)
            foreach (var (id, row) in union.Countries)
            {
                if (!row.Member || row.Support < 40) continue;
                var c = Get(id);
                if (c.Institutions is not { HasState: true, Transition: null } rules ||
                    c.ElectionCycle?.SuspendedOn != null || c.Assembly?.Caretaker == true) continue;
                var law = rules.Laws.Axes.Economic;
                if (law.Contracts >= 75) continue;
                var common = law with { Contracts = Math.Min(75, law.Contracts + 2) };
                var revised = rules.Laws with { Axes = rules.Laws.Axes with { Economic = common } };
                countries[_countryIndex[id]] = c with { Institutions = rules with { Laws = revised } };
                actions.Add(new("EU", id, date, "Contract law aligned"));
            }

        foreach (var body in new[] { "OAS", "MERCOSUR" })
        {
            var members = Roster(body);
            bool Crisis(string id) => Get(id).ElectionCycle?.SuspendedOn != null ||
                Get(id).Institutions?.HasState == false || Get(id).Politics?.Power is { Stability: < 15, CrisisMonths: >= 4 }
                    && Get(id).Institutions?.Practice.Axes.ExecutiveChecks < 25;
            foreach (var item in suspensions.Where(a => a.Body == body).ToArray())
                if (!members.Contains(item.Country) || !Crisis(item.Country))
                {
                    suspensions.Remove(item);
                    if (members.Contains(item.Country)) actions.Add(new(body, item.Country, date, "Rights restored"));
                }
            foreach (var id in members.Where(Crisis))
            {
                if (suspensions.Any(a => a.Body == body && a.Country == id)) continue;
                var voters = members.Where(v => !Crisis(v)).ToArray();
                var yes = voters.Where(v => (Get(v).Institutions?.Practice.Axes.ExecutiveChecks ?? 50) >= 35).ToArray();
                var passed = voters.Length > 0 && yes.Length * 3 >= voters.Length * 2;
                var vote = new OrganizationAction(body, id, date, passed ? "Rights suspended" : "Suspension rejected", yes.Length, voters.Length);
                actions.Add(vote);
                if (!passed) continue;
                suspensions.Add(vote);
                Reputation(id, -2);
                foreach (var voter in yes) Shift(id, voter, -2);
            }
        }

        var africa = Roster("OAU");
        if (date.Year >= 2002 && date.Month == 1 && au == null && africa.Count > 1)
        {
            var yes = africa.Count(id => Get(id).Institutions is { HasState: true, Practice.Axes.InternationalOpenness: >= 35 });
            if (3 * yes >= 2 * africa.Count) au = date;
            actions.Add(new("OAU", "*", date, au == null ? "Union proposal rejected" : "African Union established", yes, africa.Count));
        }

        var efta = Roster("EFTA");
        if (efta.Count < 2 || partner != null && (efta.Contains(partner) || Get(partner).Institutions?.HasState == false ||
            world.Europe?.Countries.GetValueOrDefault(partner)?.Member == true))
        {
            partner = null;
            signed = null;
        }
        if (partner == null && efta.Count > 1 && date.Month is 1 or 7)
        {
            var candidate = countries.Where(c => !efta.Contains(c.Id) && c.Institutions is { HasState: true, Practice.Axes.Economic.Trade: >= 50 }
                && world.Europe?.Countries.GetValueOrDefault(c.Id)?.Member != true &&
                world.Blocs?.Any(b => b.Id == "MERCOSUR" && b.Members.Contains(c.Id)) != true)
                .Select(c => (c.Id, Trade: c.EconomyReport?.Suppliers.Where(s => efta.Contains(s.Supplier)).Sum(s => s.DeliveredUsd) ?? 0))
                .Where(x => x.Trade > 0).OrderByDescending(x => x.Trade).FirstOrDefault();
            if (candidate.Id != null)
            {
                var yes = efta.Count(id => TradeDiplomacy.Pressure(Get(id)) < .72);
                if (yes == efta.Count) { partner = candidate.Id; signed = date; }
                actions.Add(new("EFTA", "*", date, partner == null ? "Agreement rejected" : "Trade agreement signed",
                    yes, efta.Count, candidate.Id));
            }
        }

        if (world.Power != null)
        {
            var producers = Roster("OPEC");
            foreach (var id in producers)
                if (world.Power.Countries.GetValueOrDefault(id) is { Quota: > 0 } book && book.Fuels[0].Production > book.Quota * 1.005)
                {
                    actions.Add(new("OPEC", id, date, "Oil quota exceeded"));
                    foreach (var peer in producers) Shift(id, peer, -.15);
                }
        }
        foreach (var result in security.InternationalDecisions ?? [])
        {
            if (!Recent(result.VotedOn)) continue;
            var proposal = _scenario.Security?.Proposals?.FirstOrDefault(p => p.Id == result.ProposalId);
            if (proposal?.BodyId is not ("UN" or "unsc")) continue;
            foreach (var vote in result.Votes)
                if (vote.Choice is VoteChoice.For or VoteChoice.Against)
                {
                    Shift(proposal.Sponsor, vote.CountryId, vote.Choice == VoteChoice.For ? .5 : -1);
                    actions.Add(new("UN", vote.CountryId, result.VotedOn, vote.Choice == VoteChoice.For ? "Voted in favour" : "Voted against",
                        result.Votes.Count(v => v.Choice == VoteChoice.For), result.Votes.Length, proposal.Sponsor));
                }
        }
        var council = _scenario.Security?.VotingBodies?.FirstOrDefault(b => b.Id == "unsc")?
            .EligibleSeats(date, security.Memberships ?? []).Where(s => _countryIndex.ContainsKey(s.CountryId)).ToArray() ?? [];
        var nato = security.DefensePacts?.FirstOrDefault(p => p.Id == "natoTreaty" && p.DissolvedOn == null);
        for (var k = 0; k < disputes.Length; k++)
        {
            var d = disputes[k];
            if (d.SideA == d.SideB || d.DomesticOpposition != null) continue;
            // Hear short wars at the first monthly session even if fighting has already ceased.
            var emergency = false;
            if (d.WarSince >= start && d.WarSince < date && d.Initiator is { } aggressor &&
                (aggressor == d.SideA || aggressor == d.SideB))
            {
                var victim = aggressor == d.SideA ? d.SideB : d.SideA;
                if (WarAccountability.Severe(d))
                {
                    emergency = true;
                    actions.Add(new("UN", aggressor, date, "Emergency consultations", Partner: victim));
                    actions.Add(new("UN", victim, date, "Emergency consultations", Partner: aggressor));
                }
                else if (Microstates.Includes(_scenario.Countries[_countryIndex[victim]]) &&
                    !Microstates.Includes(_scenario.Countries[_countryIndex[aggressor]]))
                {
                    emergency = true;
                    Reputation(aggressor, -6);
                    foreach (var seat in council.Where(s => s.CountryId != aggressor && s.CountryId != victim &&
                        Get(s.CountryId).Institutions?.HasState != false))
                        Shift(seat.CountryId, aggressor, -3);
                    actions.Add(new("UN", aggressor, date, "Emergency consultations", Partner: victim));
                    actions.Add(new("UN", victim, date, "Emergency consultations", Partner: aggressor));
                    if (d.PeaceOn == null)
                        disputes[k] = d = d with { MediationOfferedOn = date, LastConsultation = date };
                }
            }
            var withdrawal = emergency && security.Occupations?.Any(o => o.DisputeId == d.Id && o.WithdrawalOn >= date) == true;
            if (d.PeaceOn != null && !withdrawal) continue;
            if (nato != null && d.PeaceOn == null)
            {
                foreach (var session in d.Councils ?? [])
                    if (session.Treaty == nato.Name && Recent(session.On))
                        foreach (var response in session.Decisions)
                        {
                            var refused = response.Decision == CollectiveDefense.Declined;
                            actions.Add(new("NATO", response.CountryId, session.On, refused ? "Assistance declined" : "Alliance consultation",
                                Partner: session.Defender));
                            if (refused) Shift(response.CountryId, session.Defender, -3);
                        }
            }
            if (d.WarSince == null && Math.Min(d.AttitudeA, d.AttitudeB) > -60) continue;
            if (d.PeaceOn == null && (d.MediationOfferedOn == null || d.MediationOfferedOn < date.AddMonths(-6)))
            {
                var mediator = africa.Contains(d.SideA) && africa.Contains(d.SideB) ? "OAU" :
                    osce.Contains(d.SideA) && osce.Contains(d.SideB) ? "OSCE" :
                    nato != null && d.WarSince == null && (nato.Members.Contains(d.SideA) || nato.Members.Contains(d.SideB)) ? "NATO" : null;
                if (mediator != null)
                {
                    disputes[k] = d = d with { MediationOfferedOn = date, LastConsultation = date };
                    actions.Add(new(mediator, d.SideA, date, "Crisis consultations", Partner: d.SideB));
                    actions.Add(new(mediator, d.SideB, date, "Crisis consultations", Partner: d.SideA));
                }
            }
            // A separate modeled Council vote, never an extension of a historical resolution.
            if (d.WarSince is not { } since || !emergency && since > date.AddMonths(-6) || council.Length < 9) continue;
            var target = d.Initiator;
            var mission = withdrawal || d.AllQuietSince != null || d.Battles.Any(b => b.CeasefireUntil >= date);
            if (!mission && target != d.SideA && target != d.SideB) continue;
            VoteChoice Cast(OrganizationSeat seat)
            {
                var country = Get(seat.CountryId);
                if (country.Institutions?.HasState == false) return VoteChoice.Absent;
                if (!mission && seat.CountryId == target) return VoteChoice.Against;
                if (!mission && _countryIndex.ContainsKey(target!) &&
                    AccessModel.Affinity(_scenario, world, seat.CountryId, target!) > 60) return VoteChoice.Against;
                return country.Institutions?.Practice.Axes.InternationalOpenness < 30 ? VoteChoice.Abstain : VoteChoice.For;
            }
            var ballots = council.Select(s => (s.Permanent, Choice: Cast(s))).ToArray();
            var votes = ballots.Count(b => b.Choice == VoteChoice.For);
            if (votes < 9 || ballots.Any(b => b.Permanent && b.Choice == VoteChoice.Against)) continue;
            if (mission)
            {
                disputes[k] = d with
                {
                    MediationOfferedOn = date,
                    LastConsultation = date,
                    AttitudeA = Math.Min(100, d.AttitudeA + 1),
                    AttitudeB = Math.Min(100, d.AttitudeB + 1)
                };
                actions.Add(new("UN", d.SideA, date, "Peace monitoring mission", votes, council.Length, d.SideB));
                actions.Add(new("UN", d.SideB, date, "Peace monitoring mission", votes, council.Length, d.SideA));
            }
            else actions.Add(new("UN", target!, date, "Investment sanctions", votes, council.Length, target == d.SideA ? d.SideB : d.SideA));
        }
        foreach (var remedy in OrganizationPolicy.Remedies(_scenario, world))
        {
            actions.Add(remedy);
            actions.Add(remedy with
            {
                Country = remedy.Partner!,
                Partner = remedy.Country,
                Decision = remedy.Decision == "Compensation" ? "Tariff concession received" : "Retaliatory duty imposed by partner"
            });
        }
        return world with
        {
            Organizations = new([.. actions], [.. suspensions], au, partner, signed),
            Countries = [.. countries],
            Security = security with { Disputes = [.. disputes], DiplomaticRelations = relations.ToImmutable() }
        };
    }
}
