using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    internal bool UseSimd { get; init; }

    private double[] response = [], organization = [], ideology = [];
    private double deciding;

    internal static double CampaignReach(PoliticalParty party, PowerBalance power, double undecided)
    {
        var volatility = Math.Clamp(undecided, 0, 60) + Math.Max(0, 48 - power.Stability) / 2;
        return (8 + 1.4 * volatility + .31 * party.Campaign) *
            Math.Clamp(1.45 - .008 * party.Loyalty, .65, 1.45) * Math.Clamp(power.Competition / 70, .2, 1);
    }

    private (ImmutableArray<Constituency> Regions, ImmutableArray<Electorate> Groups, double Turnout, int Regional, int Municipal) Survey(
        IEnumerable<(RegionDefinition, RegionState, long)> regions, List<PoliticalParty> parties, PowerBalance power, double memory)
    {
        var calendar = new LocalElectionCalendar(country, state, power.Competition, seed);
        int regional = 0, municipal = 0;
        var national = InstitutionProfiles.Opening(country).Preferences;
        var ages = society.Ages;
        var adults = Math.Max(1, ages.WorkingAge + ages.Seniors);
        var seniors = ages.Seniors / (double)adults;
        var youth = Math.Clamp(ages.Children / (double)adults * .58, .08, .32) * (1 - seniors);
        var adultShare = Math.Clamp((adults - ages.WorkingAge * .06) / (double)Math.Max(1, society.Observation.Population), 0, 1);
        string[] labels = ["Young adults", "Retired", "Lower-income households", "Rural producers",
            "Industrial workers", "Skilled services", "Small businesses"];
        var population = new double[labels.Length];
        var approval = new double[labels.Length];
        var participation = new double[labels.Length];
        var undecided = new double[labels.Length];
        response = new double[parties.Count];
        organization = new double[parties.Count];
        ideology = new double[parties.Count];
        var affinities = new double[labels.Length, parties.Count];
        var constituencies = ImmutableArray.CreateBuilder<Constituency>();
        double cast = 0, electorate = 0;
        var participationLaw = state.Institutions?.Government?.Suspended == true ? null : Representation;
        var presidentialYear = Representation?.ConcurrentTurnout == true && state.ExecutiveCycle is { } polls &&
            (date.Year == polls.NextElection.Year || date.Year == polls.LastElection.Year);
        var incumbent = Incumbent == null ? null : parties.FirstOrDefault(p => p.Id == Incumbent);
        var previousIndex = prior?.Parties.Select((p, index) => (p.Id, index)).ToDictionary(x => x.Id, x => x.index);
        var old = prior?.Regions.ToDictionary(r => r.Id);
        var federal = state.Institutions?.Government is { NewConstitution: true } or { Suspended: true }
            ? null : country.Assembly?.Map?.Federal;
        var firstParty = federal == null ? -1 : parties.FindIndex(p => p.Id == federal.First && p.Admitted);
        var secondParty = federal == null ? -1 : parties.FindIndex(p => p.Id == federal.Second && p.Admitted);
        var legacy = federal == null ? 0 : Math.Pow(.5, Math.Max(0, date.Year - federal.ReferenceYear - 4) / 22d);
        var governing = parties.Select(p => Accountable(p.Id)).ToArray();
        var opposition = Array.IndexOf(governing, true) < 0 ? 0 : -.5;
        var issue = LeadingIssue();
        var intensity = parties.Max(p => p.Campaign);
        var regionalBases = country.PoliticalBaseline?.Landscape?.Bases is { } profile
            ? parties.Select(p => profile.GetValueOrDefault(p.Id)).ToArray() : null;
        var baseShare = new double[parties.Count];
        for (var i = 0; i < parties.Count; i++)
            baseShare[i] = Math.Max(regionalBases?[i] == null ? .15 : .01, parties[i].Base);
        Normalize(baseShare);
        var reach = FloatingVoters.Reach(parties, baseShare, power.Competition, youth, system.Method);
        double[][]? opening = null;
        if (prior == null && regionalBases != null)
        {
            var ordered = regions.ToArray();
            regions = ordered;
            opening = OpeningSupport.Fit(ordered.Select(r => (r.Item1.Id, r.Item3)).ToArray(),
                parties.Select(p => p.Support).ToArray(), regionalBases);
        }
        var swing = new double[parties.Count];
        var ground = new double[parties.Count];
        var alignment = new double[parties.Count];
        var programmeEffects = new double[parties.Count];
        var support = new double[parties.Count];
        // These inputs are constant across all regions and age groups in the survey.
        var priorParty = parties.Select(p => previousIndex?.GetValueOrDefault(p.Id, -1) ?? -1).ToArray();
        var planning = state.Progress?.Course;
        var credibility = parties.Select((party, index) =>
            (planning?.TrackRecord.FirstOrDefault(r => r.Party == party.Id)?.Confidence ?? 0) * 1.7 -
            (governing[index] ? planning?.ReformCost ?? 0 : 0)).ToArray();
        var personal = parties.Select(p => (p.Credibility - 50) * .32 + (p.Leader.Appeal - 50) *
            (p.Organization!.Character == "Personalist" ? .55 : system.Preferential ? .35 : .15) + p.Campaign * .11).ToArray();
        var stable = parties.Select(p => .55 * p.Loyalty / 100 + .14 * p.Organization!.Core / 100 + .15 * power.Competition / 100).ToArray();
        // Voters judge current economic outcomes against their recent experience.
        // Long incumbencies raise expectations even during prosperous months.
        var normal = 53 + .46 * (memory - 53) + .25 * (power.Approval - 53);
        var fatigue = Previous?.Pact is { } term && term.Term == state.GovernmentTerm
            ? Math.Min(8, term.Months * .16) : 0;
        var contestable = false;
        for (var i = 0; incumbent != null && i < parties.Count; i++)
            if (!governing[i] && parties[i].Admitted && parties[i].Id != "civic-bloc")
            {
                contestable = true;
                break;
            }
        var tenure = Incumbency.Fatigue(state, power, date, incumbent?.Id, contestable);
        // Evaluate the lead party once per survey. A new
        // junior partner did not govern through earlier terms.
        var standing = new double[parties.Count];
        for (var i = 0; i < parties.Count; i++)
        {
            var p = parties[i];
            var accountability = p.Id == incumbent?.Id ? 1 : governing[i] || !p.Admitted ? 0 : opposition;
            standing[i] = .15 * (p.Organization!.Reputation - 50) - tenure * accountability;
        }
        // A shared campaign reaches the floating electorate across regions.
        // Keep its draw stable throughout a contest, including across New Year.
        var contest = state.NextElection;
        var campaigning = contest.DayNumber - date.DayNumber is >= 0 and <= 120 && intensity > 0;
        if (campaigning)
        {
            // Persuasion depends on the floating electorate, local organization
            // and confidence in the system. Reuse the monthly appeal vector.
            var uncommitted = Previous?.Undecided ?? 12;
            for (var i = 0; i < parties.Count; i++)
            {
                var p = parties[i];
                if (!p.Admitted) continue;
                personal[i] += (RandomEventCalendar.Sample(seed, contest, "campaign reception", country.Id + "/" + p.Id) - .5)
                    * CampaignReach(p, power, uncommitted);
            }
        }
        var speed = campaigning ? .38 : .19;
        var tactics = new List<(int From, int To, double Loyalty)>();
        var tactical = system.Threshold > 0 && intensity > 0;
        var provincial = tactical && ProvincialThreshold;
        if (tactical && !provincial) PlanTransfers(null, null);
        void PlanTransfers(Constituency? region, double[]? starting)
        {
            tactics.Clear();
            double Support(int i)
            {
                var j = priorParty[i];
                return region != null && j >= 0 && j < region.Support.Length
                    ? region.Support[j] : starting?[i] ?? parties[i].Poll;
            }
            for (var i = 0; i < parties.Count; i++)
            {
                var p = parties[i];
                if (!p.Admitted || p.Campaign <= 0 || p.Organization?.ListPartner != null || Support(i) >= system.Threshold) continue;
                var closest = double.PositiveInfinity;
                var next = -1;
                for (var j = 0; j < parties.Count; j++)
                {
                    if (i == j || !parties[j].Admitted || Support(j) < system.Threshold) continue;
                    var distance = parties[j].Program.Distance(p.Program);
                    if (distance >= closest) continue;
                    closest = distance;
                    next = j;
                }
                if (next >= 0) tactics.Add((i, next, p.Loyalty));
            }
        }
        var concern = state.Society?.Civic?.ReputationLoss ?? 0;
        var pressure = new (double Base, double Home, double Share)[parties.Count];
        var shares = new double[labels.Length];
        foreach (var (definition, region, residents) in regions)
        {
            var initial = opening?[constituencies.Count];
            var local = InstitutionProfiles.Region(national, country, definition);
            var last = old?.GetValueOrDefault(region.Id);
            if (provincial) PlanTransfers(last, initial);
            var eligible = (long)Math.Round(residents * adultShare);
            var urban = region.Community?.Urban ?? Math.Clamp(Math.Log10(1 + residents / Math.Max(1, definition.AreaKm2)) / 3.2, .08, .97);
            var industry = Math.Clamp(definition.IndustrialShare, 0, 1);
            var education = Math.Clamp(region.EducationCoverage, 0, 1);
            var rest = 1 - seniors - youth;
            var poor = Math.Clamp(.13 + economy.Households.Poverty * .65 + (1 - region.Employment) * .5, .1, .58);
            var rural = (1 - urban) * .52;
            var workers = (1 - rural) * industry;
            var skilled = (1 - workers - rural) * (.33 + education * .49);
            shares[0] = youth;
            shares[1] = seniors;
            shares[2] = rest * poor;
            shares[3] = rest * (1 - poor) * rural;
            shares[4] = rest * (1 - poor) * workers;
            shares[5] = rest * (1 - poor) * skilled;
            shares[6] = rest * (1 - poor) * Math.Max(0, 1 - rural - workers - skilled);
            Array.Clear(support);
            Array.Clear(programmeEffects);
            var satisfaction = Score(.42 * memory + .36 * region.Satisfaction + .12 * (state.Society?.LivingStandard ?? region.Satisfaction) + .1 * power.Approval - 20 * (1 - region.Employment));
            var alliedCouncil = incumbent != null && last?.Council == incumbent.Name;
            var alliedMayor = incumbent != null && last?.Mayor == incumbent.Name;
            var authority = Adjust(last?.Authority ?? 75, 35 + satisfaction * .45 + power.Loyalty * .24
                - (society.Pressure?.Severity ?? 0) * 28 - local.Disagreement * .2 + (alliedCouncil ? 5 : alliedMayor ? 2 : 0), .13);
            var administration = RegionalAuthority.Find(state.Institutions?.Government, region.Id);
            if (administration is { } district)
            {
                var influence = district.Rule == LocalRule.Council ? district.Capacity : .22 * district.Capacity;
                authority = Adjust(authority, 100 * influence, .23 * district.Control);
                satisfaction = Score(satisfaction + 10 * district.Control * (district.Capacity - .55));
            }
            var turnout = Math.Clamp(54 + .10 * power.Legitimacy + education * 7 + seniors * 14 - youth * 12 +
                local.Disagreement * .16 + intensity * .09 + (participationLaw?.RequiresParticipation(region.Id) == true ? 15 : 0)
                + Math.Max(0, 30 - power.Competition) * .63 - (100 - authority) * .13, 22, 98);
            if (country.PoliticalBaseline?.Turnout is { } anchor)
            {
                // A reference from a midterm ballot can understate participation
                // in presidential years. Follow the actual executive calendar.
                if (presidentialYear) anchor += 15;
                turnout = Math.Clamp(.68 * anchor + .32 * turnout + (power.Legitimacy - 55) * .08, 20, 98);
            }
            var branches = new double[parties.Count];
            var grant = region.Community is { LocalBudget: > 0 } community ?
                Math.Clamp(community.FederalTransfer / community.LocalBudget, -.5, .5) : 0;
            var cooperation = alliedCouncil ? 1 : .55;
            var identity = (region.District?.Identity ?? 50) - 50;
            for (var i = 0; i < parties.Count; i++)
            {
                var p = parties[i];
                var j = priorParty[i];
                var a = p.Organization!;
                var before = j >= 0 && last?.Branches?.Count > j ? last.Branches[j] : 24;
                var home = regionalBases?[i] == null ? a.Home : null;
                var level = 12 + Math.Min(34, 25000d * a.Activists / Math.Max(1, society.Observation.Population))
                    + (home == region.Id ? 59 : home != null ? -19 : 0) +
                    LocalElectionCalendar.Presence(last, p.Name) +
                    (j >= 0 && last != null ? .36 * last.Support[j] : (initial?[i] ?? p.Support) * .35);
                branches[i] = Adjust(before, level, last == null ? 1 : .12);
                var scale = 1d;
                if (regionalBases?[i] is { } area)
                {
                    if (!area.Regions.TryGetValue(region.Id, out scale))
                    {
                        scale = area.Elsewhere;
                        if (area.Legacy > 0)
                            scale *= Math.Clamp(1 - .006 * Math.Max(0, power.Corruption - 45)
                                - .003 * Math.Max(0, 60 - p.Cohesion), .52, 1);
                    }
                }
                // Ground is scratch until the first cohort is evaluated.
                if (reach > 0) ground[i] = p.Admitted ? scale * Math.Sqrt(baseShare[i]) : 0;
                var equality = a.Origin == "Minority" && home == region.Id
                    ? .32 * ((region.Communities?.Exclusion ?? 0) - 12) : 0;
                pressure[i] = (equality + .23 * (branches[i] - 25) - .19 * a.Opposition,
                    home == region.Id ? 25 + identity * .25 + local.Disagreement * .26 : home != null ? -24 : 0,
                    scale * baseShare[i]);
            }
            FloatingVoters.Distribute(pressure, ground, reach, last?.Undecided ?? Previous?.Undecided ?? 12, power.Competition);
            double voting = 0, uncommitted = 0;
            for (int group = 0; group < shares.Length; group++)
            {
                var count = shares[group] * Math.Max(1, eligible);
                var market = Score(local.EconomicFreedom + group switch { 2 => -21, 4 => -12, 6 => 22, 5 => 8, _ => -5 });
                var social = Score(local.SocialProgress + (state.Society?.GenerationShift ?? 0) + group switch { 0 => 18, 1 => -17, 3 => -14, 5 => 12, _ => 0 });
                var preference = new PolicyPosition(market, 100 - market, Score(100 - market + (group is 1 or 2 ? 18 : 0)),
                    social, Score(social - 16 * (state.Exposure?.MigrationPressure ?? 0)),
                    Score((market + social) / 2 + (state.Exposure?.Influence ?? 0)), (social + axes.InternationalOpenness) / 2,
                    Score(social + (group == 0 ? 18 : 0)), group == 3 ? 73 : axes.Decentralization,
                    Score(social + local.Disagreement * .4), (axes.Secularity + social) / 2, 100 - social,
                    Score(90 - .68 * market + (group is 1 or 2 ? 14 : 0) - .22 * power.Corruption));
                var classApproval = state.Society?.Strata[group switch { 2 => 0, 6 => 2, _ => 1 }].Approval ?? satisfaction;
                var rating = Score(.78 * satisfaction + .22 * classApproval - group switch
                {
                    0 => economy.Labour.YouthRate * 38 + economy.Housing.RentBurden * 14,
                    1 => Math.Max(0, economy.Inflation ?? 0) * 40,
                    2 => economy.Households.Poverty * 35,
                    4 => 35 * (1 - region.Employment),
                    6 => (economy.Funding?.Stress ?? 0) * 22,
                    _ => 0
                });
                population[group] += count;
                approval[group] += count * rating;
                var unsure = Math.Clamp(17 - .10 * intensity + (group is 0 or 2 ? 5 : -1)
                    + .08 * (50 - rating) - .07 * (prior?.Trust ?? 55), 2, 32);
                var groupTurnout = Math.Clamp(turnout + (group switch { 0 => -10, 1 => 8, 2 => -6, 5 => 4, 6 => 3, _ => 0 })
                    + (Math.Abs(rating - 50) - 12) * .06 - .18 * (unsure - 10), 12, 99);
                participation[group] += count * groupTurnout;
                undecided[group] += count * unsure;
                uncommitted += shares[group] * unsure;
                var weight = shares[group] * groupTurnout * (1 - unsure / 100);
                voting += shares[group] * groupTurnout;
                var change = rating - normal - fatigue - 8 * (state.EconomyReport?.Links?.LivingPressure ?? 0) + 14 * grant * cooperation;
                var protest = Math.Max(0, 52 - rating) * .58;
                for (int i = 0; i < parties.Count; i++)
                {
                    var p = parties[i];
                    var a = p.Organization!;
                    var performance = (governing[i] ? 1 : opposition) * change + standing[i];
                    var (localBase, home, share) = pressure[i];
                    var influence = localBase + (a.Character == "Protest" ? protest : 0) + home;
                    var priority = issue switch
                    {
                        "Employment" => Math.Abs(preference.Market - p.Program.Market),
                        "Public debt" => Math.Abs(preference.Taxes - p.Program.Taxes),
                        "Energy" => Math.Abs(preference.Environment - p.Program.Environment),
                        _ => Math.Abs(preference.Welfare - p.Program.Welfare)
                    };
                    var distance = 1.15 * preference.Distance(p.Program) + .5 * priority
                        + .16 * Math.Abs(preference.Secularism - p.Program.Secularism);
                    double Appeal(double value) => share * (stable[i] + (1 - stable[i]) * Math.Exp(value / 35));
                    swing[i] = Appeal(performance);
                    var appeal = performance + credibility[i] + influence + personal[i] +
                        concern * (.22 * (p.Program.Defence - 50) + .1 * (p.Credibility - 50));
                    ground[i] = Appeal(appeal);
                    alignment[i] = Appeal(appeal - distance);
                }
                Normalize(swing, UseSimd);
                Normalize(ground, UseSimd);
                Normalize(alignment, UseSimd);
                foreach (var (from, to, loyalty) in tactics)
                {
                    var moved = alignment[from] * .24 * (1 - loyalty / 100);
                    alignment[from] -= moved;
                    alignment[to] += moved;
                }
                var mass = speed * eligible * weight;
                for (int i = 0; i < parties.Count; i++)
                {
                    affinities[group, i] += alignment[i] * count;
                    support[i] += alignment[i] * weight;
                    response[i] += mass * (swing[i] - baseShare[i]);
                    organization[i] += mass * (ground[i] - swing[i]);
                    programmeEffects[i] += mass * (alignment[i] - ground[i]);
                }
            }
            turnout = voting;
            uncommitted = Adjust(last?.Undecided ?? uncommitted, uncommitted, .35);
            deciding += eligible * uncommitted;
            Normalize(support);
            for (int i = 0; i < support.Length; i++)
            {
                var id = parties[i].Id;
                var index = priorParty[i];
                var start = index >= 0 && last != null ? last.Support[index] : initial?[i] ?? parties[i].Support;
                if (last != null && previousIndex != null)
                {
                    foreach (var (child, pair) in splits)
                        if (previousIndex.TryGetValue(pair.Source, out var from))
                        {
                            if (id == child) start = last.Support[from] * pair.Share;
                            if (id == pair.Source) start *= 1 - pair.Share;
                        }
                    foreach (var (former, partner) in mergers)
                        if (id == partner && previousIndex.TryGetValue(former, out var from)) start += last.Support[from];
                }
                support[i] = Adjust(start, support[i], speed);
                ideology[i] += programmeEffects[i];
            }
            Normalize(support);
            // The opening two-party lean fades as new cohorts enter.
            if (firstParty >= 0 && secondParty >= 0 && federal!.States.TryGetValue(region.Id, out var federalDistrict))
            {
                var pair = support[firstParty] + support[secondParty];
                var lean = (federalDistrict.FirstShare - federal.FirstShare) * .91 * legacy + .052 * (urban - .7);
                var target = Math.Clamp(parties[firstParty].Support / Math.Max(.001, parties[firstParty].Support +
                    parties[secondParty].Support) + lean, .02, .98);
                support[firstParty] = Adjust(support[firstParty], pair * target, last == null ? .95 : .49 * legacy);
                support[secondParty] = pair - support[firstParty];
            }
            var autonomous = region.Community?.Autonomy;
            var shared = autonomous == null && calendar.Shared(region.Id);
            var blocked = LocalElectionCalendar.Obstructed(OccupiedRegions, region.Id, administration);
            // Home rule has its own electorate, party register and term. Its
            // assembly is the regional ballot, not a second, postponed poll.
            var town = autonomous == null ? calendar.Vote(region.Id, date, false, eligible, blocked, last?.Mayor,
                last?.MunicipalVote, parties, support, branches, satisfaction) : default;
            var council = autonomous != null
                ? new LocalResult(autonomous.Government, new(autonomous.Elected, autonomous.Postponed),
                    autonomous.Elected == date && last?.RegionalVote?.Elected != date)
                : shared ? town : calendar.Vote(region.Id, date, true, eligible, blocked,
                    last?.LocalSupport == null ? last?.Council : null, last?.LocalSupport == null ? last?.RegionalVote : null,
                    parties, support, branches, satisfaction);
            if (!shared && council.Counted) regional++;
            if (town.Counted) municipal++;
            constituencies.Add(new Constituency(region.Id, definition.Name, eligible, turnout, authority, [.. support],
                council.Party, town.Party, uncommitted, branches)
            {
                LocalSupport = autonomous?.Support,
                RegionalVote = shared ? null : council.Term,
                MunicipalVote = town.Term,
                SharedCouncil = shared
            });
            cast += turnout * eligible;
            electorate += eligible;
        }
        deciding /= Math.Max(1, electorate);
        for (var i = 0; i < parties.Count; i++)
        {
            response[i] /= Math.Max(1, cast);
            organization[i] /= Math.Max(1, cast);
            ideology[i] /= Math.Max(1, cast);
        }
        var populationTotal = Math.Max(1, population.Sum());
        var groups = labels.Select((label, g) => new Electorate(label, population[g] * 100 / populationTotal,
            approval[g] / Math.Max(1, population[g]), parties[Enumerable.Range(0, parties.Count).MaxBy(i => affinities[g, i])].Name, participation[g] / Math.Max(1, population[g]), undecided[g] / Math.Max(1, population[g])));
        return (constituencies.ToImmutable(), [.. groups], cast / Math.Max(1, electorate), regional, municipal);
    }
}
