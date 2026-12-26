using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct LocalResult(string? Party, LocalMandate? Term, bool Counted = false);

// Local ballots operate at the game's regional resolution. They choose the
// leading affiliation, not a fictional person or a national cabinet.
internal readonly struct LocalElectionCalendar
{
    private readonly LocalBallots? law;
    private readonly bool competitive, suspended, devolved, regional;
    private readonly LocalCycle towns, provinces;
    private readonly int seed;

    internal LocalElectionCalendar(CountryDefinition country, CountryState state, double competition, int seed)
    {
        this.seed = seed;
        var order = state.Institutions?.Government;
        var charter = order?.Charter ?? (order?.NewConstitution == true ? null : country.Charter);
        law = charter?.Representation?.Local;
        suspended = order?.Suspended == true;
        competitive = competition >= 38;
        devolved = charter?.Structure is StateStructure.Devolved or StateStructure.Federal or StateStructure.Confederation;
        regional = country.Regions.Length > 1 && (devolved || state.Institutions?.Practice.Axes.Decentralization >= 48);
        var national = order?.NewConstitution == true ? null : country.ElectionLaw;
        var years = Math.Clamp(national?.TermYears ?? state.ElectionCycle?.TermYears ?? 4, 3, 6);
        var month = national?.PollingMonth ?? national?.PreviousElection.Month;
        towns = Fallback(seed, country.Id, years, month, false);
        provinces = Fallback(seed, country.Id, years, month, true);
    }

    // Without a historical schedule, derive a stable phase from the
    // franchise and territory. A snap national poll never resets this clock.
    private static LocalCycle Fallback(int seed, string id, int years, int? month, bool upper)
    {
        var phase = (int)(12 * years * RandomEventCalendar.Sample(seed, DateOnly.MinValue,
            upper ? "provincial term" : "municipal term", id));
        return new(1 + phase / 12, month ?? 1 + phase % 12, years);
    }

    internal static bool Obstructed(IReadOnlySet<string>? occupied, string region, LocalGovernment? rule) =>
        occupied?.Contains(region) == true || rule is { Rule: LocalRule.Foreign } or { Rule: LocalRule.Rival, Control: >= .5 };

    // An assembly serving both levels has one local organization.
    internal static int Presence(Constituency? local, string party) =>
        (local?.Mayor == party ? 15 : 0) + (local is { SharedCouncil: false } && local.Council == party ? 14 : 0);

    internal bool Shared(string region) => law?.SharedCouncil is { } shared && shared.Contains(region);

    internal LocalCycle? Cycle(string region, bool upper)
    {
        var schedule = upper ? law?.Regional : law?.Municipal;
        if (schedule != null) return schedule.For(region);
        if (upper && !regional) return null;
        var nominal = upper ? provinces : towns;
        return devolved ? Fallback(seed, region, nominal.Years, null, upper) : nominal;
    }

    internal LocalResult Vote(string id, DateOnly date, bool upper, long eligible, bool blocked,
        string? holder, LocalMandate? last, List<PoliticalParty> parties, double[] support,
        double[] branches, double satisfaction)
    {
        var cycle = Cycle(id, upper);
        if (cycle == null) return default;
        if (last?.Postponed == null && !cycle.Value.Due(date) ||
            last?.Elected is { } held && date.DayNumber - held.DayNumber < 180) return new(holder, last);
        var rule = upper ? law?.Regional : law?.Municipal;
        var independent = rule?.Independent(id) == true;
        string? winner = null;
        if (!blocked && !suspended && eligible > 0)
        {
            if (independent) winner = "Independent (nonpartisan)";
            else if (competitive) winner = Winner(id, date, upper, holder, parties, support, branches, satisfaction);
        }
        if (winner == null)
        {
            // Absence of a local franchise is not an unending postponement.
            if (last == null && rule == null && !competitive) return new(holder, null);
            return new(holder, last?.Postponed != null ? last : new(last?.Elected, date));
        }
        return new(winner, new(date), true);
    }

    private string? Winner(string id, DateOnly date, bool upper, string? holder, List<PoliticalParty> parties,
        double[] support, double[] branches, double satisfaction)
    {
        // Local organization, past service and a constituency-specific
        // campaign affect the closer races. A national leader's personal
        // appeal cannot decide every town in the same direction.
        string? winner = null;
        var best = double.NegativeInfinity;
        var district = RandomEventCalendar.Hash(id);
        var contest = seed ^ (upper ? 0x3207 : 0x7541);
        for (var i = 0; i < parties.Count; i++)
        {
            var p = parties[i];
            if (!p.Admitted || support[i] <= 0) continue;
            var appeal = RandomEventCalendar.Roll(contest, date, district, RandomEventCalendar.Hash(p.Id));
            var service = holder == p.Name ? (satisfaction - 50) * .005 : 0;
            var ground = Math.Clamp((branches[i] - 25) * (upper ? .002 : .004), -.12, .25);
            var weight = support[i] * (1 + ground + service + (upper ? .22 : .32) * (appeal - .5));
            if (weight < best || weight == best && StringComparer.Ordinal.Compare(p.Name, winner) >= 0) continue;
            best = weight;
            winner = p.Name;
        }
        return winner;
    }
}
