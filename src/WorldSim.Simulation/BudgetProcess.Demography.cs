using WorldSim.Core;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Simulation;

internal static partial class BudgetProcess
{
    // Use observed ages and unresolved disruption at the last close. Only
    // change the mix when demand changes. A permanently older population
    // must not take another share from schools at every vote.
    internal static ServiceNeeds? AdjustServices(CountryState country, ServiceNeeds? prior, Ministry[] rows)
    {
        if (country.Development?.Ages is not { } ages) return null;
        var residents = (double)ages.WorkingAge + ages.Children + ages.Seniors;
        if (residents <= 0) return null;
        var missing = country.Progress?.History?.Current.PupilGap ?? 0;
        var children = ages.InitialChildShare > 0 ? ages.Children / residents / ages.InitialChildShare : 1;
        var school = Math.Clamp(.5 + .5 * children + .025 * Math.Min(missing, 6), .70, 1.50);
        var care = Math.Clamp((1 + 1.5 * ages.Seniors / residents) / (1 + 1.5 * ages.InitialSeniorShare), .8, 1.5);
        // Release at most 6% of a chapter's relative demand in a single
        // vote. Carry the remaining difference into the next review.
        var oldSchool = prior?.SchoolFactor ?? 1;
        var oldCare = prior?.CareFactor ?? 1;
        var a = Math.Clamp(school / oldSchool, .94, 1.06);
        var b = Math.Clamp(care / oldCare, .94, 1.06);
        var education = rows[(int)Education];
        var health = rows[(int)Healthcare];
        var administration = rows[(int)Administration];
        var sum = education.Total + health.Total + administration.Total;
        if (sum <= 0) return null;
        var weight = sum / (a * education.Total + b * health.Total + administration.Total);
        rows[(int)Education] = education.Scale(a * weight);
        rows[(int)Healthcare] = health.Scale(b * weight);
        rows[(int)Administration] = administration.Scale(weight);
        return new(oldSchool * a, oldCare * b, education.Total * (a * weight - 1), health.Total * (b * weight - 1));
    }
}
