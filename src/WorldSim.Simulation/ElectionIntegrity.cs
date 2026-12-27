using WorldSim.Core;

namespace WorldSim.Simulation;

// Persuasion during a campaign affects support. Publication pressure on
// surveys and interference with certification are two further, distinct
// channels. Neither can assign state resources to a polling favourite.
internal readonly record struct ElectionIntegrity(double Reporting, double Certification)
{
    internal static ElectionIntegrity For(CountryState state, PowerBalance power, string? incumbent)
    {
        var order = state.Institutions?.Government;
        var charter = order?.Charter;
        if (incumbent == null || order?.Suspended == true ||
            charter?.Executive == ExecutiveModel.Directory || charter?.Head == HeadSelection.Collective ||
            state.Assembly?.Caretaker == true && charter?.Executive != ExecutiveModel.Presidential)
            return default;

        var offices = order?.Influence;
        var direction = state.Politics?.Direction;
        if (offices?.CabinetParty is { } cabinet && cabinet != incumbent ||
            direction != null && direction.Party != incumbent) return default;

        var competition = Math.Clamp(power.Competition / 100, 0, 1);
        var practice = state.Institutions?.Practice.Axes;
        var checks = practice?.ExecutiveChecks / 100 ?? competition;
        var liberties = practice?.CivilLiberties / 100 ?? competition;
        var safeguards = Math.Clamp(.45 * competition + .35 * checks + .20 * liberties, 0, 1);
        var exposure = 1 - safeguards;
        var media = Math.Clamp(power.MediaControl / 100, 0, 1) * (1 - competition);
        var commission = (order?.ElectoralBias ?? 0) / 100;

        // A new cabinet needs time and loyal appointments to convert
        // weaknesses inherited from another government into control.
        var control = 1d;
        if (offices != null)
        {
            var time = Math.Clamp(offices.Months / 24d, 0, 1);
            var staffing = direction?.Appointments ?? time;
            control = .2 + .4 * time + .4 * Math.Clamp(staffing, 0, 1);
            control *= offices.Relationship switch
            {
                ExecutiveRelationship.Cohabitation => .50,
                ExecutiveRelationship.DividedLegislature => .70,
                ExecutiveRelationship.Coalition => .78,
                ExecutiveRelationship.Interim or ExecutiveRelationship.Suspended or ExecutiveRelationship.Collective => 0,
                _ => 1
            };
        }
        var reporting = media * (.45 + .55 * exposure);
        var certification = media * exposure * exposure + commission * (.35 + .65 * exposure);
        return new(control * reporting, Math.Clamp(control * certification, 0, 1));
    }
}
