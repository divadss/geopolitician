using WorldSim.Core;

namespace WorldSim.Simulation;

public static class EconomicStability
{
    public static int? Score(CountryState subject)
    {
        if (subject.EconomyReport is not { } economy) return null;
        var stress = NationalPlanning.Stress(economy);
        var arrears = subject.Budget?.PaymentArrears > 0 || economy.Treasury.Rating == "D";
        var inflation = Math.Clamp(Math.Abs(economy.Inflation ?? .02) - .04, 0, .6);
        var supply = subject.Development?.Observation.Shortfall ?? 0;
        var external = economy.Crisis?.CurrencyStress ?? 0;
        var index = 88 - 52 * stress - 24 * external - 35 * inflation - 28 * supply - (arrears ? 21 : 0);
        return (int)Math.Round(Math.Clamp(index, 0, 100));
    }
}

internal sealed partial class IntelligenceCalendar
{
    // A planning assumption when the service has a blind spot. A government
    // can infer rough scale from population, never the missing military data.
    // The assumption is local to the decision and is not published as a report.
    internal static (double Personnel, double Readiness) PlanningEstimate(
        CountryAssessment? report, long? population, int? ownPersonnel) =>
        (report?.Personnel ?? (population > 0 ? population.Value * .004 : ownPersonnel ?? 0),
            report?.Readiness ?? 45);

    private static int Points(double value) => (int)Math.Round(Math.Clamp(value, 0, 100));

    internal CountryAssessment? Observe(IntelligenceService service, CountryState other, DefenseState? force,
        DateOnly date, bool ally, bool contact, RegionalRivalry? interference, DiplomaticDemand? signal)
    {
        if (service.Quality == 0 || service.CountryId == other.Id || other.Institutions?.HasState == false) return null;
        var stability = EconomicStability.Score(other);
        if (force == null && stability == null) return null;
        var opening = other.Institutions?.Practice.Axes;
        var transparency = ((opening?.CivilLiberties ?? 50) + (opening?.InternationalOpenness ?? 50)) / 200;
        var quality = Math.Clamp(.12 + .59 * service.Quality / 100 + .18 * transparency +
            (ally ? .11 : 0) + (contact ? .07 : 0), .1, .95);
        var key = RandomEventCalendar.Append(RandomEventCalendar.Append(RandomEventCalendar.Hash(service.CountryId), "/"), other.Id);
        double Draw(DateOnly on, uint field) => RandomEventCalendar.Roll(scenario.EventSeed, on, key, field);
        // Persistent analytic bias and short-lived noise are independent.
        // Revisiting the same case next week should not erase a misjudgement.
        var quarter = new DateOnly(date.Year, 1 + 3 * ((date.Month - 1) / 3), 1);
        double Error(string field) => 1.4 * (Draw(quarter, RandomEventCalendar.Hash(field)) - .5) +
            .6 * (Draw(date, RandomEventCalendar.Append(RandomEventCalendar.Hash("report/"), field)) - .5);
        var interferenceKnown = interference?.Exposed == true;
        var campaign = interference is { HybridMonths: > 0, Exposed: false };
        var detected = signal?.Bluff == true && Draw(quarter, RandomEventCalendar.Hash("scrutiny")) < quality * quality;
        var distortion = (campaign ? .24 : 0) + (signal?.Bluff == true && !detected ? .19 : 0);
        var bias = distortion * (1.18 - quality);
        var uncertainty = 1 - quality;
        var confidence = Math.Clamp(Points(100 * quality + 8 * Error("confidence") - (interferenceKnown ? 8 : 0)), 8, 95);
        var readiness = force == null ? null : (int?)Points(force.Readiness + 43 * uncertainty * Error("readiness") + bias * 65);
        var strength = force?.ActivePersonnel is { } count ?
            RoundPersonnel(count * (1 + uncertainty * .8 * Error("personnel") + bias)) : (int?)null;
        var stabilityEstimate = stability == null ? null : (int?)Points(stability.Value +
            41 * uncertainty * Error("stability") + (campaign ? bias * 36 : 0));
        var assessment = interferenceKnown ? "Interference exposed" : detected ? "Claim disputed" :
            signal != null ? "Official statement" : "Routine";
        return new(other.Id, date, confidence, strength, readiness, stabilityEstimate, assessment);
    }

    private static int RoundPersonnel(double value)
    {
        var step = value switch { >= 100000 => 5000, >= 10000 => 1000, >= 1000 => 100, >= 100 => 10, _ => 1 };
        return (int)Math.Clamp(Math.Round(value / step) * step, 0, int.MaxValue);
    }
}
