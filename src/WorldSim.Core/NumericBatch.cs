using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace WorldSim.Core;

// Per execution context so parallel planners inherit the engine's choice.
// Only independent lanes are batched. Reductions and tie breaking stay ordered.
internal static class NumericBatch
{
    internal static readonly bool Automatic = Vector.IsHardwareAccelerated &&
        Environment.GetEnvironmentVariable("WORLDSIM_SCALAR") != "1";
    private static readonly AsyncLocal<bool?> Preference = new();
    internal static bool Enabled => Preference.Value ?? Automatic;

    internal readonly struct Scope : IDisposable
    {
        private readonly bool? previous;
        public Scope(bool enabled)
        {
            previous = Preference.Value;
            if (enabled != Enabled) Preference.Value = enabled && Vector.IsHardwareAccelerated;
        }
        public void Dispose()
        {
            if (Preference.Value != previous) Preference.Value = previous;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void ScaleOrders(Span<double> row, double scale, Span<double> requested)
    {
        // A single pass avoids streaming every row through memory twice.
        int i = 0;
        if (row.Length >= Vector<double>.Count && Enabled)
            for (; i <= row.Length - Vector<double>.Count; i += Vector<double>.Count)
            {
                var weights = new Vector<double>(row[i..]) * scale;
                weights.CopyTo(row[i..]);
                (new Vector<double>(requested[i..]) + weights).CopyTo(requested[i..]);
            }
        for (; i < row.Length; i++) requested[i] += row[i] *= scale;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static double OrderedDot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // Summing a buffer of vector products took longer than this ordered reduction.
        double sum = 0;
        for (int i = 0; i < x.Length; i++) sum += x[i] * y[i];
        return sum;
    }

    // Short country and unit rows are common. Keep them on directly compiled
    // vector loops even when the generic tensor operators are still warming up.
    private const int TensorThreshold = 512;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Product(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output)
    {
        int i = 0;
        if (x.Length >= Vector<double>.Count && Enabled)
        {
            if (x.Length >= TensorThreshold)
            {
                TensorPrimitives.Multiply<double>(x, y, output);
                return;
            }
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
                (new Vector<double>(x[i..]) * new Vector<double>(y[i..])).CopyTo(output[i..]);
        }
        for (; i < x.Length; i++) output[i] = x[i] * y[i];
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Shortfall(Span<double> x, double factor)
    {
        int i = 0;
        if (Enabled)
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
                ((Vector<double>.One - new Vector<double>(x[i..])) * factor).CopyTo(x[i..]);
        for (; i < x.Length; i++) x[i] = (1 - x[i]) * factor;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Scale(Span<double> x, double factor)
    {
        int i = 0;
        if (x.Length >= Vector<double>.Count && Enabled)
        {
            if (x.Length >= TensorThreshold)
            {
                TensorPrimitives.Multiply<double>(x, factor, x);
                return;
            }
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
                (new Vector<double>(x[i..]) * factor).CopyTo(x[i..]);
        }
        for (; i < x.Length; i++) x[i] *= factor;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Divide(Span<double> x, double divisor)
    {
        int i = 0;
        if (x.Length >= Vector<double>.Count && Enabled)
        {
            if (x.Length >= TensorThreshold)
            {
                TensorPrimitives.Divide<double>(x, divisor, x);
                return;
            }
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
                (new Vector<double>(x[i..]) / divisor).CopyTo(x[i..]);
        }
        for (; i < x.Length; i++) x[i] /= divisor;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void LiftCapacity(Span<double> supply, ReadOnlySpan<double> reserved, ReadOnlySpan<double> handling)
    {
        int i = 0;
        if (Enabled && supply.Length >= Vector<double>.Count)
        {
            var quarter = new Vector<double>(.25);
            for (; i <= supply.Length - Vector<double>.Count; i += Vector<double>.Count)
            {
                var share = quarter * new Vector<double>(supply[i..]) - new Vector<double>(reserved[i..]);
                var capacity = Vector.Max(Vector<double>.Zero, share) * new Vector<double>(handling[i..]);
                Vector.Floor(capacity).CopyTo(supply[i..]);
            }
        }
        for (; i < supply.Length; i++)
            supply[i] = Math.Floor(Math.Max(0, .25 * supply[i] - reserved[i]) * handling[i]);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Rank(ReadOnlySpan<double> people, Span<double> distances)
    {
        int i = 0;
        if (Enabled)
            for (; i <= distances.Length - Vector<double>.Count; i += Vector<double>.Count)
            {
                var factor = Vector<double>.One + new Vector<double>(distances[i..]) / 250;
                (new Vector<double>(people[i..]) / factor).CopyTo(distances[i..]);
            }
        for (; i < distances.Length; i++) distances[i] = people[i] / (1 + distances[i] / 250);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Add(Span<double> x, ReadOnlySpan<double> y)
    {
        int i = 0;
        if (x.Length >= Vector<double>.Count && Enabled)
        {
            if (x.Length >= TensorThreshold)
            {
                TensorPrimitives.Add<double>(x, y, x);
                return;
            }
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
                (new Vector<double>(x[i..]) + new Vector<double>(y[i..])).CopyTo(x[i..]);
        }
        for (; i < x.Length; i++) x[i] += y[i];
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Subtract(Span<double> x, ReadOnlySpan<double> y)
    {
        int i = 0;
        if (x.Length >= Vector<double>.Count && Enabled)
        {
            if (x.Length >= TensorThreshold)
            {
                TensorPrimitives.Subtract<double>(x, y, x);
                return;
            }
            for (; i <= x.Length - Vector<double>.Count; i += Vector<double>.Count)
                (new Vector<double>(x[i..]) - new Vector<double>(y[i..])).CopyTo(x[i..]);
        }
        for (; i < x.Length; i++) x[i] -= y[i];
    }
}
