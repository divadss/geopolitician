namespace WorldSim.Core;

public sealed record EventDefinition(string Id, string Scope, string Period, double BaseProbability,
    int CooldownMonths, int OnsetDelayMonths, string? Name = null, RandomEventRule? Runtime = null);

public sealed record RandomEventRule(string Effect, double Amount, IReadOnlyList<EventCondition>? Conditions = null,
    double? Probability = null);

public sealed record EventCondition(string Metric, double? Below = null, double? AtLeast = null);

public sealed record RandomEventOccurrence(string EventId, string TargetId, DateOnly? DueOn, DateOnly NextEligibleOn);
