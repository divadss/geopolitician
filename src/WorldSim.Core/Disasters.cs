using System.Collections.Immutable;

namespace WorldSim.Core;

// Plans are part of the save, never a public forecast. Every arrival uses the
// owner, population and institutions on the day it actually occurs.
public sealed record HazardWave(string Incident, DateOnly Date, string Region, string Kind, double Strength);
public sealed record DisasterBook(ImmutableArray<HazardWave> Pending, ImmutableArray<DisasterImpact> History);
public sealed record DisasterImpact(string Incident, DateOnly Date, string Country, string Region, string Kind,
    double Strength, long Deaths, long Injured, long Evacuated, long Homeless, double Damage, double AssetsUsd,
    double Response, double WaterLoss, bool Emergency, bool IndustrialAccident, int Rescuers);

// New damage and fatalities settle once. Temporary disruption can outlast the event.
public sealed record HazardLoss(string Cause, DateOnly Until, double Damage, long Deaths, long Homeless,
    double Power, double Communications, double Road, double Rail, double Port, double Airport, double Harvest,
    double Care, double Water, double Disease, double Production, double FoodLost, bool Fire);
