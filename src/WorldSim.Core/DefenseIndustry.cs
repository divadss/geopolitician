using System.Collections.Immutable;

namespace WorldSim.Core;

// Monthly estimates at current exchange rates in millions of USD. Firm employment
// is a subset of industrial employment. Capacity is a monthly sales ceiling.
public sealed record DefenseFirm(string Id, string RegionId, bool Public, double Capacity, int Jobs,
    double Revenue, double Costs, double Equity, int LossMonths, double Cancelled, string? Change);

public sealed record IndustryDeal(string Seller, string Buyer, double Value, int Months);
public sealed record IndustryPartnership(string First, string Second, DateOnly Since, double FirstShare, double SecondShare);
public sealed record IndustryRestriction(string Seller, string Buyer, string Reason);
public sealed record DefenseIndustryMonth(DateOnly Month, double Budget, double Domestic, double Imports, double Exports,
    double OtherInvestment, double CostIndex, ImmutableArray<DefenseFirm> Firms, ImmutableArray<IndustryDeal> Deals,
    ImmutableArray<IndustryRestriction> Restrictions, IndustryPartnership? Program, DefenseReview Review);

public sealed record DefenseReview(double CabinetPreference, double PublicSupport, double BusinessPressure,
    double UnionPressure, double SchoolGap, double HealthGap, double InfrastructureGap, double ServiceCut,
    double ProjectCut, DefenseVote? Vote);
public sealed record DefenseVote(string Authority, int Yes, int Total, int? UpperYes, int? UpperTotal,
    double Requested, double Approved, string Reason);
