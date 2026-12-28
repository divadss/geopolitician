using WorldSim.Core;

namespace WorldSim.Server;

// Calendar-year R&D is comparable across different fiscal years. Expose
// settled ratios, never unpublished levels from FinancedResults.
internal sealed record ResearchView(DateOnly Through, int Months, double? OutputShare,
    double? GovernmentShare, double? UnpaidShare, ResearchYear? Review)
{
    internal static ResearchView? Describe(NationalTechnology state, DateOnly on)
    {
        if (state.Research is not { } book || book.Through.AddMonths(1) > on) return null;
        var measured = book.Months > 0 && state.ResearchOutput > 0;
        var published = book.Review?.Year < on.Year ? book.Review : null;
        return new(book.Through, book.Months, measured ? state.FundedResearch / state.ResearchOutput : null,
            measured && book.ReportedMonths == book.Months ? book.PublicResearch / state.ResearchOutput : null,
            book.UnpaidShare > 0 ? book.UnpaidShare : null, published);
    }
}
