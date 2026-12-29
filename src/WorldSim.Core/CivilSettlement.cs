using System.Text.Json.Serialization;

namespace WorldSim.Core;

// A mandate adopted before play can outlive the scenario opening. The end
// of the agreed period is a negotiating deadline, never a transfer of power.
public sealed record ProvisionalTerm(DateOnly From, int Months, bool Flexible = false)
{
    [JsonIgnore]
    public DateOnly Review => From.AddMonths(Months);

    public bool ValidOn(DateOnly start) => From != default && From.Day == 1 && From <= start &&
        Months > 0 && Months <= (9999 - From.Year) * 12 + 12 - From.Month && Review > start;

    internal int Remaining(DateOnly on) => Months - ((on.Year - From.Year) * 12 + on.Month - From.Month);
}

// The same gate drives the transition, the public explanation and the
// country-month ledger. It describes current access, never a future result.
public enum ProvisionalStage
{
    Waiting, Protests, Insecure, Capacity, Strike, Negotiating, PublicVote, NoDelegates, Draft, Mandate
}

internal enum CivilBarrier { Territory, Administration, Electorate }

public static class CivilSettlement
{
    public const int AccessMonths = 6;
    public const int Capacity = 25;

    private const int FinalMonths = 6;

    // The usual proposal rate gives five months of talks on average.
    // In the last six months the parties can compress that to four.
    // Missing the deadline never removes the ordinary safeguards.
    internal static double ProposalChance(RegimeState government, double usual)
    {
        if (government.Authority != RegimeState.Interim ||
            government.TransitionTerm?.Remaining(government.Reviewed) is not (> 0 and <= FinalMonths))
            return usual;
        return Math.Min(1, usual * 1.25);
    }

    // Resolve the binding condition in a stable order so that a month
    // with more than one problem is not counted twice in the audit.
    internal static CivilBarrier? Barrier(CountryState country, RegimeState government)
    {
        if (government.RivalControl >= 65) return CivilBarrier.Territory;
        if ((country.Society?.Administration ?? 50) < Capacity &&
            government.Polling?.Supports(country, government) != true) return CivilBarrier.Administration;
        if (country.Politics == null || !country.Politics.Regions.Any(r => r.Eligible > 0))
            return CivilBarrier.Electorate;
        return null;
    }

    public static ProvisionalStage Stage(CountryState country, RegimeState government)
    {
        if (government.Cooldown > 0 || government.EmergencyMonths < 6) return ProvisionalStage.Waiting;
        if (government.Authority == RegimeState.Interim &&
            government.TransitionTerm is { Flexible: false } term && term.Remaining(government.Reviewed) > FinalMonths)
            return ProvisionalStage.Mandate;
        if (government.CalmMonths < 4 && government.NegotiationMonths < AccessMonths)
            return government.Protest >= 50 ? ProvisionalStage.Protests : ProvisionalStage.Insecure;
        if (Barrier(country, government) != null) return ProvisionalStage.Capacity;
        if (government.StrikeMonths > 0) return ProvisionalStage.Strike;
        if (government.CalmMonths < 4) return ProvisionalStage.Negotiating;
        return country.Assembly switch
        {
            null => ProvisionalStage.NoDelegates,
            { Constituent: true } => ProvisionalStage.Draft,
            _ => ProvisionalStage.PublicVote
        };
    }
}
