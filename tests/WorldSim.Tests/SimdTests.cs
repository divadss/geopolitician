using System.Numerics;
using WorldSim.Core;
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

    [Fact]
    public void BatchMathPreservesBitsWithAliasingCancellationAndTails()
    {
        foreach (var n in Enumerable.Range(0, 130 + Vector<double>.Count).Concat([511, 512, 513, 2049]))
        {
            var a = Enumerable.Range(0, n).Select(i => (i % 5) switch
            {
                0 => 1e16,
                1 => .25,
                2 => -1e16,
                3 => -0d,
                _ => i * .333
            }).ToArray();
            var b = Enumerable.Range(0, n).Select(i => 1 + i / 7d).ToArray();
            var expected = new double[n];
            double dot = 0;
            for (int i = 0; i < n; i++) dot += expected[i] = a[i] * b[i];
            foreach (var useSimd in new[] { false, true })
            {
                using var scope = new NumericBatch.Scope(useSimd);
                Assert.Equal(BitConverter.DoubleToInt64Bits(dot), BitConverter.DoubleToInt64Bits(NumericBatch.OrderedDot(a, b)));
                var weights = a.ToArray();
                var orders = b.ToArray();
                NumericBatch.Product(weights, b, weights);
                EqualBits(expected, weights);
                NumericBatch.ScaleOrders(weights, .31, orders);
                EqualBits(expected.Select((x, i) => b[i] + x * .31).ToArray(), orders);
                NumericBatch.Scale(weights, .7);
                NumericBatch.Divide(weights, 3);
                NumericBatch.Add(weights, b);
                NumericBatch.Subtract(weights, b);
                EqualBits(expected.Select((x, i) => x * .31 * .7 / 3 + b[i] - b[i]).ToArray(), weights);
                NumericBatch.Rank(a, orders);
                EqualBits(expected.Select((x, i) => a[i] / (1 + (b[i] + x * .31) / 250)).ToArray(), orders);
            }
        }
    }

    [Fact]
    public void NestedScalarOverrideFlowsToWorkersAndRestoresCaller()
    {
        var before = NumericBatch.Enabled;
        using (new NumericBatch.Scope(false))
        {
            Parallel.For(0, 8, _ =>
            {
                Assert.False(NumericBatch.Enabled);
                using (new NumericBatch.Scope(true)) Assert.Equal(Vector.IsHardwareAccelerated, NumericBatch.Enabled);
                Assert.False(NumericBatch.Enabled);
            });
        }
        Assert.Equal(before, NumericBatch.Enabled);
    }

    [Fact]
    public void IndividualRecoveryDrawsMatchTheOriginalNumberedKeys()
    {
        var date = new DateOnly(2000, 12, 31);
        foreach (var id in new[] { "local", "2000-12-31-military_casualties_recorded-ALT-A-01-Land", "crew/ž/7" })
        {
            var prefix = RandomEventCalendar.Append(RandomEventCalendar.Hash(id), "/");
            foreach (var channel in new[] { "service-status", "service-disability" })
                foreach (var n in new[] { 0, 1, 9, 10, 99, 100, 999, 1000, 150001, int.MaxValue })
                    Assert.Equal(RandomEventCalendar.Sample(42, date, channel, $"{id}/{n}"),
                        RandomEventCalendar.Roll(42, date, RandomEventCalendar.Hash(channel), RandomEventCalendar.AppendIndex(prefix, n)));
        }
    }

    [Fact]
    public void ContactKeysHashTheOriginalStreamIncludingSeparators()
    {
        const string channel = "campaign/wing/enemy/Transport/";
        const string key = "port/shore/65/1";
        var combined = RandomEventCalendar.Append(RandomEventCalendar.Hash(channel), key);
        var date = new DateOnly(2000, 2, 29);
        Assert.Equal(RandomEventCalendar.Sample(42, date, channel + key, "contact"),
            RandomEventCalendar.Roll(42, date, combined, RandomEventCalendar.Hash("contact")));
    }

    private static void EqualBits(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));
}
