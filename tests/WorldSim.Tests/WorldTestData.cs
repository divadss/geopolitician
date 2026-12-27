using WorldSim.Core;
using WorldSim.Data;

namespace WorldSim.Tests;

internal static class WorldTestData
{
    // Share only the read-only input catalog. Each test builds its own engine
    // and state, and uses a record copy for any changes to the scenario.
    internal static Scenario Opening { get; } =
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
}
