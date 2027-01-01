using WorldSim.Core;

namespace WorldSim.Simulation;

public static class CommandLaw
{
    public static WarCouncil Inspect(CountryState country, DefenseState force, DateOnly on) =>
        force.Council?.Term == country.GovernmentTerm ? force.Council : GeneralStaff.Establish(country, force, on);

    public static bool DefensiveOnly(CountryState c) =>
        c.Institutions?.Government is { Military: false, Charter.Articles: { } articles } &&
        (articles.DefensiveWarOnly == true || articles.TerritorialDefence);

    public static bool Countersign(CountryState c) => GovernmentMarket.SeparatePresident(c) &&
        c.Institutions?.Government?.Charter?.Articles?.PresidentialCommand != false;

    public static string Commander(CountryState c)
    {
        var g = c.Institutions?.Government;
        if (g?.Military == true) return "military";
        if (Countersign(c)) return "presidency";
        return g?.Charter?.Executive switch
        {
            ExecutiveModel.Royal => "crown",
            ExecutiveModel.Party => "party",
            ExecutiveModel.Council or ExecutiveModel.Directory => "council",
            ExecutiveModel.Parliamentary => "cabinet",
            _ => "executive"
        };
    }

    internal static bool NeedsSignature(CountryState c, OfficialMotion m) => Countersign(c) &&
        (m.Action == "mobilization" && m.Option == "call" || m.Action == "staff" ||
         m.Action == "war" && m.Option != "standDown");

    internal static bool Objects(CountryState c, OfficialMotion m)
    {
        var g = c.Institutions?.Government;
        if (g?.Presidency is not { } p || g.GoverningParty == p.Party) return false;
        var trust = c.Politics?.PartiesDetail?.Trust(p.Party, g.GoverningParty ?? "") ?? 50;
        return trust < 25 && (m.Action == "war" || m.Action == "staff" && m.Option == "loyalist");
    }
}

public sealed partial class WorldEngine
{
    private static WorldState CommandDispute(WorldState world, PlayerState player, OfficialMotion request)
    {
        var c = world.Countries.First(x => x.Id == player.Id);
        if (c.Institutions?.Government is { } government)
        {
            var next = c with
            {
                Institutions = c.Institutions with
                {
                    Government = government with
                    { ArmyLoyalty = Math.Max(0, government.ArmyLoyalty - 2) }
                }
            };
            world = world with { Countries = world.Countries.Replace(c, next) };
        }
        if (world.Security is { } security && security.Defense.FirstOrDefault(d => d.CountryId == c.Id) is { } force)
        {
            var staff = CommandLaw.Inspect(c, force, world.Date);
            staff = (staff with { Tension = Math.Min(100, staff.Tension + 8) })
                .Record(world.Date, "refusal", "commandDispute");
            world = world with { Security = security with { Defense = security.Defense.Replace(force, force with { Council = staff }) } };
        }
        var office = player.Office!;
        return Minute(world, player with
        {
            Office = office with
            {
                Leader = office.Leader with
                { Capital = Math.Max(0, office.Leader.Capital - 4) }
            }
        }, request, "rejected", "commandDispute");
    }

    private static (WorldState World, StateReceipt Receipt) PresidentialDecision(WorldState world, PlayerState player,
        CountryState country, PlayerOrder order)
    {
        var office = player.Office!;
        if (!player.InOffice || !order.Confirm || order.Value != 0 || !Guid.TryParseExact(order.Target, "D", out var id) ||
            order.Option is not ("sign" or "decline" or "delay") ||
            office.Agenda.FirstOrDefault(m => m.Id == id && m.Stage == "signature" && m.Mandate == order.Mandate)
                is not { } pending || pending.Review <= world.Date || !CommandLaw.NeedsSignature(country, pending))
            throw new InvalidOperationException("Tento návrh už nelze spolupodepsat.");
        var stage = order.Option switch { "sign" => "signed", "delay" => "consultation", _ => "rejected" };
        var next = pending with { Stage = stage, Review = LimitDate(world.Date, stage == "signed" ? 1 : 7) };
        var revised = player with
        {
            Office = office with
            {
                Agenda = stage == "rejected"
            ? office.Agenda.Remove(pending) : office.Agenda.Replace(pending, next)
            }
        };
        world = world with { Revision = world.Revision + 1, Events = [] };
        world = stage == "rejected" ? CommandDispute(world, revised, pending) :
            Minute(world, revised, pending, stage, "presidency");
        return (world, new(order.Id, player.Id, order.Action, world.Date, stage, "presidency", order.Mandate));
    }
}
