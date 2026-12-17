using System.Collections.Immutable;

namespace WorldSim.Core;

// Plans contain only adopted policy and recorded outcomes, never projected values.
public sealed record NationalCourse(string Priority, string Secondary, DateOnly Adopted, double StartingGap,
    int Reviews, double Improvement, MandateRecord? Mandate, ImmutableArray<PartyRecord> TrackRecord,
    double ReformCost, double ImportStress, double Flight, double Exposure, double Rebuilding,
    ImmutableArray<SectorCycle> Sectors, CrisisSequence? Sequence, MonthlyChanges? Changes);

public sealed record MandateRecord(string Party, int Term, DateOnly Started, double InitialTax,
    double TaxChange, double InitialTransfers, double WelfareChange, double Delivery, int Reviews);
public sealed record PartyRecord(string Party, int Kept, int Missed, double Confidence);
public sealed record SectorCycle(string Sector, double Advantage, double Orders, double Expansion);
public sealed record CrisisSequence(string Trigger, int Stage, int Months, string EventId);
public sealed record MonthlyChanges(double Output, double Employment, double Productivity, long Population,
    long Births, long Deaths, long NetMigration, long OtherPopulation, double ExportsUsd, double ImportsUsd, double ReservesUsd, double Approval);

public sealed record CampaignStores(double Opening, double Produced, double Used, double Closing,
    double Availability, double Conversion, double Administration, double Resistance, double AdministrationSpending = 0);
public sealed record CampaignAim(string Goal, string? Region, double Fulfilment, double Acceptance);
public sealed record CampaignTerms(CampaignAim SideA, CampaignAim SideB, bool Observers, string? Payer,
    double ReparationsUsd);
