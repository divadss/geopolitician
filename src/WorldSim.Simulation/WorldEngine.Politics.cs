using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState ClosePolitics(WorldState world, int[][]? moved, IReadOnlySet<string>? occupied)
    {
        if (_scenario.Id != "world-2000") return world;
        var countries = world.Countries.ToArray();
        var armed = world.Security?.Defense.Where(f => f.ActivePersonnel > 0 && !_protectiveGuards.Contains(f.CountryId))
            .Select(f => f.CountryId).ToHashSet(StringComparer.Ordinal);
        var reports = new ImmutableArray<WorldEvent>.Builder?[countries.Length];
        var changes = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var agreements = world.PlayerStates?.States.Where(p => p.Office?.Agreement != null)
            .ToDictionary(p => p.Id, p => p.Office!.Agreement!, StringComparer.Ordinal);
        ForCountries(index =>
        {
            var country = countries[index];
            if (country is not { Institutions.HasState: true, Development: not null, EconomyReport: not null })
            {
                countries[index] = country with
                {
                    Politics = null,
                    Access = country.Institutions?.HasState == false ? null : country.Access,
                    DomesticAccess = country.Institutions?.HasState == false ? null : country.DomesticAccess
                };
                return;
            }
            var events = reports[index] = ImmutableArray.CreateBuilder<WorldEvent>();
            var month = new PoliticalMonth(_scenario.Countries[index], country, world.Date, _scenario.EventSeed, events)
            {
                UseSimd = _useSimd,
                NegotiatedCabinet = agreements?.GetValueOrDefault(country.Id) is { } deal &&
                    CoalitionPolitics.InForce(deal, country),
                ActiveArmy = armed?.Contains(country.Id) == true,
                OccupiedRegions = occupied,
                Attacked = (country.Institutions?.Government?.Charter ?? _scenario.Countries[index].Charter)
                    is { Neutrality: not NeutralityRule.None } && world.Security?.Disputes.Any(d =>
                    d.WarSince != null && d.Initiator != country.Id && d.Initiator != null &&
                    (d.SideA == country.Id || d.SideB == country.Id) && (d.PeaceOn == null || d.PeaceOn.Value.Year >= world.Date.Year - 3)) == true
            };
            var regions = moved?[index] ?? _countryRegions[index].RegionIndexes;
            var definition = _scenario.Countries[index];
            var zone = definition.Access?.Zone;
            var zoneShare = zone is null ? 0 : regions.Where(i => _regions[i].Id == zone).Sum(i => world.Regions[i].RealOutput)
                / Math.Max(1e-8, regions.Sum(i => world.Regions[i].RealOutput));
            var settled = month.Close(regions.Select(i => (_regions[i], world.Regions[i],
                Math.Max(0, _regions[i].Population + changes.GetValueOrDefault(_regions[i].Id)))));
            settled = PoliticalDirection.Close(settled, world.Date, _scenario.EventSeed, events, month.ActiveArmy);
            countries[index] = settled with
            {
                Access = AccessModel.Close(definition, settled, world, zoneShare),
                DomesticAccess = definition.Access == null ? AccessModel.CloseDomestic(settled) : null
            };
        });
        var published = world.Events.ToBuilder();
        foreach (var events in reports) if (events != null) published.AddRange(events);
        return world with { Countries = [.. countries], Events = published.ToImmutable() };
    }
}

internal sealed partial class PoliticalMonth(CountryDefinition country, CountryState state, DateOnly date, int seed,
    ImmutableArray<WorldEvent>.Builder events)
{
    internal bool NegotiatedCabinet { get; init; }
    internal bool Attacked { get; init; }
    internal bool ActiveArmy { get; init; }
    internal IReadOnlySet<string>? OccupiedRegions { get; init; }
    private readonly PoliticalLife? prior = state.Politics;
    private readonly PoliticalAxes axes = state.Institutions!.Practice.Axes;
    private readonly EconomicReport economy = state.EconomyReport!;
    private readonly Development society = state.Development!;
    private readonly List<PoliticalRecord> records = [];
    private readonly PoliticalSystem system = state.Institutions?.Government is { NewConstitution: true } charter
        ? CharterBallot.Rules(charter, state.Institutions, date)
        : PoliticalBallots.Apply(PoliticalBallots.Rules(country, state.Institutions!.Practice.Axes.Competition, state.Assembly),
            Legislation.Current(state.Institutions).Ballot, date);
    private readonly RepresentationRules? Representation = state.Institutions?.Government is { NewConstitution: true } g
        ? g.Charter?.Representation : state.Institutions?.Government?.Charter?.Representation ?? country.Charter?.Representation;
    private Statutes Charter => Legislation.Current(state.Institutions);
    private double Draw(string key) => RandomEventCalendar.Sample(seed, date, key, country.Id);
    private static double Score(double value) => Math.Clamp(value, 0, 100);
    private static double Adjust(double current, double target, double rate) => Score(current + (target - current) * rate);

    // A licensed private supply network is costly to dismantle. Where it can
    // trade and households buy outside the ration system it has political
    // leverage over annual decisions on licences and joint ventures.
    internal static double CommercialPressure(InstitutionRules rules, double planning, double rationing)
    {
        var firms = .6 * rules.Ownership.Industry.Private + .4 * rules.Ownership.Services.Private;
        var reach = Math.Min(planning, 1 - firms) * firms * rules.Axes.InternationalOpenness / 100;
        return Math.Clamp(10 * reach * (1 - rationing), 0, 1.4);
    }

    private InstitutionState EconomicReform(InstitutionState institutions, PowerBalance power,
        ImmutableArray<PoliticalParty> parties)
    {
        if (date.Month != 1 || institutions.Transition != null || state.PublicAffairs?.EconomicPolicy != null)
            return institutions;
        var access = state.CivicAccess;
        var planning = state.PublicAffairs?.Production?.Planning ?? access?.Planning ?? 0;
        if (planning < .1) return institutions;
        var factions = parties.MaxBy(p => p.Base)?.Organization?.Wings;
        if (factions is not { Count: >= 3 }) return institutions;
        var reform = factions[0].Share + .35 * factions[2].Share - factions[1].Share - 11;
        var pressure = (access?.InformalShare ?? 0) + (access?.Malnutrition ?? 0) - .4 * (access?.PatronDependence ?? 0);
        var commercial = CommercialPressure(institutions.Practice, planning, access?.Rationing ?? 0);
        var change = Math.Clamp(.036 * reform + 2.5 * pressure + .020 * (power.ReformPressure - 45)
            + commercial - 2 * (society.Pressure?.Severity ?? 0), -2, 2);
        // Gradual changes in licences and joint ventures do not alter election rules.
        // A lack of legal private ownership does not imply a further annual
        // nationalisation. Reforms slow as they approach either extreme.
        change *= Math.Clamp((change > 0 ? planning : 1 - planning) * 2, .08, 1);
        if (Math.Abs(change) < .15) return institutions;
        OwnershipShares Shift(OwnershipShares shares)
        {
            var transfer = Math.Clamp(change / 100, -shares.Private, shares.Public);
            return shares with { Private = shares.Private + transfer, Public = shares.Public - transfer };
        }
        InstitutionRules Apply(InstitutionRules rules)
        {
            var a = rules.Axes;
            var freedom = a.Economic;
            return rules with
            {
                Axes = a with
                {
                    MarketCoordination = Score(a.MarketCoordination + change),
                    InternationalOpenness = Score(a.InternationalOpenness + .85 * change),
                    Economic = freedom with
                    {
                        BusinessEntry = Score(freedom.BusinessEntry + change),
                        Trade = Score(freedom.Trade + .85 * change),
                        Choice = Score(freedom.Choice + change)
                    }
                },
                Ownership = new(Shift(rules.Ownership.Industry), Shift(rules.Ownership.Services))
            };
        }
        return institutions with { Practice = Apply(institutions.Practice), Laws = Apply(institutions.Laws) };
    }

    private void Record(string kind, string detail, bool publish = false)
    {
        records.Add(new(date, kind, detail));
        if (publish)
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/politics/{country.Id}/{records.Count}"),
                "political_change", date, country.Id, null, kind, detail, null));
    }

    private double Experience(string role) => 20 + 60 * Draw(role + "experience");

    private Politician Person(string role, string? holder = null, string? outgoing = null) =>
        new(holder ?? country.Leadership?.NameFor(date, role, outgoing) ?? LeadershipProfile.OfficeKey(date, role, outgoing),
            37 + (int)(Draw(role) * 29),
            72 + 28 * Draw(role + "health"), Experience(role), 25 + 70 * Draw(role + "ambition"),
            30 + 50 * Draw(role + "appeal"));

    private Politician Age(Politician leader) => date.Month != 1 ? leader : leader with
    {
        Age = leader.Age + 1,
        Experience = Score(leader.Experience + 2),
        Health = Score(leader.Health - .4 - Math.Max(0, leader.Age - 55) * .14)
    };

    internal CountryState Close(IEnumerable<(RegionDefinition, RegionState, long)> regions)
    {
        var inflation = economy.Inflation ?? 0;
        var growth = economy.AnnualGrowth ?? 0;
        var pressure = society.Pressure?.Severity ?? 0;
        var issue = LeadingIssue();
        var performance = Score(state.GovernmentSupport + Math.Clamp(65 * (growth - .025) +
            36 * (economy.AnnualWageGrowth ?? 0) - 65 * Math.Max(0, inflation - .035), -22, 12) - pressure * 10 - 24 * (state.Society?.Civic?.Risk ?? 0));
        var memory = Adjust(prior?.Memory ?? state.GovernmentSupport, performance - 12 * (state.Progress?.CrisisMemory ?? 0), .09);
        var power = Balance(memory, out var succession);
        if (economy.Petroleum is { } oil)
        {
            var capture = Math.Max(0, oil.Control - .38);
            power = power with
            {
                Competition = Score(power.Competition - 2 * capture),
                MediaControl = Score(power.MediaControl + 2.5 * capture),
                Patronage = Score(power.Patronage + capture),
                Stability = Score(power.Stability - 4 * oil.Stress - 1.2 * oil.Polarization - (oil.StrikeMonths > 0 ? 8 : 0))
            };
        }
        var parties = Organize(power, memory, issue);
        var suspended = state.Institutions?.Government?.Suspended == true;
        var originalCharter = state.Institutions?.Government?.NewConstitution != true;
        var charter = state.Institutions?.Government?.Charter ?? country.Charter;
        var federation = !suspended && originalCharter && charter?.Structure == StateStructure.Federal &&
            Representation?.Renewal != null && system.UpperSeats > 0 ? country.Assembly?.Map?.Federal : null;
        var snapshot = federation != null ? regions.ToArray() : null;
        var electorate = Survey(snapshot ?? regions, parties, power, memory);
        var polls = Polls(parties, electorate.Regions, power);
        presidential = suspended || snapshot != null ? null : Negotiate(polls, power);
        if (presidential != null)
        {
            var drag = presidential.Crisis ? 3 : presidential.MinorityMonths > 0 ? .55 : -.22;
            power = power with { Stability = Score(power.Stability - drag) };
            if (presidential.Crisis && prior?.PresidentialPact?.Crisis != true)
                Record("Cabinet", "Presidential coalition crisis", true);
        }
        var cabinet = Ministers(polls, power);
        static string LocalResults(int count) => count == 1
            ? "Results recorded for 1 region." : $"Results recorded for {count} regions.";
        if (electorate.Regional > 0) Record("Regional election", LocalResults(electorate.Regional));
        if (electorate.Municipal > 0) Record("Municipal election", LocalResults(electorate.Municipal));
        var trust = Adjust(prior?.Trust ?? 60, .4 * memory + .35 * cabinet.Average(m => m.Integrity)
            + .25 * (100 - power.Corruption), .12);
        var congress = snapshot == null ? null : FederalElections.Close(prior, date, polls, electorate.Regions,
            snapshot.ToDictionary(r => r.Item1.Id, r => r.Item3), federation!, Representation!.Renewal!,
            system.Act?.Seats ?? country.Assembly!.Opening.Size);
        if (congress != null)
        {
            congress = FederalPolitics.Close(congress, prior?.Congress, country, state, polls, electorate.Regions, date, seed);
            if (congress.Appropriations != (prior?.Congress?.Appropriations ?? "Funded"))
                Record("Federal budget", congress.Appropriations, true);
        }
        var senate = suspended ? null : congress?.Senators.CountBy(s => s.Party).ToDictionary() ?? RenewUpper(polls);
        Programme(polls, issue);
        var laws = Legislate(polls, cabinet, senate, power, issue, trust, congress, electorate.Regions);
        var appointed = state.Institutions?.Government is { NewConstitution: true, Charter.Executive: ExecutiveModel.Party };
        var assembly = suspended || appointed || state.Institutions?.Government is { NewConstitution: true, PartyTerms: 0 } &&
            (state.Institutions.Government.Charter?.Articles?.Ministry == null ||
                state.Assembly is not { Caretaker: true, Provisional: false, Constituent: false })
            ? state.Assembly : Floor(ref polls);
        if (assembly?.Censure is { Outcome: MinistryOutcome.MinisterRemoved } removal && removal.On == date &&
            state.Assembly?.Censure?.On != date)
            cabinet = ReplaceMinister(cabinet, power);
        if (!suspended && !callEarly && assembly is { Cabinet.Count: > 0 } seats &&
            state.Institutions?.Government?.Charter?.Articles?.Ministry == null &&
            CabinetSurvival.Replacement(state, state.Institutions?.Government?.Charter ?? country.Charter,
                polls, seats, date) is { } handover)
        {
            Record("Leadership vote", handover.Nominee.Party, true);
            assembly = seats with { Pending = handover with { CauseId = events[^1].Id } };
        }
        // Where there is no competitive election calendar a closed legislature
        // confirms its slate. No fictitious votes or opposition seats are added.
        if (!suspended && system.Method == "Non-competitive selection" && assembly is { } chamber &&
            country.Access != null && country.Assembly?.Opening is { } opening && date.Month == opening.Date.Month &&
            date.Year > opening.Date.Year && (date.Year - opening.Date.Year) % 5 == 0)
        {
            var backing = .6 * power.Loyalty + .4 * power.Stability;
            var confirmed = backing >= 35;
            Record(confirmed ? "Slate confirmed" : "Confirmation delayed",
                confirmed ? $"{power.Pillar} retained the existing seat allocation." : "A split in the leadership delayed confirmation.", true);
            power = power with { Stability = Score(power.Stability + (confirmed ? 2 : -7)) };
        }
        var lost = assembly?.ConfidenceLostOn == date && state.Assembly?.ConfidenceLostOn != date;
        string? failure = null;
        if (lost)
        {
            failure = ElectionCalendar.EventId(date, "government_lost_confidence", country.Id);
            events.Add(new(failure, "government_lost_confidence", date, country.Id, null, "Government loses confidence",
                "The cabinet lost a confidence vote.", assembly?.Pending?.CauseId ?? (assembly?.Censure?.On == date
                    ? ElectionCalendar.EventId(date, "cabinet_censure", country.Id) : null)));
            if (assembly?.Pending is { } appointment)
                assembly = assembly with { Pending = appointment with { CauseId = failure } };
            else if (assembly?.Formation is { } round)
                assembly = assembly with { Formation = round with { CauseId = failure } };
        }
        if (callEarly && assembly != null && charter?.Confidence == true)
            assembly = CaretakerMandate.Continue(assembly, date);
        if (callEarly)
            events.Add(new(ElectionCalendar.EventId(date, "early_election_called", country.Id), "early_election_called", date,
                country.Id, null, "Early legislative election called",
                assembly?.EarlyVote is { Approved: true } ? "Parliament voted to shorten its term." :
                assembly?.ConfidenceLostOn != null ? "The cabinet lost a confidence vote." : "The cabinet sought a new mandate.",
                failure ?? earlyMotionId));
        if (assembly?.Cabinet != state.Assembly?.Cabinet)
            cabinet = Ministers(polls, power, assembly);
        var partners = assembly?.Cabinet ?? [];
        var majority = assembly is not null && partners.Sum(id => assembly.Seats.GetValueOrDefault(id)) >= assembly.Majority();
        var agreement = assembly?.OutgoingSince != null ? "Outgoing cabinet" :
            assembly is { Caretaker: true, Confidence: not null } ? "Technocratic cabinet" :
            assembly?.Caretaker == true ? "Caretaker" : assembly?.Pending is { LeadershipChange: false } ? "Negotiations" :
            partners.Count == 0 ? power.Pillar : assembly?.Confidence is { } pactOn && pactOn.Active(date)
                ? pactOn.AbstainOnly ? "Tolerance agreement" : "Confidence and supply" :
            !majority ? "Minority cabinet" : partners.Count > 1 ? "Majority coalition" : "Single-party majority";
        if (appointed) agreement = "Single-party government";
        if (suspended) agreement = state.Institutions!.Government!.Authority;
        else if (Charter.Council && assembly?.IndependentCaretaker != true)
        {
            agreement = "Federal Council";
            var chair = Charter.Rotation ? SwissInstitutions.Chair(cabinet, date.Year) : cabinet[0].Party;
            if (date.Month != 1 && state.NationalOffice?.Affiliation is { } incumbent) chair = incumbent;
            power = power with { Leader = power.Leader with { Name = chair }, Pillar = agreement };
            if (Charter.Rotation && date.Month == 1) Record("President of the Confederation", chair, true);
        }
        if (presidential != null) agreement = presidential.MinorityMonths == 0 ? "Majority coalition" : "Minority cabinet";
        if (prior is not null && (prior.Term != state.GovernmentTerm || prior.Agreement != agreement))
            Record("Cabinet", agreement + " · " + cabinet[0].Party);
        if (prior is not null && assembly?.Election > prior.AsOf)
            Record("Legislative election", state.LegislativeWinner?.Party ?? "Individual candidates");
        var institutions = EconomicReform(laws.Institutions, power, polls);
        var adopted = false;
        institutions = Legislation.Review(state, institutions, power, date, seed, s => Record("Legislation", s, true));
        if (originalCharter && Charter.RoyalInitiative && state.Budget is { PaymentArrears: <= 0, Revenue: > 0 } &&
            state.GovernmentSupport >= 40 && power.Pillar == "Royal court" && assembly != null)
        {
            var previous = power.CharterMonths;
            (power, institutions) = RoyalReform.Advance(power, institutions, date);
            adopted = prior?.Power.CharterAdopted == null && power.CharterAdopted != null;
            if (power.CharterMonths != previous && RoyalReform.Milestone(power.CharterMonths) is { } step)
                Record("Constitutional reform", step, true);
        }
        power = power with { Competition = institutions.Practice.Axes.Competition };
        var life = new PoliticalLife(date, system, power, polls, electorate.Regions, electorate.Groups, cabinet,
            laws.Bills, [.. (prior?.History ?? []).Concat(records).TakeLast(24)], senate, memory, trust,
            laws.Services, laws.Transfers, laws.Payroll, electorate.Turnout, agreement, issue, state.GovernmentTerm, Report(polls, agreement, laws.Bills), congress)
        {
            Direction = prior?.Direction,
            PresidentialPact = presidential,
            DefenseMandate = prior?.DefenseMandate == true ||
                laws.Bills.Any(b => b.Title == "Collective defence mandate" && b.Status == "In force")
        };
        var result = state with
        {
            Politics = life,
            FoundingBranches = institutions.Government?.Authority == RegimeState.Interim ? state.FoundingBranches : default,
            Institutions = institutions,
            Assembly = assembly,
            IncomeTaxRate = taxChange == 0 ? state.IncomeTaxRate : Math.Clamp(state.IncomeTaxRate + taxChange, 0, .60),
            ElectionCycle = callEarly ? state.ElectionCycle!.Call(date, state.NextElection, charter) : state.ElectionCycle,
            NextElection = callEarly ? LegislativeConsent.ElectionDate(date, charter) : state.NextElection
        };
        if (!suspended && Charter.Council && assembly?.IndependentCaretaker != true)
            result = result with { NationalOffice = new(null, new DateOnly(date.Year, 1, 1), power.Leader.Name) };
        else if (succession)
        {
            var successor = new ParliamentaryOfficeholder(power.Leader.Name, date, power.Pillar);
            result = result.ParliamentaryOffices is { } offices
                ? result with { ParliamentaryOffices = offices with { HeadOfGovernment = successor } }
                : result with { NationalOffice = successor };
        }
        if (adopted)
            result = result with
            {
                NationalOffice = null,
                ParliamentaryOffices = new(new(null, date), result.NationalOffice ??
                    new(power.Leader.Name, country.Leadership?.Opening.InOfficeSince ?? date, power.Pillar)),
                ElectionCycle = new(date, 5),
                NextElection = date.AddMonths(3)
            };
        if (Representation?.Premier != null && !suspended && !callEarly)
            result = PremierCalendar.Review(result, country, date, Draw("premier resignation"), events);
        return result;
    }
}
