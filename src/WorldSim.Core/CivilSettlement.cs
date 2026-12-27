namespace WorldSim.Core;

// The same gate drives the transition, the public explanation and the
// country-month ledger. It describes current access, never a future result.
public enum ProvisionalStage
{
    Waiting, Protests, Insecure, Capacity, Strike, Negotiating, PublicVote, NoDelegates, Draft
}

public static class CivilSettlement
{
    public const int AccessMonths = 6;
    public const int Capacity = 25;

    public static ProvisionalStage Stage(CountryState country, RegimeState government)
    {
        if (government.Cooldown > 0 || government.EmergencyMonths < 6) return ProvisionalStage.Waiting;
        if (government.CalmMonths < 4 && government.NegotiationMonths < AccessMonths)
            return government.Protest >= 50 ? ProvisionalStage.Protests : ProvisionalStage.Insecure;
        if (government.RivalControl >= 65 || (country.Society?.Administration ?? 50) < Capacity ||
            country.Politics == null || !country.Politics.Regions.Any(r => r.Eligible > 0))
            return ProvisionalStage.Capacity;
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
