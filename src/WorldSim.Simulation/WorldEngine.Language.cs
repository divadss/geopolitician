using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record LanguageServiceReview(DateOnly On, string Status, double Reception);

public sealed partial class WorldEngine
{
    internal static double ServiceDemand(string region, RegionalMovement? movement)
    {
        // Overlapping groups are not additive. A language share on its own
        // does not imply opposition, political allegiance or a territorial claim.
        var share = movement?.LocalLanguage ?? 0;
        foreach (var link in HistoricalInterest.World2000)
            if (link.Region == region) share = Math.Max(share, link.Language);
        share = Math.Clamp(share, 0, 1);
        return 4 * share * (1 - share);
    }

    // Only the reported administration budget can deliver a language
    // undertaking. No fresh spending, residents or beneficiaries are created.
    public static LanguageServiceReview? LanguageServices(PlayerState player, CountryState country)
    {
        if (player.Charter.Languages == "retain" || player.LanguageDemand <= 0 ||
            country.PublicAccounts is not { Months: [.., var last] } accounts || last.Last < player.Effective)
            return null;
        var need = player.LanguageDemand;
        if (player.Charter.Languages == "single")
        {
            // In practice devolved offices can still offer local assistance.
            var discretion = Math.Clamp((country.Institutions?.Practice.Axes.Decentralization ?? 0) / 100, 0, 1);
            return new(last.Last, "single", -2 * need * (1 - discretion));
        }
        var provision = accounts.Law.Original.Amount(BudgetChapter.Administration) / 12;
        var paid = Math.Max(0, AdministrationPaid(country) - (player.Office?.IntelligenceSpending ?? 0));
        var coverage = provision > 0 && accounts.Law.Status != "Shutdown" ? Math.Min(1, paid / provision) : 0;
        var status = coverage <= 0 ? "unfunded" : coverage < .9 ? "partial" : "funded";
        // This is a bounded component of the monthly public reaction, never
        // a cumulative increase to public support or a guaranteed vote.
        return new(last.Last, status, need * (4 * coverage - 2));
    }
}
