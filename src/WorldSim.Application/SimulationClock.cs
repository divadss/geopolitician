namespace WorldSim.Application;

public static class SimulationClock
{
    public const long Day = TimeSpan.TicksPerMinute;
    // Reserved speed identifier. Positive values keep their old days/minute meaning.
    public const int Quarter = -4;
    public const int MaximumBatch = 32;

    public static bool IsValidSpeed(int speed) => speed is Quarter or 1 or 6 or 60 or 420 or 1800 or 5400;

    public static long Accumulate(long remainder, long elapsedTicks, int speed, long sinceTicks = 0)
    {
        // Subtract absolute phases to avoid rounding away fractions on short timer ticks.
        var increment = speed == Quarter
            ? ((Int128)sinceTicks + elapsedTicks) * 365 / 5760 - (Int128)sinceTicks * 365 / 5760
            : (Int128)elapsedTicks * speed;
        var total = (Int128)remainder + increment;
        // Bound queued work while retaining the fractional phase of the clock.
        var maxDebt = (Int128)MaximumBatch * Day;
        return (long)(total >= maxDebt ? maxDebt + total % Day : total);
    }
}
