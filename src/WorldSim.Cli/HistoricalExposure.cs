using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Controlled field sensitivity test. Historical targets are joined externally,
// never used to set a country's casualties or the duration of a campaign.
internal static class HistoricalExposure
{
    internal static int Run()
    {
        foreach (var (name, intensity, hours, works, care, days, guns) in new[]
        {
            ("intermittent", .24, 5, .15, .55, 5, 35),
            ("border", .38, 7, .30, .65, 30, 55),
            ("conventional", .52, 10, .35, .50, 60, 90),
            ("trenches", .59, 12, .70, .25, 120, 160),
            ("total", .67, 13, .40, .30, 120, 180)
        })
        {
            const int people = 15000;
            var side = new FieldForce(20000, people, .75, .7, .7, .7, .3, .4, .15, 0,
                .45, .45, .15, .1, 0, 0, 2, 100, care, .2, 0, 0, 80, guns, 0);
            var sector = new ContactSector(.48, .48, works, works)
            { Hours = hours, Intensity = intensity, EngagedA = people, EngagedB = people };
            var line = new FieldFront(new(2000, 1, 1), "Holding", 0, 100, .25, .75, .2,
                intensity, side, side, [sector], 0, 0, 0);
            var p = new BattleParticipation("A", ConflictSide.A, 1, 70, 70, DeployedPersonnel: side.Committed);
            var losses = Enumerable.Range(1, days).Average(d =>
                ConflictRecoveryCalendar.Exposure(line with { ConsecutiveContactDays = d }, p));
            var fatalShare = ConflictRecoveryCalendar.FieldFatalShare(.2, care, 0);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                name,
                intensity,
                hours,
                works,
                care,
                days,
                guns,
                perThousand = 1000 * losses * fatalShare / people
            }));
        }
        return 0;
    }
}
