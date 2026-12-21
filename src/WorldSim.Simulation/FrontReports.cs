using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FrontReports
{
    internal static ImmutableArray<FrontMonth>? Update(ImmutableArray<FrontMonth>? prior,
        DateOnly month, BattleDay[] days, List<ServiceChange>? changes)
    {
        if (days.Length == 0) return prior;
        var rows = prior ?? [];
        foreach (var day in days)
        {
            if (day.Line is not { } line || day.RegionId == null) continue;
            var index = rows.Length - 1;
            while (index >= 0 && rows[index].Month == month && rows[index].Battle != day.BattleId) index--;
            var append = index < 0 || rows[index].Month != month;
            var row = append ? new FrontMonth(month, day.BattleId, day.RegionId) : rows[index];
            var people = line.Left.Engaged + line.Right.Engaged;
            row = row with
            {
                Days = row.Days + 1,
                PersonDays = row.PersonDays + people,
                Peak = Math.Max(people, row.Peak),
                ContactHours = row.ContactHours + line.Sectors.Sum(s => s.Hours),
                OffensiveDays = row.OffensiveDays + (line.Left.OffensiveDays + line.Right.OffensiveDays > 0 ? 1 : 0)
            };
            foreach (var change in changes ?? [])
            {
                if (change.Battle != day.BattleId) continue;
                row = row with
                {
                    Killed = row.Killed + change.Dead,
                    Wounded = row.Wounded + change.Injured,
                    Minor = row.Minor + change.Minor,
                    Critical = row.Critical + change.Critical,
                    Captured = row.Captured + change.Captured,
                    Missing = row.Missing + change.Missing,
                    CrewCases = row.CrewCases + change.CrewCases,
                    CrewDeaths = row.CrewDeaths + change.CrewDeaths,
                    ShellingDeaths = row.ShellingDeaths + change.ShellingDeaths
                };
            }
            rows = append ? rows.Add(row) : rows.SetItem(index, row);
        }
        return rows;
    }

    internal static ImmutableArray<FrontMonth>? Reclassify(ImmutableArray<FrontMonth>? prior, ServiceRecoveryCohort cohort)
    {
        if (prior is not { } rows || cohort.Battle == null) return prior;
        for (var i = rows.Length - 1; i >= 0; i--)
        {
            var row = rows[i];
            if (row.Month != cohort.InjuryMonth || row.Battle != cohort.Battle) continue;
            var n = cohort.Personnel;
            return rows.SetItem(i, row with
            {
                Wounded = row.Wounded - n,
                Critical = row.Critical - n,
                Killed = row.Killed + n,
                DiedOfWounds = row.DiedOfWounds + n
            });
        }
        return prior;
    }
}
