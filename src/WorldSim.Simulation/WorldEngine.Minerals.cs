using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class MaterialMarket
{
    internal static MineralDirective? Active(CountryState c, WorldState world, string mineral)
    {
        if (c.MineralPolicy.IsDefaultOrEmpty) return null;
        var policy = c.MineralPolicy.FirstOrDefault(d => d.Mineral == mineral);
        if (policy == null) return null;
        var holder = world.PlayerStates?.Find(c.Id);
        if (holder is { InOffice: true, HasExecutive: true } && holder.Office?.Leader.Mandate == policy.Mandate && policy.Term == c.GovernmentTerm)
            return policy;
        // Already paid projects settle even if the ministry changes before closing.
        return new(mineral, ExplorationUsd: policy.ExplorationUsd, ExpansionUsd: policy.ExpansionUsd);
    }

    internal static ImmutableArray<MineralDirective> AfterClose(CountryState c, WorldState world)
    {
        if (c.MineralPolicy.IsDefaultOrEmpty) return default;
        var rules = c.MineralPolicy.Select(d => Active(c, world, d.Mineral)! with { ExplorationUsd = 0, ExpansionUsd = 0, Takeover = false })
            .Where(d => d.TargetDays != null || d.ExportPercent != 100 || d.Embargo != null || d.EmergencyMandate).ToImmutableArray();
        return rules.IsEmpty ? default : rules;
    }

    private static MineSite Ownership(WorldState world, Scenario scenario, CountryState c, MineSite site, MineralDirective? rule,
        bool autonomous, InvestmentLink? source, double value, Ore ore)
    {
        if (site.Occupied || site.Nationalised) return site;
        var rights = (c.Institutions?.Practice.Axes.Economic.PropertyRights ?? 55) / 100;
        var distress = c.EconomyReport?.Funding?.Stress ?? 0;
        var risk = Math.Max(0, .52 - rights) * Math.Max(0, distress - .25) * .065;
        if (site.Investor != null && (rule?.Takeover == true || autonomous &&
            RandomEventCalendar.Sample(scenario.EventSeed, world.Date, site.Region, "ownership-" + ore.Name) < risk))
            return site with { Investor = null, ForeignShare = 0, Nationalised = true };
        // Earmark up to 4% of settled inward investment across the portfolio, in proportion to annual sales.
        if (source == null || value <= 0 || site.Investor != null && site.Investor != source.Partner) return site;
        var share = Math.Min(.49, site.ForeignShare + .04 * source.NewInvestmentUsd * rights / (value * 3));
        if (share < .00001) return site;
        return site with { Investor = source.Partner, ForeignShare = share };
    }
}

public sealed partial class WorldEngine
{
    private (WorldState World, StateReceipt Receipt) MineralInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        var cmd = order.Cabinet!;
        var index = _countryIndex[c.Id];
        var office = player.Office!;
        if (c.Institutions?.HasState != true || c.Progress?.Minerals.FirstOrDefault(m => m.Mineral == cmd.Key) is not { } ore)
            throw BadInstruction();
        var current = MaterialMarket.Active(c, world, ore.Mineral) ?? new(ore.Mineral);
        var next = current with { Mandate = order.Mandate, Term = c.GovernmentTerm };
        var hasSites = !ore.Sites.IsDefaultOrEmpty && ore.Sites.Any(s => !s.Occupied && s.Geological > 0);
        var political = 1;
        switch (cmd.Mode)
        {
            case "stock" when cmd.Days is >= 0 and <= 365:
                next = next with { TargetDays = cmd.Days };
                break;
            case "quota" when cmd.Amount is >= 0 and <= 100:
                next = next with { ExportPercent = cmd.Amount };
                break;
            case "embargo" when cmd.Partner == null || cmd.Partner != c.Id && _countryIndex.ContainsKey(cmd.Partner):
                next = next with { Embargo = cmd.Partner };
                political = 3;
                break;
            case "emergency" when cmd.Amount is 0 or 1:
                next = next with { EmergencyMandate = cmd.Amount == 1 };
                break;
            case "nationalise" when hasSites && ore.Sites.Any(s => s.Investor != null && !s.Occupied):
                political = 8;
                next = next with { Takeover = true };
                break;
            case "explore" or "expand" when hasSites && cmd.Amount is >= 1 and <= 5:
                var survey = cmd.Mode == "explore";
                if ((survey ? current.ExplorationUsd : current.ExpansionUsd) > 0 ||
                    (survey && !ore.Sites.Any(s => !s.Occupied && !s.Finite && s.Geological > s.Economic))) throw BadInstruction();
                var payment = OutputOf(c) * cmd.Amount / 1000;
                if (payment > FreeCash(c, office) || c.PublicAccounts?.Law.Status == "Shutdown" ||
                    !CabinetConsent(world, player, order.Id, "budget", "Economy", cmd.Amount, payment)) throw BadInstruction();
                c = BookInvestment(c, payment);
                var dollars = payment / world.Currencies[_countryCurrencies[index]].UnitsPerDollar;
                next = survey ? next with { ExplorationUsd = dollars } : next with { ExpansionUsd = dollars };
                break;
            default: throw BadInstruction();
        }
        if (next == current || office.Leader.Capital < political) throw BadInstruction();
        var previous = c.MineralPolicy.IsDefaultOrEmpty ? [] : c.MineralPolicy.Where(r => r.Mineral != ore.Mineral);
        c = c with { MineralPolicy = [.. previous, next] };
        world = world with { Countries = world.Countries.SetItem(index, c), Events = [], Revision = world.Revision + 1 };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - political } };
        plan = Logged(plan, new(world.Date, cmd.Mode, "mineral", "completed", Subject: ore.Mineral));
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, world.Date, "completed", ore.Mineral, order.Mandate));
    }
}
