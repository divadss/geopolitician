using WorldSim.Core;

namespace WorldSim.Application;

public interface IRunStore
{
    RunState? Load(string scenarioId);
    RunState? Checkpoint(Guid branchId, DateOnly checkpointDate);
    IReadOnlyList<DateOnly> CheckpointDates(Guid branchId);
    IReadOnlyList<WorldEvent> ReadEvents(Guid branchId, DateOnly through, int limit);
    WorldEvent? ReadEvent(Guid branchId, string eventId);
    (WorldCommand Command, CommandResult Result)? ReadCommand(Guid branchId, Guid commandId);
    void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
        WorldCommand? command = null);
}
