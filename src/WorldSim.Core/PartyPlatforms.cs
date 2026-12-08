namespace WorldSim.Core;

public readonly record struct PartyPlatform(double EconomicFreedom, double SocialProgress)
{
    public static PartyPlatform ForFamily(int? family) => family switch
    {
        10 => new(54, 80),
        20 => new(32, 54),
        30 => new(56, 68),
        40 => new(75, 69),
        50 => new(65, 44),
        60 => new(77, 42),
        70 => new(60, 33),
        _ => new(60, 50),
    };

    public double DistanceFrom(PartyPlatform other) =>
        Math.Abs(EconomicFreedom - other.EconomicFreedom) + Math.Abs(SocialProgress - other.SocialProgress);
}
