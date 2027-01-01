using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class IntelligenceCalendar
{
    // Only physical activity can generate a location report. No access to cabinet
    // objectives, readiness thresholds or the eventual outcome of the crisis.
    private sealed record Signal(string Actor, string Concerned, string Region, int Troops, int Equipment,
        int Supply, double Visibility, bool Defensive, bool Routine, bool Transfer = false);

    private IEnumerable<Signal> Concentrations(SecurityState state, DateOnly date, bool weekly)
    {
        foreach (var force in state.Defense)
        {
            if (force.Composition == null || force.ActivePersonnel is not > 0) continue;
            var id = force.CountryId;
            if (force.Assembly is { } primary)
            {
                foreach (var plan in (force.OtherAssemblies ?? []).Prepend(primary))
                {
                    if (state.AtWar(id, plan.Opponent, date)) continue;
                    var columns = ArmyFormations.For(force.Composition)
                        .Where(g => FormationDeployments.StagingOpponent(g) == plan.Opponent).ToArray();
                    var main = columns.Where(g => g.Movement == null && plan.Sites.Contains(g.RegionId)).GroupBy(g => g.RegionId).MaxBy(g => g.Sum(u => u.Personnel));
                    if (plan.Sites.IsEmpty || main == null && plan.Stores == 0) continue;
                    var region = main?.Key ?? plan.Sites[0];
                    var troops = main?.Sum(g => g.Personnel) ?? 0;
                    var mechanized = main?.Where(g => g.Mobility == GroundMobility.Mechanized).Sum(g => g.Personnel) ?? 0;
                    var equipment = plan.Equipment + mechanized / 8;
                    var supply = plan.Stores + plan.Ammunition;
                    var size = Math.Clamp((troops + 3d * equipment + supply) / (.15 * force.ActivePersonnel.Value), 0, 1);
                    var covert = state.Preparations?.Any(p => p.Country == id && p.Opponent == plan.Opponent &&
                        p.Mode == "covert") == true;
                    yield return new(id, plan.Opponent, region, troops, equipment, supply,
                        (.18 + .82 * size) * (covert ? .55 : 1), plan.Alert > 0, false);
                }
            }
            else if (weekly && force.ActiveDaysThisMonth == 0 && !state.Disputes.Any(w =>
                w.WarSince != null && w.PeaceOn == null && w.Involves(id)))
            {
                // Routine rotations and exercises can be misidentified. A quiet
                // garrison cannot create a report by itself.
                foreach (var movement in ArmyFormations.For(force.Composition).Where(g =>
                    g.Movement is { Purpose: MarchPurpose.Transfer or MarchPurpose.Cruise } && g.Mission == null &&
                    g.Personnel >= Math.Max(50, .01 * force.ActivePersonnel.Value)))
                {
                    var r = movement.Movement!.DestinationRegionId;
                    foreach (var other in frontierNeighbours.Value[r])
                        yield return new(id, other, r, movement.Personnel, 0, 0, .24, false, true, movement.Movement.Purpose == MarchPurpose.Transfer);
                }
            }
        }
    }

    private readonly Lazy<ILookup<string, string>> frontierNeighbours = new(() =>
    {
        var owners = ScenarioIndex.For(scenario).Owners;
        return (scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.FleetOnly && !l.SeaCrossing)
            .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) })
            .Where(x => owners.ContainsKey(x.Item1) && owners.ContainsKey(x.Item2) && owners[x.Item1] != owners[x.Item2])
            .Select(x => (x.Item1, Other: owners[x.Item2])).Distinct().ToLookup(x => x.Item1, x => x.Other);
    });

    private SecurityState Protest(SecurityState state, string observer, string actor)
    {
        var key = BilateralDiplomacy.Key(observer, actor);
        var first = string.CompareOrdinal(observer, actor) < 0;
        var a = first ? observer : actor;
        var b = first ? actor : observer;
        var relations = state.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var old = BilateralDiplomacy.Score(a, b, BilateralDiplomacy.Opening(scenario.Security, a, b), null, relations);
        // A protest alone cannot trip the automatic declaration threshold.
        static double Cool(double value) => Math.Min(value, Math.Max(-99, value - 2));
        var score = first ? old with { FromFirst = Cool(old.FromFirst) } : old with { FromSecond = Cool(old.FromSecond) };
        return state with
        {
            DiplomaticRelations = relations.SetItem(key, score),
            Disputes = [.. state.Disputes.Select(w => w.DomesticOpposition != null ? w :
                w.SideA == observer && w.SideB == actor ? w with { AttitudeA = Cool(w.AttitudeA) } :
                w.SideB == observer && w.SideA == actor ? w with { AttitudeB = Cool(w.AttitudeB) } : w)]
        };
    }

    internal static BorderObservation Interpret(string region, int troops, int equipment, int supply,
        bool defensive, bool routine, double accuracy, double draw, bool transfer = false)
    {
        var mistaken = draw < .14 * (1 - accuracy);
        var activity = defensive ? "Defensive deployment" : routine != mistaken
            ? transfer ? "Routine transfer" : "Exercise" : "Concentration";
        int Estimate(int amount) => amount <= 0 ? 0 : (int)Math.Max(1, Math.Round(amount *
            (1 + (draw - .5) * (1 - accuracy)) / 10) * 10);
        return new(region, Estimate(troops), Estimate(equipment), Estimate(supply), activity);
    }
}
