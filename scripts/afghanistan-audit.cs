#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false
#:property NuGetAudit=false

// From the repository root: dotnet run -c Release --file scripts/afghanistan-audit.cs
// Both branches are in memory. The control retains the original diplomatic context.
using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json");
if (args.Length != 0) scenario = scenario with { EventSeed = int.Parse(args[0], CultureInfo.InvariantCulture) };
var start = new DateOnly(2001, 10, 7);
var end = start.AddYears(1);
var regions = scenario.Countries.Single(c => c.Id == "AFG").Regions;
var kabul = regions.Single(r => r.Name.Contains("Kabul", StringComparison.OrdinalIgnoreCase) || r.Id == "AF-KAB").Id;
var engine = new WorldEngine(scenario);
var initial = engine.Create();
while (initial.Date < start.AddDays(-1))
{
    initial = engine.Advance(initial, true);
    if (initial.Date.Day == 1) Console.Error.WriteLine($"Warm-up {initial.Date:yyyy-MM-dd}");
}
var key = BilateralDiplomacy.Key("USA", "AFG");
bool Pair(DisputeState d) => BilateralDiplomacy.Key(d.SideA, d.SideB) == key;
if (initial.Security!.Disputes.Any(d => d.Opposes("USA", "AFG")))
    throw new InvalidOperationException("The countries are already at war before 7 October.");
Console.WriteLine("seed,branch,date,start,firstContact,lastContact,peace,phase,partnersUSA,partnersAFG,regionalBattles,occupiedAFG,kabulControl,domesticWars,governmentTerm,leader,authority,serviceDeaths,civilDeaths,displaced,agreement,nuclearUse,civilPhase,regions,opposition,kabulGovernment,kabulOpposition,viability,transfer,objective");
Run(true);
Run(false);

void Run(bool crisis)
{
    var sim = new WorldEngine(scenario);
    var world = initial;
    var branch = crisis ? "war" : "control";
    if (crisis)
    {
        // The game's normal crisis review declares the war on the next step.
        // Keep pacts, cabinets, national support and all third-country relations unchanged.
        var state = world.Security!;
        var relations = state.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var opening = scenario.Security!.OpeningRelationships?["USA"].FirstOrDefault(r => r.PartnerId == "AFG");
        var score = BilateralDiplomacy.Score("USA", "AFG", opening, state.Disputes.FirstOrDefault(Pair), relations);
        world = world with { Security = state with
        {
            DiplomaticRelations = relations.SetItem(key, new(score.FromSecond, -100)),
            Disputes = [.. state.Disputes.Select(d => !Pair(d) ? d : d.SideA == "USA"
                ? d with { AttitudeA = -100 } : d with { AttitudeB = -100 })],
            OpinionCrises = (state.OpinionCrises ?? []).Add(new("USA", "AFG", start.AddDays(-5), "audit-2001"))
        } };
    }

    string? previous = null;
    while (world.Date <= end)
    {
        var date = world.Date;
        var security = world.Security!;
        var war = security.Disputes.FirstOrDefault(d => Pair(d) && d.WarSince >= start);
        if (crisis && date == start && (war?.WarSince != start || war.Initiator != "USA"))
            throw new InvalidOperationException("The historical opening date was not reproduced.");
        var h = war?.Chronicle;
        var country = world.Countries.Single(c => c.Id == "AFG");
        var occupied = (security.Occupations ?? []).Where(o => o.Sovereign == "AFG").ToArray();
        var control = occupied.FirstOrDefault(o => o.RegionId == kabul)?.Controller ??
            security.Administration?.FirstOrDefault(a => a.RegionId == kabul)?.Administrator ?? "AFG";
        var domestic = security.Disputes.Count(d => d.SideA == "AFG" && d.DomesticOpposition != null &&
            d.WarSince != null && d.PeaceOn == null);
        var use = security.NuclearAffairs?.Reports?.Any(r => r.UsedBy != null && r.DisputeId == war?.Id) == true;
        string Members(string side) => string.Join(" ", (war?.Partners ?? [])
            .Where(p => p.Ally == side && p.LeftOn == null).Select(p => p.CountryId).Order(StringComparer.Ordinal));
        var civil = security.CivilConflicts?.FirstOrDefault(c => c.CountryId == "AFG");
        var city = civil?.Regions.FirstOrDefault(r => r.RegionId == kabul);
        var status = $"{war?.WarSince:yyyy-MM-dd},{h?.FirstContact:yyyy-MM-dd},{war?.PeaceOn:yyyy-MM-dd},{h?.Phase},{Members("USA")},{Members("AFG")},{war?.Battles.Length},{occupied.Length},{control},{domestic},{country.GovernmentTerm},{country.Politics?.Power.Leader.Name},{country.Institutions?.Practice.Authority},{civil?.Phase}";
        if (status != previous || date.Day == 1 || date == start || date == end ||
            date == new DateOnly(2001, 11, 13) || date == new DateOnly(2001, 12, 5) ||
            date == new DateOnly(2001, 12, 7) || date == new DateOnly(2001, 12, 22))
        {
            string Quote(string? value) => "\"" + value?.Replace("\"", "\"\"") + "\"";
            Console.WriteLine($"{scenario.EventSeed},{branch},{date:yyyy-MM-dd},{war?.WarSince:yyyy-MM-dd},{h?.FirstContact:yyyy-MM-dd},{h?.LastContact:yyyy-MM-dd},{war?.PeaceOn:yyyy-MM-dd},{h?.Phase},{Members("USA")},{Members("AFG")},{war?.Battles.Length},{occupied.Length},{control},{domestic},{country.GovernmentTerm},{Quote(country.Politics?.Power.Leader.Name)},{country.Institutions?.Practice.Authority},{h?.ServiceDeaths},{h?.CivilDeaths},{h?.Displaced},{Quote(h?.Agreement?.Terms)},{use}," +
                $"{civil?.Phase},{civil?.Regions.Length},{Quote(civil?.Opposition)},{city?.Government:F2},{city?.Opposition:F2},{civil?.Viability:F2},{civil?.TransferOn:yyyy-MM-dd},{civil?.Objective}");
            previous = status;
        }
        if (date == end) break;
        world = sim.Advance(world, true);
    }
}
