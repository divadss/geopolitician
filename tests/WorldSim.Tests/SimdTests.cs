using System.Numerics;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class SimdTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeliveriesPreserveRoundingAndHandlePartialVectors(bool withSea)
    {
        for (var n = 0; n <= 3 * Vector<double>.Count + 1; n++)
        {
            var initial = Enumerable.Range(0, n).Select(i => i % 2 == 0 ? 1e16 : i / 3d).ToArray();
            var inland = Enumerable.Range(0, n).Select(i => i % 2 == 0 ? 1d : i * .12).ToArray();
            var sea = withSea ? Enumerable.Repeat(1d, n).ToArray() : null;
            var expected = initial.Select((value, i) => value + (inland[i] + (sea?[i] ?? 0))).ToArray();
            foreach (var simd in new[] { false, true })
            {
                var flows = (double[])initial.Clone();
                FoodMarket.AddDeliveries(flows, inland, sea, simd);
                EqualBits(expected, flows);
            }
        }
    }

    [Fact]
    public void PollsPreserveReductionOrderAndHandleZeroTotalsAndShortLists()
    {
        for (var n = 0; n <= 3 * Vector<double>.Count + 1; n++)
        {
            var weights = Enumerable.Range(0, n).Select(i => i == 0 ? 1e16 : i * .71).ToArray();
            foreach (var input in new[] { weights, new double[n] })
            {
                var total = input.Sum();
                var expected = input.Select(value => total > 0 ? value * 100 / total : 100d / n).ToArray();
                foreach (var simd in new[] { false, true })
                {
                    var shares = (double[])input.Clone();
                    PoliticalMonth.Normalize(shares, simd);
                    EqualBits(expected, shares);
                }
            }
        }
    }

    private static void EqualBits(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));
}
