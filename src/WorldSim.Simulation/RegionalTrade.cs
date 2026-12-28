using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A regional treaty starts with sustained, observed trade or diplomatic
// contacts. Negotiations and ratification are different quarterly decisions.
// Only signed terms change the following customs settlement.
internal sealed class RegionalTrade
{
    private readonly Scenario _scenario;
    private readonly WorldState _world;
    private readonly Dictionary<string, CountryState> _states;
    private readonly ImmutableArray<WorldEvent>.Builder _events;
    private readonly HashSet<string> _barriers;
    private readonly HashSet<string> _blocked;
    private readonly ILookup<string, string> _customs;
    private readonly Dictionary<string, HashSet<string>> _trade = [];
    private readonly Dictionary<string, double> _scores = [];
    private readonly DateOnly _date;

    internal RegionalTrade(Scenario scenario, WorldState world, ImmutableArray<WorldEvent>.Builder events)
    {
        _scenario = scenario;
        _world = world;
        _date = world.Date;
        _events = events;
        _states = world.Countries.ToDictionary(c => c.Id);
        _barriers = Barriers(scenario, world);
        _blocked = world.Constitution?.Federations.SelectMany(f => f.Members).ToHashSet() ?? [];
        _customs = world.Countries.ToLookup(c => c.EconomyReport?.Customs?.Authority ?? c.Id, c => c.Id);
        foreach (var c in world.Countries)
        {
            if (c.EconomyReport is not { } economy) continue;
            foreach (var flow in economy.Suppliers.Where(s => s.DeliveredUsd > 0).OrderByDescending(s => s.DeliveredUsd)
                .ThenBy(s => s.Supplier, StringComparer.Ordinal).Take(6))
            {
                if (flow.Supplier == c.Id || !_states.ContainsKey(flow.Supplier)) continue;
                Add(c.Id, flow.Supplier);
                Add(flow.Supplier, c.Id);
            }
        }

        void Add(string id, string other)
        {
            if (!_trade.TryGetValue(id, out var set)) _trade[id] = set = [];
            set.Add(other);
        }
    }

    internal static HashSet<string> Barriers(Scenario scenario, WorldState world)
    {
        var pairs = new HashSet<string>();
        if (world.Security is not { } security) return pairs;
        foreach (var w in security.Disputes)
        {
            if (w.WarSince == null || w.WarSince > world.Date || w.PeaceOn != null || w.DomesticOpposition != null) continue;
            var parties = w.Members().Where(p => p.On <= world.Date).ToLookup(p => p.Ally, p => p.CountryId);
            foreach (var a in parties[w.SideA].Append(w.SideA))
                foreach (var b in parties[w.SideB].Append(w.SideB)) pairs.Add(BilateralDiplomacy.Key(a, b));
        }
        var active = (security.Sanctions ?? []).Where(s => s.ImplementedOn <= world.Date &&
            (s.EndedOn == null || s.EndedOn > world.Date)).Select(s => s.Id).ToHashSet();
        if (active.Count > 0)
            foreach (var embargo in (scenario.Security?.Sanctions ?? []).Concat((security.Measures ?? []).Select(m => m.Restriction)))
                if (active.Contains(embargo.Id)) pairs.Add(BilateralDiplomacy.Key(embargo.Issuer, embargo.Target));
        return pairs;
    }

    internal static Dictionary<string, HashSet<string>> Partners(Scenario scenario, WorldState world)
    {
        var result = new Dictionary<string, HashSet<string>>();
        HashSet<string>? barriers = null;
        foreach (var bloc in world.Blocs ?? [])
        {
            if (bloc.Dissolved != null || bloc.Id == "EU" || bloc.Members.Length < 2) continue;
            var members = OrganizationPolicy.Roster(scenario, world, bloc.Id);
            barriers ??= Barriers(scenario, world);
            foreach (var id in members)
            {
                if (!result.TryGetValue(id, out var partners)) result[id] = partners = [];
                foreach (var other in members)
                    if (other != id && !barriers.Contains(BilateralDiplomacy.Key(id, other))) partners.Add(other);
            }
        }
        return result;
    }

    private bool State(string id) => _states.TryGetValue(id, out var c) && c.Institutions?.HasState != false &&
        _world.Constitution?.Order?.Status(id)?.Lost != true;

    // A joint external tariff cannot be altered by a single government.
    // Neighbours with one tariff authority may consent as a whole.
    private bool Competent(string id, IReadOnlyCollection<string>? parties = null)
    {
        if (!State(id) || _blocked.Contains(id) || _world.Europe?.Countries.GetValueOrDefault(id)?.Member == true) return false;
        if (_states[id].EconomyReport?.Customs?.Authority is not { } authority) return true;
        if (authority == id) return true;
        return parties != null && _customs[authority].All(parties.Contains);
    }

    private bool Mandate(string id, IReadOnlyCollection<string>? parties = null) =>
        Competent(id, parties) && _states[id] is { GovernmentSupport: >= 35 } c &&
        c.Assembly is not ({ Caretaker: true } or { ConfidenceLostOn: not null } or { Constituent: true }) &&
        c.Institutions?.Government?.Suspended != true && c.Politics?.Direction?.Isolation is not > .65 &&
        c.Budget?.PaymentArrears is not > 0;

    private bool Barrier(string a, string b) => _barriers.Contains(BilateralDiplomacy.Key(a, b)) ||
        CivilRelations.Link(_states[a], b) is { Recognized: false } or { Border: < .15 } ||
        CivilRelations.Link(_states[b], a) is { Recognized: false } or { Border: < .15 };

    private bool Exchange(string a, string b) => _trade.TryGetValue(a, out var list) && list.Contains(b);

    // Score both governments, so a one-sided dependence cannot supply
    // consent from the more reluctant party.
    internal double Score(string a, string b)
    {
        var key = BilateralDiplomacy.Key(a, b);
        if (_scores.TryGetValue(key, out var cached)) return cached;
        if (!State(a) || !State(b) || Barrier(a, b)) return _scores[key] = 0;
        var left = _states[a];
        var right = _states[b];
        var l = CivilRelations.Link(left, b);
        var r = CivilRelations.Link(right, a);
        var trust = Math.Min(DiplomaticHistory.Trust(left, b), DiplomaticHistory.Trust(right, a));
        var reliability = Math.Min(DiplomaticHistory.Reliability(left), DiplomaticHistory.Reliability(right));
        var opinion = Math.Min(AccessModel.Affinity(_scenario, _world, a, b), AccessModel.Affinity(_scenario, _world, b, a));
        var commerce = Math.Max(l?.Commerce ?? 0, r?.Commerce ?? 0);
        var tension = Math.Max(l?.Dispute ?? 0, r?.Dispute ?? 0);
        var quiet = Math.Min(l?.QuietMonths ?? r?.QuietMonths ?? 0, r?.QuietMonths ?? l?.QuietMonths ?? 0);
        var allied = (_world.Security?.DefensePacts ?? []).Any(p => p.Since <= _date && p.Owes(a, b) && p.Owes(b, a));
        var raw = 18 + .21 * opinion + .20 * trust + .10 * reliability + 13 * commerce + (Exchange(a, b) ? 8 : 0)
            + (allied ? 5 : 0) + (l?.Accord == true || r?.Accord == true ? 5 : 0)
            + Math.Min(6, quiet / 4d) - 25 * tension;
        return _scores[key] = Math.Clamp(raw, 0, 100);
    }

    // Consult the sitting chamber. Executive-only orders still require a
    // functioning government. Never consult a future election result.
    private TreatyDecision Vote(string id, string motion, string[] members, bool binding)
    {
        var c = _states[id];
        var others = members.Where(m => m != id).ToArray();
        var relations = others.Average(m => Score(id, m));
        var stance = c.Institutions?.Practice.Axes.InternationalOpenness ?? 50;
        var benefit = .47 * relations + .23 * stance + .2 * c.GovernmentSupport +
            .1 * (c.Progress?.Reputation ?? 50) - 12 * (c.Politics?.Direction?.Isolation ?? 0)
            - 15 * (c.EconomyReport?.Funding?.Stress ?? 0);
        var willing = Mandate(id, members) && others.All(m => Score(id, m) > 18) && benefit >= (motion == "Mobility" ? 56 : 45);
        var chamber = c.Assembly;
        if (!binding || chamber == null || c.Institutions?.Government?.Charter?.Executive is
            ExecutiveModel.Party or ExecutiveModel.Royal or ExecutiveModel.Council && c.Politics?.Power.Competition is not >= 30)
            return new(id, c.GovernmentTerm, willing, 0, 0);
        var total = PoliticalBallots.Occupied(chamber);
        var yes = 0;
        foreach (var (party, held) in chamber.Seats)
        {
            if (held <= 0 || AssemblyState.Vacant(party) || c.Institutions?.Government?.SuppressedParty == party) continue;
            var group = c.Politics?.Parties.FirstOrDefault(p => p.Id == party);
            if (group?.Admitted == false) continue;
            var line = group?.Program;
            var preferences = line == null ? stance : (line.Openness + line.Integration +
                (motion == "Mobility" ? line.Migration : line.Market)) / 3;
            var cabinet = chamber.Cabinet?.Contains(party) == true || chamber.Confidence?.Backs(party, _date) == true;
            var vote = .46 * (benefit - 50) + .54 * (preferences - 50) + (cabinet ? 9 : -3);
            yes += (int)Math.Round(held * Math.Clamp(.5 + vote / 50, 0, 1));
        }
        return new(id, c.GovernmentTerm, willing && yes > total / 2, Math.Min(yes, total), total);
    }

    // The full membership has to approve each amendment. Elections,
    // accession to a customs union, loss of a mandate and a change of
    // signatories all require a new round under the new circumstances.
    private EconomicBloc Decide(EconomicBloc bloc)
    {
        if (bloc.Treaty is not { Pending: { } session } charter || session.Reviewed >= _date) return bloc;
        var binding = session.Stage == "Ratification";
        var parties = Parties(bloc, session.Motion, session.Sponsor);
        var changed = !session.Decisions.Select(x => x.Country).SequenceEqual(parties) ||
            session.Decisions.Any(d => !Competent(d.Country, parties) || d.Term != _states[d.Country].GovernmentTerm) ||
            (_world.Organizations?.Suspensions ?? []).Any(s => s.Body == bloc.Id && s.On <= _date && parties.Contains(s.Country));
        var elapsed = Months(session.Opened);
        if (!changed && Months(session.Reviewed) < 3) return bloc;
        var decisions = changed ? session.Decisions :
            parties.Select(id => Vote(id, session.Motion, parties, binding)).ToImmutableArray();
        var reason = changed ? "Mandate changed" : elapsed > 12 ? "Consultations expired" :
            !Connected(session.Motion, session.Sponsor, parties) ? "Insufficient trade links" :
            decisions.Any(d => !d.Approved) ? binding ? "Ratification refused" : "Government objection" : null;
        var stage = reason != null ? "Declined" : binding ? "Accepted" : "Ratification";
        var next = session with { Decisions = decisions, Reviewed = _date, Stage = stage, Reason = reason };
        charter = charter with { Sessions = charter.Sessions.SetItem(charter.Sessions.Length - 1, next) };
        if (reason != null)
        {
            Publish(bloc, session.Sponsor, "Regional trade negotiations suspended", reason);
            return bloc with { Treaty = charter, Dissolved = session.Motion == "Founding" ? _date : null };
        }
        if (!binding)
        {
            Publish(bloc, session.Sponsor, "Regional agreement submitted for ratification");
            return bloc with { Treaty = charter };
        }
        switch (session.Motion)
        {
            case "Founding":
                Publish(bloc, session.Sponsor, "Regional trade agreement signed");
                return bloc with
                {
                    Members = [.. parties], Treaty = charter with { Signed = _date, IndustrialRelief = .20, PrimaryRelief = .10 }
                };
            case "Accession":
                Publish(bloc, session.Sponsor, "Admission to economic bloc approved");
                return bloc with { Members = [.. parties], Former = bloc.Former.Remove(session.Sponsor), Treaty = charter };
            case "Mobility":
                Publish(bloc, session.Sponsor, "Labour mobility agreement signed");
                return bloc with { Treaty = charter with { LabourAccess = true } };
            default:
                Publish(bloc, session.Sponsor, "Members approve deeper tariff cuts");
                return bloc with
                {
                    Treaty = charter with
                    {
                        IndustrialRelief = Math.Min(.80, charter.IndustrialRelief + .20),
                        PrimaryRelief = Math.Min(.40, charter.PrimaryRelief + .10)
                    }
                };
        }
    }

    private bool Connected(string motion, string sponsor, string[] parties) => motion switch
    {
        "Founding" => parties.All(id => parties.Any(b => id != b && Exchange(id, b))),
        "Accession" => parties.Any(b => sponsor != b && Exchange(sponsor, b)),
        _ => true
    };

    private static string[] Parties(EconomicBloc bloc, string motion, string sponsor) => motion switch
    {
        "Founding" => [.. bloc.Treaty!.Founders],
        "Accession" => [.. bloc.Members.Append(sponsor).Distinct().Order(StringComparer.Ordinal)],
        _ => [.. bloc.Members.Order(StringComparer.Ordinal)]
    };

    private int Months(DateOnly on) => (_date.Year - on.Year) * 12 + _date.Month - on.Month;

    private EconomicBloc Invite(EconomicBloc bloc, string motion, string sponsor, HashSet<string> busy)
    {
        var charter = bloc.Treaty ?? new RegionalTreaty(bloc.Id, [], null, 0, 0, false, []);
        var parties = Parties(bloc, motion, sponsor);
        var signatures = parties.Select(id => new TreatyDecision(id, _states[id].GovernmentTerm, false, 0, 0));
        var discussion = new RegionalNegotiation(motion, sponsor, _date, _date, "Consultation", [.. signatures]);
        busy.UnionWith(parties);
        Publish(bloc, sponsor, motion switch
        {
            "Founding" => "Governments open regional trade talks",
            "Accession" => "Application to join economic bloc",
            "Mobility" => "Negotiations on labour mobility",
            _ => "Negotiations on deeper tariff cuts"
        });
        return bloc with { Treaty = charter with { Sessions = [.. charter.Sessions.TakeLast(11), discussion] } };
    }

    private void Publish(EconomicBloc bloc, string actor, string message, string? reason = null) =>
        _events.Add(new($"{_date:yyyyMMdd}/regional-trade/{bloc.Id}/{actor}/{message.Replace(' ', '-')}", "regional_trade", _date, actor, null,
            message, reason == null ? bloc.Label : $"{bloc.Label} · {reason}", null));

    // Long-run access requires recurring trade and an open, recognised
    // relationship. A single large order cannot found a common market.
    private bool Established(string a, string b)
    {
        if (!Exchange(a, b) || Score(a, b) < 55) return false;
        var left = CivilRelations.Link(_states[a], b);
        var right = CivilRelations.Link(_states[b], a);
        var window = (left?.DeliveryMonths ?? 0) | (right?.DeliveryMonths ?? 0);
        return Math.Max(left?.QuietMonths ?? 0, right?.QuietMonths ?? 0) >= 12 &&
            System.Numerics.BitOperations.PopCount((uint)(window & 0xfff)) >= 6;
    }

    private bool Recent(EconomicBloc bloc, string motion, string applicant)
    {
        if (bloc.Treaty == null) return false;
        foreach (var old in bloc.Treaty.Sessions)
            if (old.Motion == motion && old.Sponsor == applicant && Months(old.Reviewed) < 36) return true;
        return false;
    }

    private double Draw(string channel, string id) =>
        RandomEventCalendar.Sample(_scenario.EventSeed, _date, channel, id);

    internal EconomicBloc Membership(EconomicBloc old, int openingSize, bool freeTrade = false)
    {
        if (old.Dissolved != null || _date <= _scenario.Start || old.Members.IsEmpty) return old;
        var treaty = old.Treaty;
        // Loss of effective control interrupts a mandate but does not by itself
        // cancel a treaty. Only legally dissolved governments leave at once.
        var eligible = freeTrade || treaty?.New == true;
        var leaving = old.Members.Where(id => _world.Constitution?.Order?.Status(id)?.Status == "Dissolved" ||
            eligible && _world.Europe?.Countries.GetValueOrDefault(id)?.Member == true).ToHashSet(StringComparer.Ordinal);
        var annual = _date.Month == 1;
        if (!annual && leaving.Count == 0) return old;
        var present = old.Members.Where(id => !leaving.Contains(id) && State(id)).ToArray();
        var strains = present.Select(id =>
        {
            var country = _states[id];
            var broken = country.Society?.Relations.Where(r => old.Members.Contains(r.Partner)).Sum(r => r.Breaches) ?? 0;
            var disputes = country.EconomyReport?.Customs?.Disputes.Count(t =>
                old.Members.Contains(t.Respondent) && old.Members.Contains(t.Initiator)) ?? 0;
            var opposition = 1 - (country.Institutions?.Practice.Axes.InternationalOpenness ?? 50) / 100;
            var stress = country.EconomyReport?.Funding?.Stress ?? 0;
            var strain = .32 * opposition + .19 * stress + .14 * (1 - (country.Progress?.Reputation ?? 50) / 100)
                + .18 * Math.Min(2, broken) + .25 * Math.Min(2, disputes);
            var worst = present.Any(m => m != id && Barrier(m, id));
            if (worst) strain += .44;
            if (treaty?.New == true && present.Length > 1)
            {
                var mutual = present.Where(m => m != id).Average(m => Score(m, id));
                strain += Math.Clamp((52 - mutual) * .012, -.10, .45);
            }
            return (Id: id, Value: Math.Clamp(strain, 0, 1));
        }).ToArray();
        var cohesion = !annual ? old.Cohesion : .7 * old.Cohesion + .3 * (100 - 100 * strains.Select(s => s.Value).DefaultIfEmpty(1).Average());
        var years = !annual ? old.FractureYears : cohesion < 42 ? old.FractureYears + 1 : 0;
        if (annual)
            foreach (var (id, value) in strains)
                if (treaty?.New == true && !Competent(id, old.Members) ||
                    value > .56 && Draw("withdraw-" + old.Id, id) < (value - .56) * (1 - cohesion / 100))
                    leaving.Add(id);
        var members = old.Members.Except(leaving).ToImmutableArray();
        var dissolved = members.Length < (eligible ? 2 : 3) || years >= 3 || !eligible && members.Length * 2 < openingSize;
        foreach (var id in leaving.Order(StringComparer.Ordinal))
            Publish(old, id, "Member withdraws", "Membership conditions no longer met");
        if (dissolved)
        {
            Publish(old, old.Members[0], "Economic bloc dissolved", "Insufficient membership or cohesion");
            if (treaty?.Pending is { } pending)
                treaty = treaty with { Sessions = treaty.Sessions.SetItem(treaty.Sessions.Length - 1, pending with
                {
                    Reviewed = _date, Stage = "Declined", Reason = "Treaty dissolved"
                }) };
        }
        return old with
        {
            Members = dissolved ? [] : members,
            Former = [.. old.Former.Union(dissolved ? old.Members : old.Members.Where(leaving.Contains))],
            Cohesion = cohesion, FractureYears = years, Dissolved = dissolved ? _date : null, Treaty = treaty
        };
    }

    internal ImmutableArray<EconomicBloc> Review(ImmutableArray<EconomicBloc> current)
    {
        var result = current.ToBuilder();
        var busy = new HashSet<string>();
        for (var i = 0; i < result.Count; i++)
        {
            var old = result[i];
            if (old.Treaty?.Pending is not { } session) continue;
            busy.UnionWith(session.Decisions.Select(d => d.Country));
            result[i] = Decide(old);
        }
        if (_date.Month != 1 || _date <= _scenario.Start || _scenario.ReferenceExperiment) return result.ToImmutable();

        var owners = ArmyFormations.RegionOwners(_scenario);
        var neighbors = new HashSet<string>();
        foreach (var link in _scenario.Security?.FormationNetwork?.Links ?? [])
            if (!link.FleetOnly && owners.TryGetValue(link.From, out var a) && owners.TryGetValue(link.To, out var b) && a != b)
                neighbors.Add(BilateralDiplomacy.Key(a, b));
        bool Near(string a, string b) => neighbors.Contains(BilateralDiplomacy.Key(a, b));
        bool Free(string id) => !busy.Contains(id) && Mandate(id);
        var shared = new HashSet<string>();
        foreach (var bloc in result)
            foreach (var a in bloc.Members)
                foreach (var b in bloc.Members)
                    if (string.CompareOrdinal(a, b) < 0) shared.Add(BilateralDiplomacy.Key(a, b));

        // A connected applicant needs trade links to the current membership,
        // a regional route and a clear legal mandate. The EU retains its
        // separate accession, parliament and common tariff procedures.
        for (var index = 0; index < result.Count; index++)
        {
            var bloc = result[index];
            if (bloc.Id == "EU" || bloc.Dissolved != null || bloc.Members.Length < 2 || bloc.Cohesion < 50 ||
                !bloc.Members.All(m => !busy.Contains(m) && Mandate(m, bloc.Members)) || (_world.Organizations?.Suspensions ?? []).Any(s => s.Body == bloc.Id && s.On <= _date)) continue;
            var members = bloc.Members;
            var applicant = members.SelectMany(m => _trade.GetValueOrDefault(m) ?? []).Distinct()
                .Where(id => !members.Contains(id) && Free(id) && !Recent(bloc, "Accession", id) &&
                    members.Any(m => Near(id, m)) && members.Count(m => Established(id, m)) >= Math.Min(2, members.Length) &&
                    members.All(m => Score(id, m) > 25) && Draw("trade-application", bloc.Id + "/" + id) < .22)
                .OrderByDescending(id => members.Average(m => Score(id, m))).ThenBy(id => id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (applicant != null)
            {
                result[index] = Invite(bloc, "Accession", applicant, busy);
                continue;
            }
            if (bloc.Treaty is not { New: true, Signed: { } since } charter || Months(since) < 24 ||
                Months(charter.Sessions[^1].Reviewed) < 20 || bloc.Cohesion < 64) continue;
            var motion = charter.IndustrialRelief < .79 ? "Reduction" : "Mobility";
            if (motion == "Mobility" && (charter.LabourAccess || bloc.Cohesion < 72)) continue;
            if (Draw("trade-depth", bloc.Id) < .45) result[index] = Invite(bloc, motion, members[0], busy);
        }

        // Propose regional networks around a common trading partner. Work
        // only on live suppliers, not every possible triple of countries.
        var candidates = new List<(string Sponsor, string[] Founders, double Score)>();
        foreach (var (a, contacts) in _trade)
        {
            if (!Free(a) || contacts.Count < 2) continue;
            var eligible = contacts.Where(b => Free(b) && Near(a, b) && !shared.Contains(BilateralDiplomacy.Key(a, b)) &&
                Established(a, b)).OrderByDescending(b => Score(a, b)).ThenBy(b => b, StringComparer.Ordinal).Take(6).ToArray();
            for (var i = 0; i < eligible.Length; i++)
                for (var j = 0; j < i; j++)
                {
                    var b = eligible[i];
                    var c = eligible[j];
                    var other = Score(b, c);
                    if (other < 35 || shared.Contains(BilateralDiplomacy.Key(b, c))) continue;
                    string[] founders = [.. new[] { a, b, c }.Order(StringComparer.Ordinal)];
                    var probability = Math.Clamp((Score(a, b) + Score(a, c) + other - 134) / 250, .03, .4);
                    if (Draw("trade-founding", string.Join('/', founders)) >= probability ||
                        result.Any(existing => existing.Treaty is { New: true } prior && prior.Founders.SequenceEqual(founders)
                            && (existing.Dissolved == null || Months(existing.Dissolved.Value) < 60))) continue;
                    candidates.Add((a, founders, Score(a, b) + Score(a, c) + other));
                }
        }
        foreach (var (chair, founders, score) in candidates.OrderByDescending(c => c.Score)
            .ThenBy(c => c.Sponsor, StringComparer.Ordinal).ThenBy(c => string.Join('/', c.Founders), StringComparer.Ordinal))
        {
            if (founders.Any(busy.Contains)) continue;
            var label = string.Join('–', founders) + " · " + _date.Year;
            var id = FormattableString.Invariant($"trade-{string.Join('-', founders)}-{_date.Year}");
            var charter = new RegionalTreaty(label, [.. founders], null, 0, 0, false, []);
            var draft = new EconomicBloc(id, [], [], score / 3, 0, null) { Treaty = charter };
            result.Add(Invite(draft, "Founding", chair, busy));
        }
        return result.ToImmutable();
    }
}
