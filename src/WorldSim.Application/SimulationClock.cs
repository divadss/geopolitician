namespace WorldSim.Application;

public static class SimulationClock
{
    public const long Day = TimeSpan.TicksPerMinute;
    public const int MaximumBatch = 32;

    public static bool IsValidSpeed(int speed) => speed is 1 or 6 or 60 or 420 or 1800 or 5400;

    public static long Accumulate(long remainder, long elapsedTicks, int speed)
    {
        var total = (Int128)remainder + (Int128)elapsedTicks * speed;
        // Bound queued work while retaining the fractional phase of the clock.
        var maxDebt = (Int128)MaximumBatch * Day;
        return (long)(total >= maxDebt ? maxDebt + total % Day : total);
    }
}
