using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ProductionCapacity
{
    // Equipment is complementary to factory hours. Training matters more
    // for services. Use only operating capital, never work in progress.
    internal static double HourlyFactor(bool industry, double capitalRatio, double hoursRatio, double educationChange)
    {
        if (hoursRatio <= 0) return 1;
        var depth = Math.Clamp(Math.Log(Math.Max(.1, capitalRatio / hoursRatio)), -.8, .8);
        var skills = Math.Clamp(educationChange, -.3, .3);
        return 1 + (industry ? .075 * depth + .08 * skills : .025 * depth + .18 * skills);
    }

    // Replacement and repairs keep the existing plant operational. Expansion
    // requires one more close for services and three for installed machinery.
    // These are real quantities. Nominal investment is paid only on delivery.
    internal static (double Installed, CapitalPipeline? Pending, double Value) Install(CapitalPipeline? prior,
        double goods, double services, double replacement, double repairs, GoodsPrices prices)
    {
        var delivered = goods + services;
        var immediate = Math.Min(delivered, replacement + repairs);
        var expansion = delivered - immediate;
        var machinery = delivered > 0 ? expansion * (goods / delivered) : 0;
        var pending = new CapitalPipeline(prior?.InTwoMonths ?? 0, prior?.InThreeMonths ?? 0, machinery, expansion - machinery);
        var readyGoods = goods - machinery + (prior?.EquipmentDue ?? 0);
        var readyServices = services - pending.ServicesDue + (prior?.ServicesDue ?? 0);
        return (readyGoods + readyServices, pending.Total > 0 ? pending : null,
            readyGoods * prices.Industry + readyServices * prices.Services);
    }
}
