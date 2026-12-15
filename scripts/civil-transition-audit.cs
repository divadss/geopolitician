#:project ../src/WorldSim.Core/WorldSim.Core.csproj
#:property PublishAot=false
#:property NuGetAudit=false

// Isolated political sensitivity checks, not reconstructions of the opening economies.
// Run from the repository root with dotnet run -c Release --file scripts/civil-transition-audit.cs
using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Case[] samples =
[
    new("Afghanistan", 2001, 10, 12, 10, true, 6, 48, new(36, 59, 52, 94, 44, 75, 12, 75)),
    new("Iraq", 2003, 3, 26, 13, true, 5, 58, new(36, 32, 34, 55, 45, 70, 18, 60)),
    new("Kosovo", 1999, 3, 65, 20, true, 3, 35, new(58, 60, 53, 65, 60, 40, 40, 70)),
    new("Libya", 2011, 3, 30, 20, true, 8, 41, new(29, 42, 44, 50, 42, 80, 14, 54)),
    new("Falklands", 1982, 4, 80, 0, false, 3, 14, new(75, 70, 67, 82, 82, 28, 74, 90)),
    new("Vietnam", 1965, 3, 50, 20, true, 96, 25, new(40, 50, 40, 45, 38, 72, 22, 65))
];
var population = Enumerable.Range(1, 8).ToDictionary(i => $"r{i}", i => 1000L * i);
Console.WriteLine("case,seed,months,firstCrisis,transfer,insurgency,civilWar,restoration,stable,finalPhase,finalViability");
foreach (var sample in samples)
    for (var seed = 0; seed < 100; seed++)
    {
        var rng = new Random(seed);
        double Vary(double range) => range * (rng.NextDouble() * 2 - 1);
        var start = new DateOnly(sample.Year, sample.Month, 1);
        var c = sample.Conditions;
        var condition = c with { Loyalty = c.Loyalty + Vary(10), Finance = c.Finance + Vary(5),
            Administration = c.Administration + Vary(9), Support = c.Support + Vary(10) };
        CivilConflict state = new("host", "sample", "foreign", start, start, "Opposition",
            sample.Organized ? CivilTransition.Change : CivilTransition.Limited, sample.Recognition, 0,
            CivilTransition.Active, [.. population.Keys.Select(r => new LocalAuthority(r, sample.Opposition,
                0, condition.Support, condition.Administration, 50, 90, 0))], 0, 0);
        int? crisis = null;
        var insurgency = false;
        var civilWar = false;
        var months = sample.Duration + 36;
        for (var m = 1; m <= months && state.ResolvedOn == null; m++)
        {
            var active = m <= sample.Duration;
            var pressure = active ? Math.Clamp(sample.Pressure + Vary(18), 0, 75) : 0;
            var regions = state.Regions.Select(r => CivilTransition.Review(r with
            {
                Support = Math.Clamp(condition.Support - .3 * r.Intensity, 0, 100),
                Safety = Math.Clamp(55 - .25 * pressure + Vary(8), 0, 100)
            }, condition, pressure, state.Recognition, sample.Organized, state.TransferOn != null, Vary(5))).ToImmutableArray();
            state = CivilTransition.Settle(state, start.AddMonths(m), condition, regions, population, active, true, Vary(5));
            if (state.CrisisMonths > 0) crisis ??= m;
            insurgency |= state.Phase == CivilTransition.Uprising;
            civilWar |= state.Phase == CivilTransition.CivilWar;
            if (state.Regions.Any(r => Math.Abs(r.Government + r.Foreign + r.Opposition - 100) > 1e-8))
                throw new InvalidOperationException("Inconsistent regional control");
        }
        Console.WriteLine($"{sample.Name},{seed},{months},{crisis},{state.TransferOn:yyyy-MM-dd},{insurgency},{civilWar}," +
            $"{state.RestorationOn:yyyy-MM-dd},{state.ResolvedOn:yyyy-MM-dd},{state.Phase},{state.Viability:F2}");
    }

internal sealed record Case(string Name, int Year, int Month, double Recognition, double Opposition,
    bool Organized, int Duration, double Pressure, CivilConditions Conditions);
