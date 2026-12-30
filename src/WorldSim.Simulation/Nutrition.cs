using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class Nutrition
{
    private static double Unit(double value) => Math.Clamp(value, 0, 1);

    internal static double Risk(RegionState region) => region.Accounts?.Food?.Nutrition?.Unrest ?? 0;

    // Priority rations come out of existing meals. Income groups still account for
    // 20%, 60% and 20% of residents, including the protected households.
    internal static (FoodAccess? Access, double Priority) Distribute(FoodAccounts food, CountryState government, long people, double soldiers)
    {
        if (food.Access is not { } access || food.Demand <= 0) return (food.Access, 0);
        var control = government.CivicAccess;
        var capture = Unit((government.Politics?.Power?.Patronage ?? 0) / 100d);
        var rationing = control?.Rationing ?? 0;
        var military = Unit(soldiers / Math.Max(1d, people));
        var privileged = Math.Min(.15, military * rationing + .04 * capture * (control?.Planning ?? 0));
        var transfer = Math.Min(privileged * (1 - access.Upper), .25 * (.2 * access.Lower + .6 * access.Middle));
        if (transfer <= 0) return (access, 0);
        var left = 1 - transfer / (.2 * access.Lower + .6 * access.Middle);
        return (access with
        {
            Lower = access.Lower * left,
            Middle = access.Middle * left,
            Upper = access.Upper + transfer / .2
        }, transfer * food.Demand);
    }

    // One step per settled month. The five stages are game thresholds, not IPC assessments.
    internal static NutritionState? Step(NutritionState? old, FoodAccounts food, long people, double health,
        double censorship, double isolation, double informal, double priority, int days)
    {
        if (food.Demand <= 0 || people <= 0) return null;
        var gap = Unit(food.UnmetDemand / food.Demand);
        var poor = 1 - (food.Access?.Lower ?? 1 - gap);
        var severity = Unit(gap + .35 * Math.Max(0, poor - gap));
        if (severity < .05 && priority == 0 && (old == null || old is
            {
                Stage: 1, Wasting: < .001,
                ChildhoodDamage: 0, DirectRemainder: 0, DiseaseRemainder: 0, TotalDirectDeaths: 0, TotalDiseaseDeaths: 0
            })) return null;
        var months = severity >= .12 ? (old?.Months ?? 0) + 1 : 0;
        var deficit = Unit(.72 * (old?.Deficit ?? 0) + .36 * Math.Max(0, severity - .06));
        var exposure = Unit(severity / .3);
        var wasting = Unit(.75 * (old?.Wasting ?? 0) + .32 * deficit * exposure);
        var damage = Unit(.996 * (old?.ChildhoodDamage ?? 0) + .025 * Math.Max(0, wasting - .18));
        var illness = Unit(.6 * (old?.Infection ?? 0) + .55 * wasting * (1 - .8 * Unit(health)));
        // Disease persists after supplies return. Carry fractional deaths even in small regions.
        var starvation = Math.Pow(Math.Max(0, wasting - .2), 2) * deficit * .046 * exposure;
        var infections = .016 * illness * Math.Max(0, wasting - .15);
        var expected = people * starvation * days / 30 + (old?.DirectRemainder ?? 0);
        var secondary = people * infections * days / 30 + (old?.DiseaseRemainder ?? 0);
        var direct = Math.Min(people - 1, (long)expected);
        var indirect = Math.Min(people - 1 - direct, (long)secondary);
        var stage = months >= 3 && gap >= .3 && wasting >= .3 && starvation + infections >= .006 ? 5 :
            deficit >= .45 && wasting >= .18 ? 4 : deficit >= .21 || severity >= .4 ? 3 :
            deficit >= .075 || severity >= .12 || wasting >= .12 ? 2 : 1;
        var concealed = stage >= 3 && censorship > .75 && isolation > .55;
        var reported = concealed ? stage - 1 : stage;
        var pressure = Unit(.8 * (old?.ExternalPressure ?? 0) + (old?.AidBlocked == true ? .26 : 0));
        // A government that conceded access keeps the corridor open for this crisis.
        var blocked = concealed && old?.AidRequested != true && isolation + censorship > 1.65 + pressure;
        var premium = Unit(.5 * (old?.InformalPremium ?? 0) + severity * (.1 + .6 * informal));
        var unrest = Unit(.62 * (old?.Unrest ?? 0) + .45 * deficit + .21 * premium + (blocked ? .12 : 0));
        return new(stage, reported, months, deficit, wasting, damage, illness, premium, priority,
            stage >= 3 && (reported >= 3 || old?.AidRequested == true) && !blocked, blocked, pressure, stage >= 4 && gap > .1, unrest,
            direct, indirect, (old?.TotalDirectDeaths ?? 0) + direct, (old?.TotalDiseaseDeaths ?? 0) + indirect,
            expected - Math.Floor(expected), secondary - Math.Floor(secondary));
    }

    internal static RegionState Close(RegionState old, RegionState next, CountryState country, long people,
        DateOnly month, DateOnly date, int seed, ImmutableArray<WorldEvent>.Builder events)
    {
        if (next.Accounts is not { Food: { Demand: > 0 } food } accounts) return next;
        var prior = old.Accounts?.Food?.Nutrition;
        var (access, priority) = Distribute(food, country, people, accounts.DefensePersonnel);
        food = food with { Access = access };
        var controls = country.CivicAccess;
        var n = Step(prior, food, people, next.HealthCoverage, controls?.Censorship ?? 0,
            controls?.Isolation ?? 0, controls?.InformalShare ?? 0, priority, DateTime.DaysInMonth(month.Year, month.Month));
        if (n == null) return next;
        void Report(string type, string title, string message) =>
            events.Add(new($"{date:yyyyMMdd}/{type}/{next.Id}", type, date, country.Id, next.Id, title, message, null));
        if (n.ReportedStage != (prior?.ReportedStage ?? 1) && Math.Max(n.ReportedStage, prior?.ReportedStage ?? 1) >= 3)
            Report("food_crisis", n.ReportedStage switch
            {
                5 => "Hladomor",
                4 => "Potravinová nouze",
                3 => "Potravinová krize",
                _ => "Ústup potravinové krize"
            }, $"Hlášený stupeň potravinové krize v regionu dosáhl {n.ReportedStage} z 5.");
        if (n.AidRequested && prior?.AidRequested != true)
            Report("food_aid_request", "Žádost o potravinovou pomoc", "Vláda požádala o dodávky jídla do postiženého regionu.");
        if (n.AidBlocked && prior?.AidBlocked != true)
            Report("food_aid_blocked", "Omezení humanitární pomoci", "Vláda omezuje přístup k obyvatelstvu. Roste zahraniční tlak na otevření koridorů.");
        if (n.Unrest >= .35 && (prior?.Unrest ?? 0) < .35)
            Report("food_protest", "Protesty kvůli nedostatku jídla", "Obyvatelé požadují dostupné jídlo a spravedlivé příděly.");
        if (n.Unrest > .48 && RandomEventCalendar.Sample(seed, date, "food-riots", next.Id) <
            n.Unrest * .35 * (1 - .007 * (country.Safety?.SenseOfSafety ?? 50)))
        {
            n = n with { Unrest = Unit(n.Unrest + .2) };
            Report("food_riot", "Rabování skladů", "Nepokoje narušily zásobování a místní obchod.");
        }
        return next with
        {
            Satisfaction = Math.Max(0, next.Satisfaction - 17 * n.Unrest),
            Accounts = accounts with { Food = food with { Nutrition = n } }
        };
    }
}
