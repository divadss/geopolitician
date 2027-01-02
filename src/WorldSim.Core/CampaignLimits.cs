namespace WorldSim.Core;

// Zero disables a ceiling. Economic cost is cumulative, measured against
// twelve months of output at entry. The standing order never signs a treaty.
public sealed record CampaignLimits(string Scope, int Military, int Civilian, int OutputPercent, string Response)
{
    public CampaignDirective? Directive { get; init; }

    public bool Valid() => Directive?.Valid() != false && Scope is "objective" or "regional" or "general" &&
        Response is "contain" or "defend" or "recover" or "talks" && Military is >= 0 and <= 100000000 &&
        Civilian is >= 0 and <= 100000000 && OutputPercent is >= 0 and <= 100;

    public bool Reached(WarMandate member) =>
        Military > 0 && (member.Briefing?.Reported ?? member.Killed) >= Military ||
        Civilian > 0 && member.CivilDeaths >= Civilian ||
        OutputPercent > 0 && member.Entry.Output > 0 && member.CostUsd >= .12 * OutputPercent * member.Entry.Output;
}

public sealed record StaffReport(DateOnly On, DateOnly ConfirmedOn, long Reported, long Confirmed, long Pending,
    int ContactDays, int Shortages, int Overloaded, int Retreats, int Blackouts, int Advances,
    double PeakCommitment, string? Assessment);
