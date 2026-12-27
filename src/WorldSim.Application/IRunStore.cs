using WorldSim.Core;

namespace WorldSim.Application;

public readonly record struct LoadedRun(RunState? State, Guid? DiscardedBranch);

public interface IRunStore
{
    LoadedRun Load(string scenarioId, int saveGeneration);
    RunState? Checkpoint(Guid branchId, DateOnly checkpointDate);
    IReadOnlyList<DateOnly> CheckpointDates(Guid branchId);
    IReadOnlyList<WorldEvent> ReadEvents(Guid branchId, DateOnly through, int limit, DateOnly? since = null, long maxRevision = long.MaxValue);
    // A changed visible set of events on this day must change its version.
    // Stores without a cheaper stamp can always use the requested revision.
    long EventDayVersion(Guid branchId, DateOnly day, long maxRevision) => maxRevision;
    IReadOnlyList<WorldEvent> ReadCountryEvents(Guid branchId, DateOnly first, DateOnly through,
        long revision, IReadOnlyCollection<string> members) =>
        ReadEvents(branchId, through, int.MaxValue, first, revision).Where(e => members.Contains(e.CountryId) ||
            e.PartnerCountryId != null && members.Contains(e.PartnerCountryId)).ToArray();
    IReadOnlyList<CountryObservation> Observations(Guid branchId, string country, DateOnly through, bool fullHistory = false);
    IReadOnlyList<CountryObservation> PublishedBetween(Guid branchId, DateOnly first, DateOnly through);
    WorldEvent? ReadEvent(Guid branchId, string eventId, long maxRevision = long.MaxValue);
    IReadOnlyList<BattleDay> ReadBattleHistory(Guid branchId, string battleId, DateOnly through, int limit);
    IReadOnlyList<BattleTimelineEntry> ReadBattleTimeline(Guid branchId, string battleId, DateOnly through, int limit);
    IReadOnlyDictionary<string, BattleOverview> ReadBattleOverviews(Guid branchId, IReadOnlyCollection<string> battles,
        DateOnly through);
    (WorldCommand Command, CommandResult Result)? ReadCommand(Guid branchId, Guid commandId);
    void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
        WorldCommand? command = null, Guid? discardedBranch = null, IReadOnlyList<BattleDay>? battleDays = null,
        IReadOnlyList<CountryObservation>? observations = null, IReadOnlyList<long>? eventRevisions = null);
}
