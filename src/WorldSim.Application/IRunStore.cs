using WorldSim.Core;

namespace WorldSim.Application;

public readonly record struct LoadedRun(RunState? State, Guid? DiscardedBranch);

public interface IRunStore
{
    LoadedRun Load(string scenarioId, int saveGeneration);
    RunState? Checkpoint(Guid branchId, DateOnly checkpointDate);
    IReadOnlyList<DateOnly> CheckpointDates(Guid branchId);
    IReadOnlyList<WorldEvent> ReadEvents(Guid branchId, DateOnly through, int limit);
    WorldEvent? ReadEvent(Guid branchId, string eventId);
    (WorldCommand Command, CommandResult Result)? ReadCommand(Guid branchId, Guid commandId);
    void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
        WorldCommand? command = null, Guid? discardedBranch = null);
}
