using System.Collections.Frozen;
using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal static class PoliticalCatalogLoader
{
    private static readonly ElectionSchedule GenericSchedule = new(4, true, TermIsEstimated: true);
    private static readonly ElectionSchedule GenericAutocracySchedule = new(4, false, TermIsEstimated: true);

    public static Scenario Apply(Scenario scenario, string scenarioPath)
    {
        if (scenario.ElectionCatalog is not { } catalogName) return scenario;

        var directory = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs"));
        var catalog = Read<Catalog>(directory, catalogName);
        var authority = catalog.AuthorityFile is { } authorityFile
            ? Read<Dictionary<string, OpeningAuthority>>(directory, authorityFile) : null;
        var charters = catalog.ConstitutionsFile is { } rulesFile
            ? Read<Dictionary<string, ConstitutionalRules>>(directory, rulesFile) : null;
        var baselines = catalog.BaselinesFile is { } file
            ? Read<Dictionary<string, PoliticalBaseline>>(directory, file) : null;
        var ballots = Read<Dictionary<string, CountryBallots>>(directory, catalog.BallotsFile);
        var leadership = catalog.LeadershipFile is { } leadershipFile
            ? Read<Dictionary<string, LeadershipProfile>>(directory, leadershipFile) : null;
        var terms = catalog.PresidentialTermsFile is { } termsFile
            ? Read<Dictionary<string, PresidentialMandate>>(directory, termsFile) : null;
        var assemblies = catalog.AssembliesFile is { } assembliesFile
            ? Read<Dictionary<string, AssemblyDefinition>>(directory, assembliesFile) : null;
        var additionalAssemblies = catalog.AdditionalAssembliesFile is { } additionalAssembliesFile
            ? Read<Dictionary<string, AssemblyDefinition>>(directory, additionalAssembliesFile) : null;
        var affiliations = catalog.AffiliationsFile is { } affiliationsFile
            ? Read<Dictionary<string, PoliticalAffiliations>>(directory, affiliationsFile) : null;
        var ids = scenario.Countries.Select(country => country.Id).ToHashSet(StringComparer.Ordinal);
        var institutionEvidence = catalog.InstitutionEvidenceFile is { } evidenceFile
            ? Read<InstitutionEvidenceCatalog>(directory, evidenceFile).Validate(scenario.Start, ids) : null;
        if (authority != null)
            foreach (var (id, profile) in authority)
                if (!ids.Contains(id) || string.IsNullOrWhiteSpace(profile.Regime) || string.IsNullOrWhiteSpace(profile.Pillar) || AuthorityBloc.Invalid(profile.Groups) ||
                    profile.Transition is { } mandate && (profile.Regime != RegimeState.Interim || !mandate.ValidOn(scenario.Start)) ||
                    profile.Opposition is { } rival &&
                    (string.IsNullOrWhiteSpace(rival.Movement) || string.IsNullOrWhiteSpace(rival.Incumbent) ||
                     rival.Incumbent == rival.Movement || rival.Control is <= 0 or > 100 || rival.Recognition is < 0 or > 100))
                    throw new InvalidDataException($"Invalid political authority for {id}.");
        if (charters != null)
        {
            if (!ids.SetEquals(charters.Keys)) throw new InvalidDataException("A constitutional profile is required for every opening polity.");
            if (charters.Values.Any(c => c.CommandLaw != null) && charters.Values.Any(c => c.CommandLaw == null))
                throw new InvalidDataException("A military constitution is required for every opening polity.");
            var houses = new Dictionary<string, CrownLaw>(StringComparer.Ordinal);
            foreach (var (id, law) in charters)
            {
                law.Validate(id);
                if (law.Civic is { } civic && (civic.HalfWeights.HasValue || civic.VotingRegions.HasValue))
                {
                    var regions = scenario.Countries.Single(c => c.Id == id).Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
                    if (civic.HalfWeights?.Any(r => !regions.Contains(r)) == true ||
                        civic.VotingRegions?.Any(r => !regions.Contains(r)) == true)
                        throw new InvalidDataException($"Unknown regional electorate for {id}.");
                }
                if (law.Sharing?.Since > scenario.Start || law.Leadership?.StateSince > scenario.Start || law.Leadership?.LastCongress > scenario.Start ||
                    law.Leadership?.LeadershipSince > scenario.Start ||
                    law.Restoration?.Since > scenario.Start || law.Restoration?.LastBallot > scenario.Start ||
                    law.Crown?.Acceded > scenario.Start ||
                    law.Crown?.LinkedOffice is { } link && !ids.Contains(link))
                    throw new InvalidDataException($"Invalid opening succession for {id}.");
                if (law.Crown is { SharedHouse: { } key } crown && !houses.TryAdd(key, crown) && crown != houses[key])
                    throw new InvalidDataException($"Inconsistent rules for the shared crown of {id}.");
            }
        }
        if (catalog.Legislatures.Keys.Concat(catalog.Presidencies.Keys).Concat(ballots.Keys).Concat(leadership is null ? [] : leadership.Keys)
            .Concat(terms is null ? [] : terms.Keys)
            .Concat(baselines is null ? [] : baselines.Keys)
            .Concat(assemblies is null ? [] : assemblies.Keys).Concat(additionalAssemblies is null ? [] : additionalAssemblies.Keys)
            .Concat(affiliations is null ? [] : affiliations.Keys).Concat(catalog.NoOpeningLegislatures ?? [])
            .Any(id => !ids.Contains(id)) || (assemblies is not null && additionalAssemblies?.Keys.Any(assemblies.ContainsKey) == true))
        {
            throw new InvalidDataException("A political catalog entry references an unknown country.");
        }

        var countries = scenario.Countries.Select(country =>
        {
            var legislature = country.ElectionLaw ?? ExpandedLegislature(scenario.Start, country, catalog);
            var presidency = country.ExecutiveElectionLaw ?? catalog.Presidencies.GetValueOrDefault(country.Id);

            var candidates = ballots.GetValueOrDefault(country.Id);
            var baseline = baselines?.GetValueOrDefault(country.Id);
            var chamber = assemblies?.GetValueOrDefault(country.Id) ?? additionalAssemblies?.GetValueOrDefault(country.Id) ?? country.Assembly;
            var charter = charters?.GetValueOrDefault(country.Id) ?? country.Charter;
            var office = leadership?.GetValueOrDefault(country.Id) ?? country.Leadership;
            if (terms?.GetValueOrDefault(country.Id) is { } mandate)
            {
                if (presidency != null || office == null || charter?.Head is not (HeadSelection.Popular or HeadSelection.Plebiscite) ||
                    (charter.Head == HeadSelection.Plebiscite) != (mandate.Voting?.Method == PresidentialVote.Confirmation))
                    throw new InvalidDataException($"Conflicting presidential mandate for {country.Id}.");
                presidency = mandate.Expand(country.Id, office, chamber);
                if (office.ChangesWithCabinet) office = office with { SeparateOffice = true };
            }
            if (charter?.Representation is { } seats &&
                (seats.Presidency is { } joint && (presidency != null || office == null || country.ParliamentaryProfile != null ||
                    !joint.Matches(legislature, chamber, scenario.Start)) ||
                    seats.Constituencies is { } byRegion && (chamber == null ||
                    byRegion.Values.Sum(x => (long)x) != chamber.Opening.Size ||
                    byRegion.Keys.Any(key => !country.Regions.Any(r => r.Id == key))) ||
                    seats.Local?.Matches(country, scenario.Start) == false ||
                    seats.CompulsoryRegions is { } compulsory && compulsory.Any(id => !country.Regions.Any(r => r.Id == id)) ||
                    seats.Delegations > (chamber?.Opening.Size ?? 0)))
                throw new InvalidDataException($"Invalid constituent distribution for {country.Id}.");
            if (baseline != null && (baseline.Turnout is < 0 or > 100 || baseline.Parties.Any(entry =>
                // A party founded after the previous poll may have a platform,
                // but cannot receive a vote share from that election.
                chamber?.Parties.ContainsKey(entry.Key) != true ||
                entry.Value.Votes.HasValue && !chamber.Opening.Seats.ContainsKey(entry.Key) || entry.Value is
            { Market: < 0 or > 100 } or { Progress: < 0 or > 100 } or { Welfare: < 0 or > 100 } or
            { Liberties: < 0 or > 100 } or { Openness: < 0 or > 100 } or { Secularism: < 0 or > 100 } or
            { Devolution: < 0 or > 100 } or { Votes: < 0 or > 100 })))
                throw new InvalidDataException($"Invalid political baseline for {country.Id}.");
            return country with
            {
                Charter = charter,
                ElectionLaw = legislature,
                ExecutiveElectionLaw = presidency,
                Leadership = office,
                Assembly = chamber,
                Authority = authority?.GetValueOrDefault(country.Id) ?? country.Authority,
                PoliticalBaseline = baseline ?? country.PoliticalBaseline,
                Affiliations = affiliations?.GetValueOrDefault(country.Id) ?? country.Affiliations,
                InstitutionEvidence = country.Institutions is null
                    ? institutionEvidence?.GetValueOrDefault(country.Id) ?? country.InstitutionEvidence : null,
                CompetitiveElections = candidates is null ? country.CompetitiveElections : new(
                    legislature is null ? null : CreateRoster(candidates, candidates.Legislature),
                    presidency is null ? null : CreateRoster(candidates, candidates.Presidency)),
            };
        });
        return scenario with { Countries = [.. countries] };
    }

    private static ElectionLaw? ExpandedLegislature(DateOnly start, CountryDefinition country, Catalog catalog)
    {
        if (catalog.Legislatures.TryGetValue(country.Id, out var baseline))
        {
            if (!catalog.Schedules.TryGetValue(baseline.Schedule, out var schedule))
            {
                throw new InvalidDataException($"Missing election schedule {baseline.Schedule} for {country.Id}.");
            }

            return new(baseline.Chamber, schedule.TermYears, baseline.PreviousPoll, baseline.FirstPoll,
                schedule.PollingWeekday, schedule.PollingWeek, baseline.TermSource, baseline.ElectionSource,
                Amendments: baseline.Amendments, FormsGovernment: schedule.FormsGovernment, PollingMonth: schedule.PollingMonth, TermIsMaximum: schedule.TermIsMaximum,
                SharedSchedule: schedule, HasObservedFirstPoll: baseline.HasObservedFirstPoll)
            {
                Notice = baseline.Notice,
                Window = baseline.Window
            };
        }
        if (catalog.NoOpeningLegislatures?.Contains(country.Id, StringComparer.Ordinal) == true) return null;

        var fallback = country.Regime switch
        {
            "Liberal democracy" or "Electoral democracy" => GenericSchedule,
            "Electoral autocracy" => GenericAutocracySchedule,
            _ => null,
        };
        if (fallback is null) return null;

        var phase = country.Id.Aggregate(0, (hash, character) => (hash * 31 + character) % fallback.TermYears);
        var firstPoll = new DateOnly(start.Year + phase, 10, 1);
        if (firstPoll <= start) firstPoll = firstPoll.AddYears(fallback.TermYears);
        var previousPoll = firstPoll.AddYears(-fallback.TermYears);
        return new("Legislature", fallback.TermYears, previousPoll, firstPoll, DayOfWeek.Sunday, 1, null, null,
            FormsGovernment: fallback.FormsGovernment, SharedSchedule: fallback, HasObservedFirstPoll: false);
    }

    private static ElectionRoster? CreateRoster(CountryBallots country, Roster? roster)
    {
        if (roster is null) return null;
        if (roster.OpeningPartyId is { } opening && !country.Parties.ContainsKey(opening))
        {
            throw new InvalidDataException("An opening party is missing from its country roster.");
        }

        var contests = roster.Ballots.ToFrozenDictionary(pair => pair.Key, pair =>
        {
            var (year, candidates) = pair;
            if (year is < 2000 or > 9998 || candidates.Length == 0)
            {
                throw new InvalidDataException("An election roster requires at least one candidate and a valid year.");
            }

            return candidates.Select(candidate =>
            {
                if (candidate.Weight is < 1 or > 10000 || !country.Parties.TryGetValue(candidate.PartyId, out var party) || string.IsNullOrWhiteSpace(party) ||
                    candidate.Name is { } name && string.IsNullOrWhiteSpace(name))
                {
                    throw new InvalidDataException("An election candidate requires a valid party and name.");
                }

                return new ElectionCandidate(candidate.Name, candidate.PartyId, party, candidate.Weight);
            }).ToArray();
        });
        var openingParty = roster.OpeningPartyId is { } id ? country.Parties[id] : null;
        return new(roster.OpeningPartyId, openingParty, contests);
    }

    private static T Read<T>(string directory, string file)
    {
        if (string.IsNullOrWhiteSpace(file) || !string.Equals(file, Path.GetFileName(file), StringComparison.Ordinal))
        {
            throw new InvalidDataException("Political catalogs must use a file name in the data catalogs directory.");
        }

        using var stream = File.OpenRead(Path.Combine(directory, file));
        return JsonSerializer.Deserialize<T>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException($"Missing political catalog data in {file}.");
    }

    private sealed record Catalog(string BallotsFile, Dictionary<string, ElectionSchedule> Schedules,
        Dictionary<string, Legislature> Legislatures, Dictionary<string, ExecutiveElectionLaw> Presidencies, string? LeadershipFile = null,
        string? AssembliesFile = null, string? AffiliationsFile = null, string? AdditionalAssembliesFile = null,
        string[]? NoOpeningLegislatures = null, string? InstitutionEvidenceFile = null, string? BaselinesFile = null,
        string? ConstitutionsFile = null, string? AuthorityFile = null, string? PresidentialTermsFile = null);
    private sealed record Legislature(string Schedule, string Chamber, DateOnly PreviousPoll, DateOnly FirstPoll,
        string? TermSource, string? ElectionSource, bool HasObservedFirstPoll = true, IReadOnlyList<ElectionLawAmendment>? Amendments = null,
        OpeningPoll? Notice = null, PollingWindow? Window = null);
    private sealed record CountryBallots(Dictionary<string, string> Parties, Roster? Legislature, Roster? Presidency);
    private sealed record Roster(string? OpeningPartyId, Dictionary<int, Candidacy[]> Ballots);
    private sealed record Candidacy(string PartyId, string? Name = null, int Weight = 1);
}
