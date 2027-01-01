using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal sealed record Initiative(string Id, string Name, string Flag, double Base, double AnnualOpening, string[] Members, string[] Regions,
        Condition Requirement = Condition.Standard)
    {
        public bool Union => Regions.Length == 0;
        public string Kind => Requirement switch
        {
            Condition.Transfer => "Reunification",
            Condition.Recognition => "Recognition",
            Condition.Status => "Status referendum",
            _ => Union ? "Federation" : "Independence"
        };
    }

    // AnnualOpening is a conditional chance of getting a binding constitutional proposal
    // on the agenda AFTER two majority readings and institutional consent. These are
    // order-of-magnitude assumptions, never an unconditional probability of statehood.
    internal IEnumerable<Initiative> Initiatives()
    {
        yield return new("CAT", "Catalonia", "cat", 40, .06, ["ESP"], ["ES-B", "ES-GI", "ES-L", "ES-T"]);
        yield return new("TIB", "Tibet", "tib", 43, .012, ["CHN"], ["CN-XZ"]);
        yield return new("QUE", "Quebec", "ca-qc", 48, .12, ["CAN"], ["CA-QC"]);
        yield return new("BAS", "Basque Country", "bas", 34, .04, ["ESP"], ["ES-VI", "ES-SS", "ES-BI"]);
        yield return new("COR", "Corsica", "cor", 24, .025, ["FRA"], ["FR-2A", "FR-2B"]);
        yield return new("FLA", "Flanders", "fla", 29, .035, ["BEL"], ["BE-VAN", "BE-VOV", "BE-VBR", "BE-VLI", "BE-VWV"]);
        yield return new("ACE", "Aceh", "ace", 34, .04, ["IDN"], ["ID-AC"]);
        yield return new("KRD", "Iraqi Kurdistan", "krd", 46, .10, ["IRQ"], ["IQ-DA", "IQ-AR", "IQ-SU"]);
        yield return new("CSK", "Czechoslovakia", "cz", 25, .0002, ["CZE", "SVK"], []);
        var eu = _scenario.History?.Organizations.FirstOrDefault(o => o.Id == "EU");
        if (eu?.Members.Length > 1) yield return new("USE", "United States of Europe", "eu", 28, .002, [.. eu.Members], []);
        foreach (var plan in AdditionalInitiatives) yield return plan;
    }

    internal static bool ConstitutionalOpening(int seed, DateOnly date, string id, double annualOpening) =>
        RandomEventCalendar.Sample(seed, date, "constitutional-opening", id) < annualOpening;

    internal WorldState ReviewConstitution(WorldState world, int? probeSeed = null, Initiative[]? probes = null)
    {
        if (probes == null) world = ReviewStatusBallots(world);
        int seed = probeSeed ?? _scenario.EventSeed;
        var date = world.Date;
        var old = world.Constitution ?? new([], [], []);
        var processes = old.Processes.ToDictionary(p => p.Id);
        var federations = old.Federations.ToBuilder();
        var events = world.Events.ToBuilder();
        var states = old.States.ToBuilder();
        var decisions = new List<Independence>();
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var settled = new HashSet<string>();
        var year = date.Year;
        foreach (var proposal in probes ?? Initiatives())
        {
            if (proposal.Id == "BOU") continue; // consultative ballot under the peace agreement
            var plan = proposal;
            if (world.PlayerStates is { } ledger && plan.Members.Any(ledger.Reserved)) continue;
            var prior = processes.GetValueOrDefault(plan.Id);
            if (prior?.Stage is "Reunified" or "Independent" || prior?.Updated >= date || prior?.Stage == "Rejected" && year - prior.Updated.Year < 5) continue;
            var active = federations.FirstOrDefault(f => f.Id == plan.Id);
            // Trade membership defines the initial electorate only. Ratification
            // binds a specific set of governments, with its own rotation order.
            if (active != null) plan = plan with { Members = [.. active.Members] };
            else if (plan.Union && prior?.Stage == "Ratified") plan = plan with { Members = [.. prior.Members] };
            else if (plan.Id == "USE" && world.Blocs?.FirstOrDefault(b => b.Id == "EU") is { } eu)
            {
                if (eu.Dissolved != null || eu.Members.Length < 2)
                {
                    processes.Remove(plan.Id);
                    continue;
                }
                plan = plan with { Members = [.. eu.Members] };
                // A revised proposal needs fresh majorities from its participants.
                if (prior != null && !eu.Members.ToHashSet().SetEquals(prior.Members))
                    prior = prior with { Stage = "Monitoring", Mandates = [], Years = 0 };
            }
            if (plan.Members.Any(m => !countries.ContainsKey(m)) || countries.ContainsKey(plan.Id) ||
                plan.Regions.Any(r => !_regionIndex.TryGetValue(r, out var i) ||
                    _regionCountries[i] != _countryIndex[plan.Members[0]])) continue;
            var years = 0;
            var members = plan.Members.Select(m => countries[m]).ToArray();
            if (members.Any(c => c.Mandate != null)) continue;
            bool Unsettled(string id) => (world.Security?.Disputes ?? []).Any(d => d.Involves(id) && d.WarSince != null && d.PeaceOn == null);
            var conflict = members.Any(c => Unsettled(c.Id)) ||
                (world.Security?.Occupations ?? []).Any(o => plan.Regions.Contains(o.RegionId)) ||
                (world.Security?.Administration ?? []).Any(a => plan.Regions.Contains(a.RegionId)) ||
                (world.Security?.ContestedControl ?? []).Any(a => plan.Regions.Contains(a.RegionId));
            var blocked = plan.Regions.Length >= _scenario.Countries[_countryIndex[plan.Members[0]]].Regions.Length ||
                plan.Requirement == Condition.Transfer && world.Security == null ||
                members.Any(c => old.Order?.Status(c.Id)?.Lost == true || c.Institutions?.HasState != true || c.Development == null || c.Politics == null) ||
                plan.Members.Any(m => settled.Contains(m) || federations.Any(f => f.Id != plan.Id && f.Members.Contains(m)));
            if (blocked || conflict)
            {
                if (prior?.Stage == "Monitoring") processes.Remove(plan.Id);
                else if (active == null && prior is { Stage: not "Rejected" })
                    Publish("Rejected", "The constitutional process stopped because sovereignty or civil authority is unsettled.", prior.Mandates);
                continue;
            }
            // A multi-year public mood is independent of the annual ballot and reacts gradually.
            var period = new DateOnly(Math.Max(1, year - year % 6), 1, 1);
            var swing = 32 * (RandomEventCalendar.Sample(seed, period, "constitutional-mood", plan.Id) - .5);
            var votesByArea = ImmutableArray.CreateBuilder<Mandate>();
            string? obstacle = null;
            foreach (var c in members)
            {
                var axes = c.Institutions!.Practice.Axes;
                var life = c.Politics!;
                var power = life.Power;
                var support = plan.Base + swing;
                var nationalVote = plan.Union || c != members[0];
                var opinion = life.Parties.Sum(p => p.Support *
                    (nationalVote ? p.Program.Integration : p.Program.Devolution)) / 100;
                var consent = true;
                var turnout = life.Turnout;
                var electorate = c.Id;
                if (nationalVote)
                {
                    var trust = plan.Members.Where(m => m != c.Id).Average(m => Trust(c, m));
                    var partners = c.EconomyReport?.Suppliers ?? [];
                    var share = partners.Where(p => plan.Members.Contains(p.Supplier)).Sum(p => p.DeliveredUsd) /
                        Math.Max(.001, partners.Sum(p => p.DeliveredUsd));
                    support += .27 * (opinion - 50) + .25 * (trust - 50) + 10 * share
                        + .16 * (axes.InternationalOpenness - 50) + .12 * (power.Stability - 50);
                    consent = trust >= 45 && axes.Competition >= 40 && opinion >= 42 &&
                        !partners.Any(p => plan.Members.Contains(p.Supplier) && p.Quota == 0);
                    if (plan.Requirement == Condition.Transfer) support += 15;
                    if (plan.Requirement is Condition.Treaty or Condition.Market &&
                        (axes.CivilLiberties < 40 || power.Stability < 40 || axes.InternationalOpenness < 40))
                    {
                        consent = false;
                        obstacle = "Every member needs stable institutions, civil liberties and openness to integration.";
                    }
                    if (plan.Requirement == Condition.Market && (share <= 0 ||
                        members.Max(m => m.IncomeTaxRate) - members.Min(m => m.IncomeTaxRate) > .15))
                    {
                        consent = false;
                        obstacle = "A common market needs mutual trade and closer income tax rates.";
                    }
                }
                else
                {
                    var ids = plan.Regions.Select(r => _regionIndex[r]).ToArray();
                    long People(int i) => Math.Max(0, _regions[i].Population + presence.GetValueOrDefault(_regions[i].Id));
                    var pop = ids.Sum(People);
                    var national = c.Development!.Observation;
                    var satisfaction = ids.Sum(i => People(i) * world.Regions[i].Satisfaction) / Math.Max(1, pop);
                    var output = ids.Sum(i => world.Regions[i].NominalOutput) / world.Currencies[_countryCurrencies[_countryIndex[c.Id]]].UnitsPerDollar;
                    var relative = output / Math.Max(.001, national.NominalOutputUsd) * national.Population / Math.Max(1, pop);
                    if (ids.Length == 1 && world.Regions[ids[0]].Community?.Autonomy is { } home)
                        support += 22 * (home.Support - .35) + 10 * (home.OwnRevenue / Math.Max(.001, home.Spending) - .65)
                            - 4 * Math.Max(0, 1 - home.FoodMonths);
                    var votes = life.Regions.Where(r => plan.Regions.Contains(r.Id)).ToArray();
                    if (votes.Length > 0) turnout = votes.Sum(r => r.Turnout * r.Eligible) / Math.Max(1, votes.Sum(r => r.Eligible));
                    if (votes.Length > 0)
                    {
                        var local = votes.Sum(r => r.Eligible * life.Parties.Select((p, index) =>
                            p.Organization is { Origin: "Separatist", Home: var home } && home == r.Id ? r.Support[index] : 0).Sum());
                        support += Math.Min(8, .18 * local / Math.Max(1, votes.Sum(r => r.Eligible)));
                    }
                    var identity = ids.Sum(i => People(i) * ((world.Regions[i].District?.Identity ?? 60) - 60)) / Math.Max(1, pop);
                    var barriers = ids.Sum(i => People(i) * Math.Max(0, (world.Regions[i].Communities?.Grievance ?? 0) - 16)) / Math.Max(1, pop);
                    support += .13 * barriers + .12 * identity + .16 * (65 - satisfaction) + .13 * (60 - c.GovernmentSupport)
                        + .10 * (50 - axes.Decentralization) + .12 * (opinion - 50)
                        + Math.Min(8, Math.Abs(relative - 1) * 12) + .10 * (55 - power.Stability);
                    if (plan.Requirement == Condition.Transfer) electorate = "NIR";
                    var islands = plan.Id is "XAL" or "XFO";
                    var services = ids.Average(i => Math.Min(world.Regions[i].HealthCoverage, world.Regions[i].EducationCoverage));
                    var crisis = power.Stability < 40 || power.Legitimacy < 35;
                    var requirement = plan.Requirement switch
                    {
                        Condition.Crisis when !crisis => "The national government retains sufficient stability and legitimacy.",
                        Condition.Partition when !old.States.Any(s => s.Id == "FLA") => "A Belgian settlement requires prior separation of Flanders.",
                        Condition.Autonomy when axes.Decentralization >= 50 && !crisis => "Regional autonomy remains intact.",
                        Condition.Services when services < .50 || axes.Decentralization < 35 => "Public services or local powers are insufficient.",
                        Condition.Revenue when relative < .55 || services < .50 => "Local output or service coverage is insufficient for self-government.",
                        Condition.Supply when ids.Any(i => world.Regions[i].EnergyCoverage < .80) => "Energy supply remains insecure.",
                        Condition.Fiscal when Math.Abs(relative - 1) < .10 && c.BudgetBalance >= 0 => "No significant fiscal or regional income imbalance.",
                        Condition.Opening when axes.InternationalOpenness < 50 || axes.Competition < 50 => "Political competition and external market access are limited.",
                        Condition.Transfer when Trust(c, members[1].Id) < 45 || axes.CivilLiberties < 50 => "Cross-border trust or civil rights guarantees are insufficient.",
                        _ => null
                    };
                    obstacle ??= requirement;
                    // A closed central government can veto a vote unless a severe legitimacy crisis opens talks.
                    consent = (axes.Competition >= 40 && axes.CivilLiberties >= 40 || power.Stability < 30 && power.Legitimacy < 38)
                        && (islands ? pop > 0 && services >= .50 : pop >= 50000)
                        && pop < national.Population && relative > .18 && output > 0 && requirement == null;
                    if (plan.Requirement == Condition.Districts)
                    {
                        foreach (var i in ids)
                        {
                            var district = world.Regions[i];
                            var local = votes.FirstOrDefault(v => v.Id == district.Id);
                            Record(district.Id, support + .25 * (satisfaction - district.Satisfaction),
                                local?.Turnout ?? turnout, consent && People(i) > 0);
                        }
                        continue;
                    }
                }
                Record(electorate, support, turnout, consent);
            }
            void Record(string area, double support, double turnout, bool consent)
            {
                var last = prior?.Mandates.FirstOrDefault(v => v.Member == area)?.Support;
                var poll = Math.Clamp(last.HasValue ? .5 * last.Value + .5 * support : support, 0, 100);
                votesByArea.Add(new(area, poll, Math.Clamp(turnout, 0, 100), consent));
            }
            var mandates = votesByArea.ToImmutable();
            var minimum = mandates.Min(v => v.Support);
            var approved = mandates.All(v => v.Consent);
            // Puerto Rico votes on three options. Only independence changes the world map.
            var statusVote = plan.Requirement == Condition.Status;
            var admissionShare = statusVote ? Math.Clamp(.51 - swing / 200, .35, .65) : 0;
            var statehood = (100 - minimum) * admissionShare;
            var majority = minimum + statehood >= 50;
            years = majority ? (prior?.Updated.Year == year - 1 ? prior.Years : 0) + 1 : 0;
            if (active != null)
            {
                var cohesion = .8 * active.Cohesion + .2 * mandates.Average(v => v.Support);
                var chair = plan.Members[((year - active.Since.Year) / 4) % members.Length];
                federations[federations.IndexOf(active)] = active with
                {
                    Chair = chair,
                    Cohesion = cohesion,
                    IncomeTaxTarget = members.Average(c => c.IncomeTaxRate)
                };
                processes[plan.Id] = prior != null
                    ? prior with { Updated = date, Members = active.Members, Mandates = mandates }
                    : new(plan.Id, plan.Name, plan.Kind, active.Members, [], "Federation", 0, date, mandates,
                        "Annual review of the federation.", "");
                continue;
            }
            if (prior?.Stage == "Negotiations")
            {
                if (!approved || !majority)
                    Publish("Rejected", "Negotiations failed to retain a majority and consent from every participating government.", mandates);
                else
                {
                    var ballots = mandates.Select(v => v with
                    {
                        Support = Math.Clamp(v.Support + 6 * (RandomEventCalendar.Sample(seed, date,
                            "constitutional-vote", plan.Id + v.Member) - .5), 0, 100)
                    }).ToImmutableArray();
                    if (ballots.All(v => v.Support >= 55 && v.Turnout >= 50))
                        Publish("Ratified", "All required referendums passed the 55% threshold with at least 50% turnout.", ballots);
                    else if (statusVote && ballots[0].Turnout >= 50)
                    {
                        var yes = ballots[0].Support;
                        var admission = (100 - yes) * admissionShare;
                        var outcome = admission >= 55 ? "The island petitions for statehood within the United States." :
                            "The existing territorial status remains in place.";
                        Publish("Rejected", FormattableString.Invariant(
                            $"Independence {yes:F1}%, US statehood {admission:F1}%, current status {100 - yes - admission:F1}%. {outcome}"), ballots);
                    }
                    else Publish("Rejected", "At least one referendum missed the 55% majority or 50% turnout threshold.", ballots);
                }
            }
            else if (prior?.Stage is "Ratified" or "Recognition")
            {
                if (!approved || minimum < 50)
                    Publish("Rejected", "The transition lost its mandate before the settlement took effect.", mandates);
                else if (plan.Requirement == Condition.Recognition && prior.Stage == "Ratified")
                    Publish("Recognition", "The local administration and central government agreed on status. External recognition is under review.", mandates);
                else if (prior.Stage == "Recognition" && countries.Values.Count(c => c.Id != plan.Members[0] &&
                    c.Institutions?.HasState == true && Trust(c, plan.Members[0]) >= 60) < 3)
                    Publish("Rejected", "Too few diplomatic partners supported the agreed status.", mandates);
                else
                {
                    settled.UnionWith(plan.Members);
                    if (plan.Union)
                    {
                        federations.Add(new(plan.Id, plan.Name, plan.Flag, [.. plan.Members], date, plan.Members[0],
                            mandates.Average(v => v.Support), members.Average(c => c.IncomeTaxRate)));
                        Publish("Federation", "Member governments transferred sovereignty to a federation with a common tax policy and a rotating presidency.", mandates);
                    }
                    else if (plan.Requirement == Condition.Transfer)
                    {
                        const string basis = "Separate votes in Northern Ireland and Ireland approved reunification.";
                        var security = world.Security!;
                        var transfer = plan.Regions.Select(r => new RegionalAdministration(r, plan.Members[0],
                            plan.Members[1], plan.Members[1], prior.EventId, date, basis, plan.Members[1]));
                        world = world with { Security = security with { Administration = [.. security.Administration ?? [], .. transfer] } };
                        Publish("Reunified", basis, prior.Mandates);
                    }
                    else
                    {
                        var state = new Independence(plan.Id, plan.Name, plan.Flag, plan.Members[0], [.. plan.Regions], date);
                        if (probes == null) state = Settlement(world, state);
                        decisions.Add(state);
                        states.Add(state);
                        Publish("Independent", "The agreed border took effect. Residents and local production stay in place. The new state assumes its share of debt and keeps the existing currency.", prior.Mandates);
                    }
                }
            }
            else if (years >= (plan.Requirement == Condition.Mandate ? 3 : 2) && approved && ConstitutionalOpening(seed, date, plan.Id, plan.AnnualOpening))
                Publish("Negotiations", "A sustained majority and government consent opened negotiations on a constitutional settlement.", mandates);
            else
                Publish("Monitoring", !approved ? obstacle ?? "Institutional consent or economic viability is missing." :
                    !majority ? "The proposal lacks a sustained majority." : years < 2 ?
                    "A majority for change emerged in the latest review." : "A majority supports the proposal, but no binding talks were authorised.", mandates);
            continue;

            void Publish(string stage, string reason, ImmutableArray<Mandate> votes)
            {
                var id = prior?.EventId ?? "";
                if (stage != "Monitoring" || prior?.Stage == "Rejected")
                {
                    id = FormattableString.Invariant($"{date:yyyyMMdd}/constitution/{plan.Id}");
                    events.Add(new(id, "constitutional_change", date, plan.Members[0], plan.Regions.FirstOrDefault(),
                        plan.Name + " · " + stage, reason, string.IsNullOrEmpty(prior?.EventId) ? null : prior.EventId,
                        PartnerCountryId: plan.Members.Length > 1 ? plan.Members[1] : stage == "Independent" ? plan.Id : null));
                }
                processes[plan.Id] = new(plan.Id, plan.Name, plan.Kind,
                    [.. plan.Members], [.. plan.Regions], stage, stage == "Rejected" ? 0 : years, date, votes, reason, id);
            }
        }
        var result = world with { Constitution = new([.. processes.Values], states.ToImmutable(), federations.ToImmutable()) { Order = old.Order }, Events = events.ToImmutable() };
        // Conditional sensitivity experiments hold the February economy fixed and
        // reproduce the electoral stages without reassigning stocks.
        if (probes != null) return result;
        foreach (var decision in decisions)
            result = Separate(result, decision, processes[decision.Id].Mandates);
        var reviewed = ReviewStatehood(result);
        if (_securityMap == null || reviewed.Security is not { } current) return reviewed;
        // All routes to independence (including regional movements) have
        // now settled. Recount both rosters using the new territorial map.
        if (reviewed.Countries.Length != world.Countries.Length)
        {
            current = For(reviewed)._securityMap!.RecountStations(current, date);
            reviewed = reviewed with { Security = current };
        }
        else if (current.Administration == world.Security?.Administration) return reviewed;
        var notices = reviewed.Events.ToBuilder();
        // Unpaid separations can involve several regions in the same close.
        // None of today's other successors can be used as a receiving depot.
        if (reviewed.Countries.Length != world.Countries.Length && _securityMap.Nuclear is { } nuclear &&
            reviewed.Constitution is { } constitution)
        {
            foreach (var departure in constitution.States)
                if (departure.Since == date)
                    foreach (var area in departure.Regions)
                        current = nuclear.WithdrawRegion(current, departure.Parent, area, date, constitution.States, notices, out _);
        }
        var guarded = _securityMap.ReviewStorageControl(current, date, notices, reviewed.Constitution?.States ?? []);
        return ReferenceEquals(reviewed.Security, guarded) ? reviewed : reviewed with { Security = guarded, Events = notices.ToImmutable() };

        double Trust(CountryState c, string partner)
        {
            var opening = _scenario.Security?.OpeningRelationships?.GetValueOrDefault(c.Id, []) ?? [];
            var score = BilateralDiplomacy.Score(c.Id, partner, opening.FirstOrDefault(r => r.PartnerId == partner),
                null, world.Security?.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty);
            return c.Society?.Relations.FirstOrDefault(r => r.Partner == partner)?.Trust ?? 50 + .4 * score.FromFirst;
        }
    }

    private static WorldState FederalPolicy(WorldState world)
    {
        if (world.Constitution is not { Federations.Length: > 0 } changes) return world;
        var countries = world.Countries.ToBuilder();
        foreach (var f in changes.Federations)
        {
            var members = f.Members.ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < countries.Count; i++)
            {
                var c = countries[i];
                if (!members.Contains(c.Id) || c.Institutions?.HasState != true) continue;
                // The federal income-tax corridor narrows as political cohesion rises.
                var band = .01 + .04 * (1 - f.Cohesion / 100);
                var rate = Math.Clamp(c.IncomeTaxRate, f.IncomeTaxTarget - band, f.IncomeTaxTarget + band);
                countries[i] = c with { IncomeTaxRate = c.IncomeTaxRate + .25 * (rate - c.IncomeTaxRate) };
            }
        }
        return world with { Countries = countries.ToImmutable() };
    }
}
