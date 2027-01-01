using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PreparatoryReadiness
{
    internal static (int Minimum, int Limit, double Required, double Share) Profile(string mode) => mode switch
    {
        "rapid" => (2, 24, .38, .055),
        "thorough" => (28, 180, .78, .2),
        "covert" => (14, 120, .61, .075),
        _ => (8, 90, .60, .12)
    };

    internal static int Present(DefenseState force, AssemblyPlan plan)
    {
        if (force.Composition == null) return 0;
        var count = 0;
        foreach (var group in ArmyFormations.For(force.Composition))
        {
            if (group.Branch != MilitaryBranch.Land || group.Movement != null || !plan.Sites.Contains(group.RegionId)) continue;
            if (group.Mission != null)
            {
                if (FormationDeployments.StagingOpponent(group) == plan.Opponent) count += group.Personnel;
                continue;
            }
            // The same garrison cannot be counted at full strength against two neighbours.
            var sharing = force.Assembly is { } primary && primary.Opponent != plan.Opponent &&
                primary.Sites.Contains(group.RegionId) ? 2 : 1;
            foreach (var second in force.OtherAssemblies ?? [])
                if (second.Opponent != plan.Opponent && second.Sites.Contains(group.RegionId)) sharing++;
            count += group.Personnel / sharing;
        }
        return count;
    }

    internal static double Score(DefenseState force, AssemblyPlan plan, int troops, double share, bool overseas)
    {
        var target = Math.Max(1, (force.ActivePersonnel ?? 0) * share);
        var supply = Math.Min(plan.Stores, Math.Min(plan.Ammunition * 3d, plan.Equipment * 2d));
        var lift = overseas ? Math.Min(1, plan.LiftReady / target) : 1;
        return Math.Clamp(.30 * Math.Min(1, troops / target) + .25 * Math.Min(1, supply / (.28 * target)) +
            .22 * force.Readiness / 100 + .13 * (force.Stores?.Availability ?? .5) + .10 * lift, 0, 1);
    }

    // The attacker can only respond to an observed counter-deployment.
    internal static bool Deterred(SecurityState security, string actor, string other, DateOnly on, double tolerance)
    {
        var report = IntelligenceCalendar.Service(security, actor)?.Reports.FirstOrDefault(r =>
            r.Subject == other && r.Concerned == actor && r.Observation is { Activity: "Defensive deployment" } &&
            r.Confidence >= 65 && on.DayNumber - r.On.DayNumber is >= 0 and < 14);
        if (report?.Observation == null) return false;
        var force = security.Defense.FirstOrDefault(f => f.CountryId == actor);
        if (force?.AssemblyFor(other) is not { } own) return false;
        var deployed = Math.Max(.05 * (force.ActivePersonnel ?? 0), Present(force, own));
        var opposition = report.Observation.Personnel * (.5 + report.Confidence / 200d);
        return opposition > Math.Max(1, deployed) * tolerance * (.6 + .008 * force.Readiness);
    }
}

public sealed partial class WorldEngine
{
    private static WorldState EndPreparation(WorldState world, WarPreparation plan, string? reason)
    {
        var security = world.Security!;
        var remaining = security.Preparations!.Value.Remove(plan);
        world = world with { Security = security with { Preparations = remaining.IsEmpty ? null : remaining } };
        // A cancelled, possibly undetected operation belongs in cabinet minutes.
        if (reason == null || world.PlayerStates?.Find(plan.Country) is not { Office: { } office } player ||
            office.Leader.Mandate != plan.Motion.Mandate) return world;
        return Minute(world, player, plan.Motion, "cancelled", reason);
    }

    internal WorldState ReviewPreparations(WorldState world)
    {
        foreach (var plan in world.Security!.Preparations ?? [])
        {
            var id = plan.Country;
            var other = plan.Opponent;
            var security = world.Security!;
            var government = world.Countries.FirstOrDefault(c => c.Id == id);
            var force = security.Defense.FirstOrDefault(f => f.CountryId == id);
            if (world.PlayerStates?.Find(id) is not { InOffice: true } player ||
                player.Office!.Leader.Mandate != plan.Motion.Mandate || government == null ||
                government.GovernmentTerm != plan.Term || government.DeploymentMandate == null ||
                government.Institutions?.HasState != true || force?.Governance?.CanContinue == false ||
                force?.ActivePersonnel is not > 0 || WarObstacle(world, player, plan.Motion) != null)
            {
                world = EndPreparation(world, plan, "Mandate lost");
                continue;
            }

            var days = world.Date.DayNumber - plan.Since.DayNumber;
            var profile = PreparatoryReadiness.Profile(plan.Mode);
            var assembly = force.AssemblyFor(other);
            var overseas = StateFrontier.Read(_scenario, world, id).With(other)?.Legal != true;
            var present = assembly == null ? 0 : PreparatoryReadiness.Present(force, assembly);
            var readiness = assembly == null ? 0 : PreparatoryReadiness.Score(force, assembly, present, profile.Share, overseas);
            if (days >= profile.Minimum && plan.Mode == "automatic" &&
                PreparatoryReadiness.Deterred(security, id, other, world.Date, 1.3))
            {
                world = EndPreparation(world, plan, "Attack deterred");
                continue;
            }
            if (days < profile.Minimum || readiness < profile.Required || present == 0 ||
                overseas && assembly?.LiftReady is not > 0 || force.Governance?.CanAuthorize == false)
            {
                if (days >= profile.Limit)
                {
                    world = EndPreparation(world, plan, "Insufficient readiness");
                    continue;
                }
                var updated = plan with { Readiness = Math.Round(readiness * 100, 1), Present = present };
                if (updated != plan)
                    world = world with { Security = security with { Preparations = security.Preparations!.Value.Replace(plan, updated) } };
                continue;
            }
            // Other proposals on the agenda constrain new filings, not an already approved mandate.
            var authority = PlayerAuthority.Powers(world, player with { Office = player.Office with { Agenda = [] } },
                government, _scenario).FirstOrDefault(p => p.Id == "war");
            var consent = DeploymentAuthorization.Decide(government, government.Institutions.Government?.Charter ??
                (government.Institutions.Government?.NewConstitution == true ? null : _scenario.Countries[_countryIndex[id]].Charter),
                world.Date, DeploymentMission.Expedition, executiveOrder: true);
            var aim = RequestedAim(world, id, plan.Motion) ?? plan.Aim;
            if (authority?.Authority != plan.Motion.Authority || authority?.Obstacle != null ||
                consent?.Permitted == false || !(aim.Targets ?? []).SequenceEqual(plan.Aim.Targets ?? []))
            {
                world = EndPreparation(world, plan, "Mandate lost");
                continue;
            }
            var declared = Declare(EndPreparation(world, plan, null), id, other, player.PreviousEvent, consent,
                "Rozhodnutí vlády", aim);
            var war = declared.Security!.Disputes.FirstOrDefault(w => w.Opposes(id, other));
            if (war == null || WarTermination.Mode(war, government) == null)
            {
                world = EndPreparation(world, plan, "Mandate lost");
                continue;
            }
            world = WarTermination.Set(declared, war, government, plan.Motion.PeaceMode ?? "automatic", plan.Motion.Limits);
        }
        return world;
    }
}
