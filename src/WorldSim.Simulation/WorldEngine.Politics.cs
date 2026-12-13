using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState ClosePolitics(WorldState world, int[][]? moved)
    {
        if (_scenario.Id != "world-2000") return world;
        var countries = world.Countries.ToArray();
        var reports = new ImmutableArray<WorldEvent>.Builder?[countries.Length];
        var changes = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        ForCountries(index =>
        {
            var country = countries[index];
            if (country is not { Institutions.HasState: true, Development: not null, EconomyReport: not null })
            {
                countries[index] = country with { Politics = null };
                return;
            }
            var events = reports[index] = ImmutableArray.CreateBuilder<WorldEvent>();
            var month = new PoliticalMonth(_scenario.Countries[index], country, world.Date, _scenario.EventSeed, events);
            var regions = moved?[index] ?? _countryRegions[index].RegionIndexes;
            countries[index] = month.Close(regions.Select(i => (_regions[i], world.Regions[i],
                Math.Max(0, _regions[i].Population + changes.GetValueOrDefault(_regions[i].Id)))));
        });
        var published = world.Events.ToBuilder();
        foreach (var events in reports) if (events != null) published.AddRange(events);
        return world with { Countries = [.. countries], Events = published.ToImmutable() };
    }
}

internal sealed partial class PoliticalMonth(CountryDefinition country, CountryState state, DateOnly date, int seed,
    ImmutableArray<WorldEvent>.Builder events)
{
    private readonly PoliticalLife? prior = state.Politics;
    private readonly PoliticalAxes axes = state.Institutions!.Practice.Axes;
    private readonly EconomicReport economy = state.EconomyReport!;
    private readonly Development society = state.Development!;
    private readonly List<PoliticalRecord> records = [];
    private readonly PoliticalSystem system = state.Politics?.System ?? PoliticalBallots.Rules(country);
    private double Draw(string key) => RandomEventCalendar.Sample(seed, date, key, country.Id);
    private static double Score(double value) => Math.Clamp(value, 0, 100);
    private static double Adjust(double current, double target, double rate) => Score(current + (target - current) * rate);

    private void Record(string kind, string detail, bool publish = false)
    {
        records.Add(new(date, kind, detail));
        if (publish)
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/politics/{country.Id}/{records.Count}"),
                "political_change", date, country.Id, null, kind, detail, null));
    }

    private Politician Person(string role, string? holder = null, string? outgoing = null) =>
        new(holder ?? country.Leadership?.NameFor(date, role, outgoing) ?? role, 37 + (int)(Draw(role) * 29),
            72 + 28 * Draw(role + "health"), 20 + 60 * Draw(role + "experience"), 25 + 70 * Draw(role + "ambition"),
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
            36 * (economy.AnnualWageGrowth ?? 0) - 65 * Math.Max(0, inflation - .035), -22, 12) - pressure * 10);
        var memory = Adjust(prior?.Memory ?? state.GovernmentSupport, performance - 12 * (state.Progress?.CrisisMemory ?? 0), .09);
        var power = Balance(memory, out var succession);
        var parties = Organize(power, memory, issue);
        var electorate = Survey(regions, parties, power, memory);
        var polls = Polls(parties, electorate.Regions, power);
        var cabinet = Ministers(polls, power);
        if (date.Month == 10 && power.Competition >= 38 && polls.Any(p => p.Admitted) && date.Year % 2 == 0)
            Record(date.Year % 4 == 0 ? "Regional election" : "Municipal election",
                $"Results recorded for {electorate.Regions.Length} regions.");
        var trust = Adjust(prior?.Trust ?? 60, .4 * memory + .35 * cabinet.Average(m => m.Integrity)
            + .25 * (100 - power.Corruption), .12);
        var senate = RenewUpper(polls);
        Programme(polls, issue);
        var laws = Legislate(polls, cabinet, senate, power, issue, trust);
        var assembly = Floor(ref polls);
        if (callEarly)
            events.Add(new(ElectionCalendar.EventId(date, "early_election_called", country.Id), "early_election_called", date,
                country.Id, null, "Early legislative election called",
                assembly?.ConfidenceLostOn == date ? "The cabinet lost a confidence vote." : "The cabinet sought a new mandate.",
                assembly?.ConfidenceLostOn == date ? events[^1].Id : null));
        if (assembly?.Cabinet != state.Assembly?.Cabinet)
            cabinet = Ministers(polls, power, assembly);
        var partners = assembly?.Cabinet ?? [];
        var majority = assembly is not null && partners.Sum(id => assembly.Seats.GetValueOrDefault(id)) > assembly.Seats.Values.Sum() / 2;
        var agreement = assembly?.Caretaker == true ? "Caretaker" : assembly?.Pending is not null ? "Negotiations" :
            partners.Count == 0 ? power.Pillar : assembly?.Confidence != null ? "Confidence and supply" :
            !majority ? "Minority cabinet" : partners.Count > 1 ? "Majority coalition" : "Single-party majority";
        if (prior is not null && (prior.Term != state.GovernmentTerm || prior.Agreement != agreement))
            Record("Cabinet", agreement + " · " + cabinet[0].Party);
        if (prior is not null && assembly?.Election > prior.AsOf)
            Record("Legislative election", state.LegislativeWinner?.Party ?? "Individual candidates");
        power = power with { Competition = laws.Institutions.Practice.Axes.Competition };
        var life = new PoliticalLife(date, system, power, polls, electorate.Regions, electorate.Groups, cabinet,
            laws.Bills, [.. (prior?.History ?? []).Concat(records).TakeLast(24)], senate, memory, trust,
            laws.Services, laws.Transfers, laws.Payroll, electorate.Turnout, agreement, issue, state.GovernmentTerm, Report(polls, agreement, laws.Bills));
        var result = state with
        {
            Politics = life,
            Institutions = laws.Institutions,
            Assembly = assembly,
            IncomeTaxRate = taxChange == 0 ? state.IncomeTaxRate : Math.Clamp(state.IncomeTaxRate + taxChange, 0, .60),
            ElectionCycle = callEarly ? state.ElectionCycle! with { EarlyElectionCalledOn = date } : state.ElectionCycle,
            NextElection = callEarly ? date.AddDays(60) : state.NextElection
        };
        if (succession)
            result = result with { NationalOffice = new(power.Leader.Name, date, power.Pillar) };
        return result;
    }
}
