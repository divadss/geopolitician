#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// Run from the repository root with .NET 11. One JSON record per closed month.
// This is an observer of the regular engine, with no change to rules or inputs.
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

var months = args.Length == 0 ? 36 : int.Parse(args[0]);
if (months is < 1 or > 1200) throw new ArgumentOutOfRangeException(nameof(months));
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json");
var engine = new WorldEngine(scenario);
var world = engine.Create();
var errors = 0;
var activeShortages = new Dictionary<string, string>();
for (var index = 1; index <= months; index++)
{
    int brokenPairs = 0, shortages = 0, recoveries = 0, recoveriesWithoutCause = 0, blackouts = 0;
    while (world.Date < scenario.Start.AddMonths(index))
    {
        world = engine.Advance(world, true);
        foreach (var e in world.Events)
        {
            if (e.Type == "regional_energy_shortage")
            {
                shortages++;
                if (e.RegionId == null || !activeShortages.TryAdd(e.RegionId, e.Id)) brokenPairs++;
            }
            if (e.Type == "Blackout") blackouts++;
            if (e.Type != "regional_energy_recovery") continue;
            recoveries++;
            if (e.CauseId == null) recoveriesWithoutCause++;
            if (e.RegionId == null || !activeShortages.Remove(e.RegionId, out var cause) || cause != e.CauseId)
                brokenPairs++;
        }
    }

    var regions = world.Regions;
    var countries = world.Countries;
    var clinics = regions.Select(r => r.PublicServices?.Healthcare).OfType<HealthcareMonth>().ToArray();
    var schools = regions.Select(r => r.PublicServices?.Education).OfType<SchoolIntake>().ToArray();
    var safety = countries.Select(c => c.Safety?.Months.LastOrDefault()).OfType<SafetyMonth>().ToArray();
    var transport = regions.Select(r => r.Transport).OfType<RegionalTransport>().ToArray();
    var tourists = world.Tourism!.Flows;
    var politics = countries.Select(c => c.Politics).OfType<PoliticalLife>().ToArray();
    var development = countries.Select(c => c.Development).OfType<Development>().ToArray();
    var books = world.Power!.Countries.Values;
    var checks = new Dictionary<string, long>
    {
        ["referralDifference"] = clinics.Sum(h => h.TreatedElsewhere - h.IncomingTreatments),
        ["energyEpisodes"] = brokenPairs + regions.Count(r => r.EnergyShortageId != activeShortages.GetValueOrDefault(r.Id)),
        ["overGrid"] = books.SelectMany(b => b.Regions).Count(g => Math.Abs(g.NetIn) > g.Capacity + 1e-8),
        ["netGrid"] = books.Count(b => Math.Abs(b.Regions.Sum(g => g.NetIn)) > 1e-7),
        ["powerBalance"] = books.Count(b => Math.Abs(b.Demand - b.Used - b.Unserved) > 1e-7),
        ["fuelUse"] = books.SelectMany(b => b.Fuels).Count(f => f.Used < 0 || f.Used > f.Demand + 1e-7),
        ["duplicateMilestones"] = development.Count(d => d.Milestones.DistinctBy(m => m.Name).Count() != d.Milestones.Length),
        ["overClinic"] = clinics.Count(h => h.UnusedCapacity < 0 || h.UnmetDemand < 0),
        ["overSchool"] = schools.Count(s => s.Admitted > s.Capacity.UsableUnits || s.UnmetDemand < 0),
        ["overBeds"] = regions.Count(r => r.Accounts?.Tourism is { } t && t.BedNights > t.AvailableBedNights),
        ["overTrips"] = tourists.Count(f => f.OvernightTrips + f.DayTrips > f.PassengerCapacity),
        ["crimeOrder"] = safety.SelectMany(s => s.Crime).Count(c => c.Incidents < c.Reports || c.Reports < c.Recorded || c.Recorded < 0),
        ["ages"] = development.Count(d => d.Observation.Population != d.Ages.Children + d.Ages.Seniors + d.Ages.WorkingAge),
        ["support"] = politics.Count(t => Math.Abs(t.Parties.Sum(a => a.Support) - 100) > .01),
        ["polls"] = politics.Count(t => Math.Abs(t.Parties.Sum(a => a.Poll) - 100) > .01),
        ["railWithoutAccess"] = transport.Count(t => t.RailAccess == 0 && t.Activity?.RailTonneKm > 0),
    };
    errors += checks.Values.Count(n => n != 0);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        world.Date, scenario.EventSeed, checks,
        countries = countries.Length, regions = regions.Length,
        clinics = clinics.Length, schools = schools.Length,
        destinations = regions.Count(r => r.Accounts?.Tourism is { AvailableBedNights: > 0 }),
        tripLinks = tourists.Length, trips = tourists.Sum(f => f.OvernightTrips + f.DayTrips),
        safety = safety.Length, openCases = safety.Sum(s => s.CourtOpen),
        courtIntake = safety.Sum(s => s.CourtAcceptedReferrals + s.CourtOtherIntake),
        courtClosed = safety.Sum(s => s.CourtClosed),
        courtBacklogCountries = safety.Count(s => s.CourtOpen > 0),
        worstQueues = countries.Where(c => c.Safety != null).OrderByDescending(c => c.Safety!.OpenCourtCases)
            .Take(5).Select(c => new { c.Id, c.Safety!.OpenCourtCases }),
        rail = transport.Count(t => t.Activity?.RailTonneKm > 0),
        river = transport.Count(t => t.Activity?.RiverTonneKm > 0),
        transport = transport.Length, projects = transport.Count(t => t.Project != null),
        shortages, recoveries, recoveriesWithoutCause, blackouts,
        generationTwh = books.Sum(b => b.Generation), powerDemandTwh = books.Sum(b => b.Demand),
        unservedTwh = books.Sum(b => b.Unserved), gasDemandTwh = books.Sum(b => b.Fuels[1].Demand),
        gasGapTwh = books.Sum(b => b.Fuels[1].Demand - b.Fuels[1].Used),
        interestAboveRevenue = countries.Count(c => c.Budget is { } b && b.Interest > b.Revenue),
        governmentArrears = countries.Count(c => c.Budget?.PaymentArrears > 1e-6),
        netMillionUsd = books.Sum(b => b.Trade!.NetUsd), purchasesMillionUsd = books.Sum(b => b.Trade!.PurchasesUsd),
        society = countries.Count(c => c.Society != null), records = world.Records?.Length,
        housing = regions.Count(r => r.Housing != null), progress = countries.Count(c => c.Progress != null),
        technology = regions.Count(r => r.TechnologyAdoption != null),
        agreements = countries.Count(c => c.Society?.Talks?.Stage == "In force"),
        assemblies = countries.Count(c => c.Assembly != null), politicalProfiles = politics.Length,
        cabinets = politics.Count(t => t.Ministers.Length > 0), systems = politics.Select(t => t.System.Method).Distinct().Count(),
        firstTechnologies = development.Where(d => d.Milestones.Length > 0).GroupBy(d => d.Milestones[0].Name)
            .ToDictionary(g => g.Key, g => g.Count()),
        realOutputUsd = months > 36 ? development.ToDictionary(d => d.Observation.CountryId, d => d.Observation.RealOutputUsd) : null,
        excludedParents = world.Constitution?.States.Select(s => s.Parent).Distinct(),
        milestones = development.Sum(d => d.Milestones.Length),
        banks = countries.Count(c => c.Banking != null), publicWorks = world.PublicProjects?.Length,
        foodMonths = regions.Sum(r => r.FoodStock) / regions.Sum(r => r.Accounts!.Food!.Demand),
    }));
}
return errors == 0 ? 0 : 1;
