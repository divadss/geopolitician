using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record TransportConstruction(int Region, TransportProject Project, double Limit, int Currency)
{
    internal static TransportConstruction? Plan(WorldState world, int[] domestic, int[] currencies, DateOnly month,
        double limitUsd, bool canStart, int seed, GrantRoad? compactRoad = null, bool island = false,
        (string Region, double Target)? railPriority = null,
        IReadOnlyDictionary<string, double>? portCongestion = null, double supplyPressure = 0)
    {
        if (limitUsd <= 0) return null;
        var best = 0d;
        var target = -1;
        TransportProject? project = null;
        foreach (var i in domestic)
        {
            var r = world.Regions[i];
            if (r.Transport is not { } n) continue;
            if (n.Project is { CompletedOn: null } active)
            {
                target = i;
                project = active;
                break;
            }
            if (!canStart || n.Activity is not { } a) continue;
            // The grant finances only the local portion of the contracted
            // works in a district still administered by the beneficiary.
            if (compactRoad?.RegionId == r.Id && n.Project == null &&
                !domestic.Any(j => world.Regions[j].Transport?.Project is { CompletedOn: null }))
            {
                target = i;
                project = new("motorwayQuality", month, compactRoad.Months, compactRoad.DomesticUsd);
                break;
            }
            var annualUsd = 12 * r.NominalOutput / world.Currencies[currencies[i]].UnitsPerDollar;
            var road = a.CarKm + a.RoadTonneKm * 1.6;
            var rail = a.RailTonneKm * 3 + a.RoadTonneKm * 1.3 + .24 * a.CarKm;
            // Congested seaports compete with the same region's road and rail
            // projects for the existing appropriation. Inland buyers improve
            // their freight connections under sustained supply pressure.
            var port = portCongestion?.GetValueOrDefault(r.Id) ?? 0;
            if (port > 0) Consider("cargoPort", (road + rail) * (1 + supplyPressure) * port * 2,
                n.PortImprovement, .005, 30);
            rail *= 1 + .6 * supplyPressure;
            road += .4 * supplyPressure * a.RoadTonneKm;
            Consider("motorwayAccess", road, n.MotorwayAccess, .008, 42);
            if (n.RailAccess > 0 || !island) Consider("railAccess", rail, n.RailAccess, .007, 48);
            Consider("motorwayQuality", road * n.MotorwayAccess / 100, n.MotorwayQuality, .003, 24);
            Consider("railQuality", rail * n.RailAccess / 100, n.RailQuality, .003, 30);

            if (a.Waterway is { CapacityTonnes: > 0 } dock)
            {
                var use = (dock.HandledTonnes + dock.ThroughTonnes) * 80;
                var pressure = Math.Min(1, dock.HandledTonnes / dock.CapacityTonnes + dock.Damage);
                Consider("waterway", use * (1 + 4 * pressure), n.WaterwayImprovement, .004, 30);
            }

            void Consider(string kind, double use, double score, double share, int months)
            {
                var cost = Math.Max(.05, annualUsd * share);
                // Weigh unmet demand against cost, allowing for economies of scale.
                // A mandate can reorder new works, never replace an active
                // project, ignore a grant, bypass credit or shorten construction.
                var renewal = kind == "railQuality" && railPriority is { } goal && goal.Region == r.Id &&
                    n.RailAccess > 0 && n.RailQuality < goal.Target;
                var benefit = renewal ? double.PositiveInfinity : use * Math.Pow(1 - score / 100, 2) / Math.Sqrt(cost);
                if (benefit <= best || score >= 95) return;
                best = benefit;
                target = i;
                // Local site preparation varies by up to a year. Fix the duration with the first payment.
                var preparation = (int)(13 * RandomEventCalendar.Sample(seed, month, kind, r.Id));
                project = new(kind, month, months + preparation, cost);
            }
        }
        if (project is null) return null;
        var currency = currencies[target];
        var payment = Math.Min(limitUsd, Math.Min(project.CostMillionsUsd - project.SpentMillionsUsd,
            project.CostMillionsUsd / project.ConstructionMonths));
        return new(target, project, payment * world.Currencies[currency].UnitsPerDollar, currency);
    }

    internal RegionalTransport Settle(RegionalTransport network, double paidUsd, DateOnly date)
    {
        if (paidUsd <= 0) return network;
        var spent = Math.Min(Project.CostMillionsUsd, Project.SpentMillionsUsd + paidUsd);
        var done = Project.CostMillionsUsd - spent <= 1e-9 * Project.CostMillionsUsd;
        network = network with
        {
            Project = Project with
            {
                SpentMillionsUsd = spent,
                LastSpendMillionsUsd = paidUsd,
                CompletedOn = done ? date : null
            }
        };
        if (!done) return network;
        return Project.Kind switch
        {
            "motorwayAccess" => network with
            {
                MotorwayAccess = Math.Min(100, network.MotorwayAccess + 6),
                MotorwayQuality = network.MotorwayAccess == 0 ? 55 : network.MotorwayQuality
            },
            "railAccess" => network with
            {
                RailAccess = Math.Min(100, network.RailAccess + 6),
                RailQuality = network.RailAccess == 0 ? 55 : network.RailQuality
            },
            "motorwayQuality" => network with { MotorwayQuality = Math.Min(100, network.MotorwayQuality + 9) },
            "cargoPort" => network with { PortImprovement = Math.Min(100, network.PortImprovement + 12) },
            "waterway" => network with { WaterwayImprovement = Math.Min(100, network.WaterwayImprovement + 15) },
            "railQuality" => network with { RailQuality = Math.Min(100, network.RailQuality + 9) },
            _ => throw new InvalidOperationException(Project.Kind)
        };
    }
}
