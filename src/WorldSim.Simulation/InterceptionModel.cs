using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct InterceptionLayer(string Region, InterceptionSource Source, int TechPower, int Capacity,
    bool Shipborne = false);

internal static class InterceptionModel
{
    public static (AirRaidOutcome Outcome, bool[] Lost) Resolve(string incident, IReadOnlyList<int> targets,
        IEnumerable<InterceptionLayer> layers, Func<InterceptionLayer, int, InterceptionLayer>? supply = null)
    {
        var lost = new bool[targets.Count];
        var engagements = ImmutableArray.CreateBuilder<InterceptionEngagement>();
        var defenseLevel = 0;
        var intercepted = 0;
        var layerNumber = 0;
        foreach (var original in layers)
        {
            if (intercepted == targets.Count) break;
            var layer = supply?.Invoke(original, targets.Count - intercepted) ?? original;
            var results = new Dictionary<int, (int Attempts, int Hits)>();
            var capacity = layer.Capacity;
            for (var index = 0; index < targets.Count && capacity > 0; index++)
            {
                if (lost[index]) continue;
                var target = targets[index];
                var chance = Chance(layer.TechPower, target);
                var key = FormattableString.Invariant($"{incident}/{layer.Region}/{layer.Source}/{layerNumber}/{index}");
                var draw = BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(key))) / 4294967296d;
                var hit = draw < chance;
                lost[index] = hit;
                var result = results.GetValueOrDefault(target);
                results[target] = (result.Attempts + 1, result.Hits + (hit ? 1 : 0));
                if (hit) intercepted++;
                capacity--;
            }
            if (results.Count > 0) defenseLevel = Math.Max(defenseLevel, layer.TechPower);
            foreach (var (target, (attempts, hits)) in results)
                engagements.Add(new(layer.Region, layer.Source, layer.TechPower, target, Chance(layer.TechPower, target), attempts, hits)
                { Shipborne = layer.Shipborne });
            layerNumber++;
        }
        return (new(targets.Count, intercepted, defenseLevel, engagements.ToImmutable()), lost);
    }

    private static double Chance(int defense, int target) => Math.Clamp((40 + (defense - target) * 0.8) / 100, 0.05, 0.95);
}
