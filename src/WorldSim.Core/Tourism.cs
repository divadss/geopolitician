using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TourismDestination(string RegionId, int Beds, double OvernightSpendUsd, double DaySpendUsd,
    double VisitorServiceShare, ImmutableArray<double> SeasonWeights);

public sealed record PassengerLink(string FromRegionId, string ToRegionId, string Mode,
    int MonthlyCapacity, double AnnualOvernightDemand, double AnnualDayDemand, int NightsPerStay);

public sealed record PassengerRestriction(string FromRegionId, string ToRegionId, DateOnly Month, double LostShare);

public sealed record TourismDefinition(ImmutableArray<TourismDestination> Destinations,
    ImmutableArray<PassengerLink> Links, PassengerRestriction? Restriction);

public sealed record VisitorFlow(string FromRegionId, string ToRegionId, string Mode, bool CrossBorder,
    int PassengerCapacity, double RequestedTrips, long OvernightTrips, long DayTrips, long BedNights,
    double SpendingUsd, double DestinationTaxUsd);

public sealed record TourismState(ImmutableArray<VisitorFlow> Flows);

public sealed record TourismAccounts(long OvernightTrips, long DayTrips, long BedNights, long AvailableBedNights,
    double VisitorValueAdded, double VisitorTaxes, double TravelSpending, double ForeignReceipts, double ForeignSpending,
    string? CauseId)
{
    public double? Occupancy => AvailableBedNights > 0 ? (double)BedNights / AvailableBedNights : null;
}
