using System.Collections.Immutable;
using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PoliticalBallots
{
    internal static bool Vacant(string id) => AssemblyState.Vacant(id);

    internal static int Occupied(AssemblyState chamber) => chamber.Occupied();

    internal static PoliticalSystem Apply(PoliticalSystem system, ElectoralAct? act, DateOnly poll) =>
        act == null || act.EffectiveFrom > poll ? system : system with
        {
            Method = act.Method ?? system.Method,
            UpperSeats = act.Upper ?? system.UpperSeats,
            Threshold = act.Threshold ?? system.Threshold,
            Preferential = act.Preferential ?? system.Preferential,
            Act = act
        };

    // National approximations where district boundaries and constituency exceptions are unavailable.
    internal static PoliticalSystem Rules(CountryDefinition country, double? competition = null, AssemblyState? chamber = null)
    {
        var representation = country.Charter?.Representation;
        if (representation?.Method == "Appointed commission") return new("Appointed commission", 0, 0, false);
        if (country.Regime == "Closed autocracy" && country.ElectionLaw is null &&
            (competition ?? InstitutionProfiles.Opening(country).Practice.Axes.Competition) < 46)
            return new(country.Assembly == null ? "Internal appointment" : "Non-competitive selection", 0, 0, false);
        var rule = country.Assembly?.Constituencies;
        var upper = representation?.Reform is { } reform && chamber != null &&
            chamber.Election == country.Assembly?.Opening.Date ? reform.PreviousUpper : representation?.Upper ?? 0;
        return new(representation?.Method ?? (rule?.Allocation == "plurality" ? "Plurality" : "D’Hondt"),
            representation?.Threshold ?? (rule?.Threshold ?? 0) * 100, upper,
            representation?.Preferential == true);
    }

    internal static Dictionary<string, int> Divide(Dictionary<string, double> votes, int seats, double threshold,
        bool sainte = false, Dictionary<string, int>? initial = null, double firstDivisor = 1)
    {
        if (seats <= 0) return initial ?? new(StringComparer.Ordinal);
        var cutoff = votes.Values.Sum() * threshold / 100;
        var eligible = votes.Where(item => item.Value > 0 && item.Value >= cutoff).OrderBy(item => item.Key, StringComparer.Ordinal).ToArray();
        if (eligible.Length == 0 && votes.Count > 0 && cutoff > 0) eligible = [votes.MaxBy(item => item.Value)];
        var result = initial ?? new(StringComparer.Ordinal);
        if (eligible.Length == 0) return result;
        // Only the winner's quotient changes. Retain the original ordinal
        // tie-break and first-award dictionary order used by later tallies.
        var factor = sainte ? 2 : 1;
        Span<double> quotients = eligible.Length <= 128 ? stackalloc double[eligible.Length] : new double[eligible.Length];
        for (var i = 0; i < eligible.Length; i++)
        {
            var held = result.GetValueOrDefault(eligible[i].Key);
            quotients[i] = eligible[i].Value / (held == 0 ? firstDivisor : 1 + factor * held);
        }
        for (var seat = 0; seat < seats; seat++)
        {
            var winner = 0;
            for (var i = 1; i < quotients.Length; i++)
                if (quotients[i] > quotients[winner]) winner = i;
            var (key, votesForList) = eligible[winner];
            var held = result.GetValueOrDefault(key) + 1;
            result[key] = held;
            quotients[winner] = votesForList / (1 + factor * held);
        }
        return result;
    }

    internal static (FrozenDictionary<string, int> Seats, IReadOnlyList<RegionalBallot> Ballots) Count(
        CountryDefinition definition, AssemblyState chamber, PoliticalLife life, DateOnly poll, bool partial) =>
        Count(definition, chamber, life, poll, partial, 0, out _);

    internal static (FrozenDictionary<string, int> Seats, IReadOnlyList<RegionalBallot> Ballots) Count(
        CountryDefinition definition, AssemblyState chamber, PoliticalLife life, DateOnly poll, bool partial,
        long residentsAbroad, out NonresidentTally? external)
    {
        external = null;
        var system = life.System;
        if (system.Method is "Internal appointment" or "Non-competitive selection")
            return (chamber.Seats.ToFrozenDictionary(StringComparer.Ordinal), []);
        if (system.Method == "Hagenbach–Bischoff" && system.Act?.Seats == 200 && !partial && life.Regions.Length is > 0 and <= 200 && life.Parties.Any(p => p.Admitted))
            return SwissInstitutions.Count(definition, life with { System = system });
        var act = system.Act;
        var reform = !partial && life.Power.CharterAdopted == null && act?.Seats == null &&
            chamber.Election == definition.Assembly?.Opening.Date ? definition.Charter?.Representation?.Reform : null;
        var size = reform?.Seats ?? chamber.OrdinarySize(act);
        var parties = life.Parties.Where(p => p.Admitted).ToArray();
        if (parties.Length == 0) return (chamber.Seats.ToFrozenDictionary(StringComparer.Ordinal), []);
        var map = definition.Assembly?.Map;
        // A redistricting or incompatible statute supersedes the opening
        // map. Transferred regions retain their vote in the generic count.
        if (!partial && map != null && act?.Allocation == null && act?.ReservedParty == null &&
            life.Power.CharterAdopted == null)
        {
            var regions = life.Regions;
            if (map.Nonresident is { } nonresident && nonresident.Applies(system, regions, size,
                chamber.Election == definition.Assembly?.Opening.Date))
                return NonresidentVoting.Count(definition, nonresident, poll, NonresidentVoting.Ballots(life),
                    system.Threshold, RegionalLists.Partners(life), residentsAbroad, out external);
            if (map.Candidates(system.Method) is { } preference &&
                PreferenceBoundaries.For(definition, life, preference, size) is { } districts)
                return CandidateVoting.Count(life, parties, chamber, districts,
                    definition.Charter?.Representation?.MajorityCorrection == true, poll);
            if (map.National is { } national && national.Applies(system, size))
                return NationalTickets.Count(definition.Assembly!, chamber, life, parties, national, poll);
            if (map.Mixed is { } mixed && mixed.Applies(system, regions, size))
                return MixedMemberVoting.Count(life, poll, mixed);
            if (map.Adjustment is { } proportional && proportional.Applies(system, regions, size))
                return AdjustmentSeats.Count(life, proportional);
            if (map.ClosedLists is { } closed && closed.Applies(system, regions, size))
                return RegionalLists.Count(life, RegionalLists.Redistribute(closed, regions), system.Threshold);
            if (map.OpenLists is { } open && system.Method == "D’Hondt" && system.Preferential &&
                open.Count == regions.Length && open.Values.Sum() == size && regions.All(r => open.ContainsKey(r.Id)))
                return RegionalLists.Count(life, open);
            if (map.Parallel is { } two && system.Method == "Parallel" && two.Blocks.Count == regions.Length &&
                two.Districts == act?.Districts && size == two.Magnitudes.Sum() + two.Districts &&
                regions.All(r => two.Blocks.ContainsKey(r.Id)))
                return ParallelLists.Count(life, poll, two);
            if (map.Compensation is { } balancing && CompensatorySeats.Applies(life, balancing, size))
                return CompensatorySeats.Count(life, balancing);
        }
        if (map?.Federal is { } federal && life.Congress is { } congress && life.Power.CharterAdopted == null &&
            system.Method == "Plurality" && !partial && act?.Allocation == null && act?.ReservedParty == null &&
            congress.Districts.Values.Sum() == size &&
            life.Regions.Count(r => congress.Districts.ContainsKey(r.Id)) == congress.Districts.Count)
            return FederalElections.House(life, congress, poll, federal);
        var result = chamber.Seats.Where(x => !Vacant(x.Key) && (act?.ReservedParty == null || x.Key != "other-parties") &&
            definition.Assembly!.Parties.GetValueOrDefault(x.Key)?.Unaffiliated == true).ToDictionary(StringComparer.Ordinal);
        if (act?.ReservedParty is { } reserved && definition.Assembly!.Parties.ContainsKey(reserved))
            result[reserved] = act.Reserved;
        if (life.Power.CharterAdopted != null) result.Clear();
        else if (reform != null && act?.ReservedParty == null && result.Count > 0)
        {
            // Preserve the share of non-party representation, not the former
            // absolute number of independents in an enlarged or reduced house.
            var occupied = Occupied(chamber);
            var quota = occupied > 0 ? (int)Math.Round(result.Values.Sum() * (double)size / occupied) : 0;
            result = quota == 0 ? new(StringComparer.Ordinal) :
                RegionalVoting.Apportion(result.ToDictionary(p => p.Key, p => (double)p.Value), quota)
                    .Where(p => p.Value > 0).ToDictionary(p => p.Key, p => (int)p.Value, StringComparer.Ordinal);
        }
        if (result.Values.Sum() > size)
            result = RegionalVoting.Apportion(result.ToDictionary(p => p.Key, p => (double)p.Value), size)
                .ToDictionary(p => p.Key, p => (int)p.Value);
        if (partial)
        {
            var held = chamber.Seats.Where(s => !Vacant(s.Key) && !result.ContainsKey(s.Key) &&
                definition.Assembly!.Parties.ContainsKey(s.Key)).ToDictionary(s => s.Key, s => (double)s.Value);
            foreach (var (id, count) in RegionalVoting.Apportion(held, (size - result.Values.Sum()) / 2))
                result[id] = (int)count;
        }
        var original = life.Power.CharterAdopted == null && act?.Allocation == null && act?.Method == null;
        return Allocate(life, parties, size, poll, result,
            original && map?.JointNominations == true && system.Method is "Plurality" or "Alternative vote",
            original && !partial && act?.ReservedParty == null ? definition.Charter?.Representation : null);
    }

    internal static (FrozenDictionary<string, int> Seats, IReadOnlyList<RegionalBallot> Ballots) Contest(
        PoliticalLife life, PoliticalParty[] parties, int size, DateOnly poll) =>
        Allocate(life, parties, size, poll, new(StringComparer.Ordinal), false);

    private static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Allocate(
        PoliticalLife life, PoliticalParty[] parties, int size, DateOnly poll, Dictionary<string, int> result, bool joint,
        RepresentationRules? rules = null)
    {
        var system = life.System;
        var act = system.Act;
        var vacant = Math.Max(0, size - result.Values.Sum());
        var districts = ElectoralAlliances.DistrictCount(system, vacant);
        var singleChoice = system.Method == CandidateDistricts.SingleChoiceMethod;
        var multiple = singleChoice || system.Method == "Transferable vote";
        var preferences = districts > 0 && (multiple || system.Method is "Alternative vote" or "Two rounds")
            ? new DistrictPreferences(parties, joint, system.Method == "Two rounds" ? rules?.Runoff ?? new() : null,
                singleChoice: singleChoice)
            : null;
        var jointList = act?.Allocation is "Offset" or "Coalition lists";
        var nominations = jointList || joint && preferences == null ? new ElectoralAlliances.Nominations(parties) : null;
        var magnitude = multiple ? rules?.DistrictSize ?? 4 : (int?)null;
        var allocations = districts > 0 ? RegionalVoting.Apportion(
            life.Regions.ToDictionary(r => r.Id, r => (double)r.Eligible), districts) : null;
        Dictionary<string, double> national = new(parties.Length, StringComparer.Ordinal);
        Dictionary<string, int> local = new(StringComparer.Ordinal);
        List<RegionalBallot> ballots = new(life.Regions.Length);
        foreach (var region in life.Regions)
        {
            var weights = Weights(life, region);
            var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
            var votes = RegionalVoting.Apportion(weights, turnout);
            foreach (var (id, count) in votes) national[id] = national.GetValueOrDefault(id) + count;
            var countHere = (int)(allocations?.GetValueOrDefault(region.Id) ?? 0);
            if (countHere == 0)
            {
                ballots.Add(new(region.Id, region.Eligible, turnout, votes, null));
                continue;
            }
            var candidates = jointList ? nominations!.Candidates(weights, region.Id, poll) : weights;
            if (singleChoice && !jointList)
            {
                // Use the rounded regional ballot for anonymous nominees too.
                foreach (var id in candidates.Keys) candidates[id] = votes.GetValueOrDefault(id);
            }
            var winners = turnout == 0 || votes.Count == 0
                ? new Dictionary<string, int> { ["vacant"] = countHere }
                : preferences?.Count(candidates, countHere, region.Id, poll, region.Turnout, turnout, magnitude)
                    ?? Districts(system.Method, candidates, countHere, region.Id, poll, joint ? nominations : null);
            foreach (var (id, count) in winners) local[id] = local.GetValueOrDefault(id) + count;
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, winners)
            {
                Tier = singleChoice && !jointList ? SeatTier.SingleChoice : SeatTier.Standard
            });
        }
        if (national.Count == 0 || !national.Values.Any(v => v > 0))
        {
            if (vacant > 0) result["vacant"] = result.GetValueOrDefault("vacant") + vacant;
            return (result.ToFrozenDictionary(StringComparer.Ordinal), ballots);
        }
        if (local.Values.Sum() == vacant)
        {
            foreach (var (id, seats) in local) result[id] = result.GetValueOrDefault(id) + seats;
            if (rules?.MajorityCorrection == true && system.Method == "Transferable vote")
                CorrectMajority(national, result);
            return (result.ToFrozenDictionary(StringComparer.Ordinal), ballots);
        }
        var alliances = parties.Where(p => act?.Allocation == null && p.Organization?.ListPartner is { } q &&
                string.CompareOrdinal(p.Id, q) < 0 && parties.Any(t => t.Id == q && t.Organization?.ListPartner == p.Id))
            .ToDictionary(p => p.Id, p => p.Organization!.ListPartner!);
        var combined = alliances.Count == 0 ? national : new Dictionary<string, double>(national);
        foreach (var (a, b) in alliances)
            if (combined.Remove(b, out var partner)) combined[a] = combined.GetValueOrDefault(a) + partner;
        // Separate national lists use the vote threshold before distributing
        // the remaining seats, independently of any constituency victories.
        var list = system.Method == "Largest remainder" || act?.Allocation == "Separate lists" ?
            LargestRemainder(national, vacant - local.Values.Sum(), system.Threshold, rules?.RoundsThreshold(system) == true) :
            act?.Allocation is "Offset" or "Coalition lists" or "Majority bonus" ?
            ElectoralAlliances.ItalianLists(national, parties, local, vacant - local.Values.Sum(), act.Allocation, system.Threshold) :
            Divide(combined, vacant - local.Values.Sum(), system.Threshold,
            system.Method is "Sainte-Laguë" or "Mixed compensatory", system.Method == "Mixed compensatory" ? local : null);
        foreach (var (a, b) in alliances)
        {
            if (!list.Remove(a, out var places)) continue;
            var inside = Divide(new() { [a] = national.GetValueOrDefault(a), [b] = national.GetValueOrDefault(b) }, places, 0,
                system.Method == "Sainte-Laguë");
            foreach (var (key, value) in inside) list[key] = value;
        }
        if (!ReferenceEquals(list, local))
            foreach (var (id, seats) in local) list[id] = list.GetValueOrDefault(id) + seats;
        foreach (var (id, seats) in list) result[id] = result.GetValueOrDefault(id) + seats;
        if (rules?.MajorityCorrection == true && system.Method == "Transferable vote")
            CorrectMajority(national, result);
        return (System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(result, StringComparer.Ordinal), ballots);
    }

    internal static void CorrectMajority(Dictionary<string, double> votes, Dictionary<string, int> seats)
    {
        if (votes.Count == 0) return;
        var winner = votes.MaxBy(v => v.Value);
        if (winner.Value <= 0 || votes.Any(v => v.Key != winner.Key && v.Value == winner.Value)) return;
        if (2 * winner.Value <= votes.Values.Sum() &&
            (votes.Count(v => v.Value > 0) <= 2 || seats.Count(s => s.Value > 0 && !Vacant(s.Key)) != 2 ||
                seats.GetValueOrDefault(winner.Key) == 0)) return;
        var held = seats.GetValueOrDefault(winner.Key);
        var others = seats.Where(s => !Vacant(s.Key)).Sum(s => s.Value) - held;
        if (held < others) seats[winner.Key] = others + 1;
    }

    internal static Dictionary<string, double> Weights(PoliticalLife life, Constituency region)
    {
        Dictionary<string, double> weights = new(life.Parties.Length, StringComparer.Ordinal);
        for (int i = 0; i < life.Parties.Length; i++)
        {
            var party = life.Parties[i];
            if (party.Admitted)
                weights[party.Id] = (i < region.Support.Length ? region.Support[i] : party.Support)
                    * party.Official / Math.Max(.000001, party.Support) *
                    (1 + (life.System.Preferential ? party.PreferenceVotes / Math.Max(.001, party.Support) * .08 : 0));
        }
        return weights;
    }

    internal static Dictionary<string, int> LargestRemainder(Dictionary<string, double> votes, int seats, double threshold,
        bool roundThreshold = false)
    {
        // Half a percentage point below an integer threshold rounds up.
        var cutoff = votes.Values.Sum() * (roundThreshold ? threshold - .5 : threshold) / 100;
        var eligible = votes.Where(p => p.Value >= cutoff).ToDictionary();
        return RegionalVoting.Apportion(eligible.Count == 0 ? votes : eligible, seats)
            .ToDictionary(p => p.Key, p => (int)p.Value);
    }

    // Single-member plurality districts and the constituency component
    // of parallel and mixed systems. Only the largest score is needed.
    internal static Dictionary<string, int> Districts(string method, Dictionary<string, double> weights,
        int seats, string region, DateOnly date, ElectoralAlliances.Nominations? nominations = null,
        double? concentration = null)
    {
        Dictionary<string, int> result = new();
        if (seats > 0 && !weights.Values.Any(v => v > 0)) return new() { ["vacant"] = seats };
        for (var district = 0; district < seats; district++)
        {
            var nominated = nominations?.Candidates(weights, region, date, district) ?? weights;
            var strength = concentration ?? (method == "Plurality" ? (nominated.Count <= 3 ? 1.65 : 1.28) : 1.05);
            var maximum = double.NegativeInfinity;
            var winner = "vacant";
            foreach (var (id, value) in nominated)
            {
                if (value <= 0) continue;
                var local = RandomEventCalendar.Sample(district, new(2000, 1, 1), region, id);
                var variation = RandomEventCalendar.Sample(district, date, region, id);
                var baseVote = Math.Pow(value, strength) * (.8 + .4 * variation);
                var score = baseVote / Math.Max(.000001, -Math.Log(Math.Max(.000001, local)));
                if (score <= maximum) continue;
                maximum = score;
                winner = id;
            }
            result[winner] = result.GetValueOrDefault(winner) + 1;
        }
        return result;
    }
}
