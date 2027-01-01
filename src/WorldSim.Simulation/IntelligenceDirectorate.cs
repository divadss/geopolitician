using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class IntelligenceDirectorate
{
    internal static int Score(double n) => (int)Math.Round(Math.Clamp(n, 0, 100));

    private static readonly IntelligencePolicy DefaultPolicy = new();

    internal static IntelligencePolicy Instructions(CountryState c) =>
        c.Bureau is { Policy: { } p } b && b.Term == c.GovernmentTerm ? p : DefaultPolicy;

    // Shift existing personnel between branches, with no free increase in capacity.
    internal static IntelligencePolicy Allocation(CountryState c, bool war, bool threatened, bool rivalry)
    {
        var guard = (threatened ? 5 : 0) + (c.Institutions?.Government?.Protest >= 35 ? 3 : 0);
        var military = war ? 10 : rivalry ? 3 : 0;
        var counter = (c.Politics?.Power.Corruption >= 50 ? 3 : 0) +
            (c.Bureau?.Cases.Any(f => f.Closed == null && f.Kind is not ("extremism" or "violence" or "abuse")) == true ? 5 : 0);
        return new(Foreign: 35 - guard - counter - military / 2, Counter: 30 + counter - (military + 1) / 2,
            Military: 25 + military, Guard: 10 + guard, Harden: war && counter >= 5);
    }

    internal static ServiceSkills Train(CountryState c, int quality, IntelligencePolicy p, DateOnly on)
    {
        var previous = c.Bureau?.Skills?.Training ?? quality / 2;
        var corruption = c.Politics?.Power.Corruption ?? 40;
        var loyalty = Score(.52 * (c.Institutions?.Government?.SecurityLoyalty ?? 55) +
            .32 * (100 - corruption) + (p.Oversight ? 14 : 6));
        var training = Score(.94 * previous + .06 * quality);
        var baseLevel = (.8 * quality + .2 * training) * (.8 + .002 * loyalty);
        // Hardened sites and protective duties draw on the same limited personnel.
        var defensive = p.Focus == "defence";
        int Branch(int share, int neutral) => quality == 0 || share == 0 ? 0 :
            Score(baseLevel * Math.Sqrt((double)share / neutral));
        var foreign = Score(Branch(p.Foreign, 35) * (defensive ? .75 : 1) * (p.Harden ? .88 : 1));
        var military = Branch(p.Military, 25);
        var collection = .6 * foreign + .4 * military;
        var era = Math.Clamp((on.Year - 1995) / 35d, 0, 1);
        var technical = Math.Clamp((quality - 20) / 65d, 0, 1);
        return new(foreign, Score(Branch(p.Counter, 30) * (defensive ? 1.18 : 1)), military,
            Score(Branch(p.Guard, 10) * (defensive ? 1.12 : 1)),
            Score(collection * (.82 + .003 * training)), Score(collection * (.55 + .3 * era + .15 * technical)),
            Score(collection * technical * (.3 + .7 * era)), quality == 0 ? 0 :
            Score(.66 * quality + .25 * training + .09 * loyalty), loyalty, training);
    }

    internal static int Collection(CountryState c, string subject, int fallback, bool military)
    {
        if (fallback == 0 || c.Bureau?.Skills is not { } s) return fallback;
        var level = military ? s.Military : s.Foreign;
        if (level == 0) return 0;
        var access = c.Bureau.Networks.FirstOrDefault(n => n.Country == subject && n.ClosedUntil == null)?.Reach ?? 0;
        return Score(.56 * level + .22 * s.Human + .18 * s.Signals + .12 * s.Satellite + .13 * access);
    }

    internal static int Affinity(CountryState a, CountryState b)
    {
        if (a.Communities is not { } x || b.Communities is not { } y) return 0;
        return Score(60 * y.Native.Share(x.Native.Leading().Name) +
            40 * y.Nationalities.Share(x.Nationalities.Leading().Name));
    }

    internal static bool Valid(WorldState world, CountryState c, ServiceOrder? order)
    {
        if (order == null) return true;
        if (order.Policy is { } p) return order.Case == null && order.Response == null && p.Valid(c.Id, world.Countries);
        if (order.Case is not { Length: > 0 and <= 160 } id ||
            world.PlayerStates?.Find(c.Id)?.Office is { } office &&
                (office.IntelligenceStaff <= 0 || office.IntelligenceSince == null ||
                c.Bureau?.Cases.Any(f => f.Id == id && (f.On < office.IntelligenceSince || f.On < office.Leader.Since)) == true) ||
            c.Bureau?.Cases.FirstOrDefault(x => x.Id == id && x.Closed <= world.Date && x.Response == null) is not { } file)
            return false;
        return order.Response switch
        {
            "seal" or "publish" => true,
            "expel" or "protest" => file.Finding != null && file.Evidence >= 55 &&
                world.Countries.Any(a => a.Id == file.Finding && a.Institutions?.HasState != false),
            _ => false
        };
    }

    internal static SecurityState Respond(SecurityDefinition? definition, SecurityState security, string home, string other, int penalty)
    {
        var key = BilateralDiplomacy.Key(home, other);
        var links = security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        var old = BilateralDiplomacy.Score(home, other, BilateralDiplomacy.Opening(definition, home, other),
            null, links).Shift(-penalty);
        if (string.CompareOrdinal(home, other) > 0) old = new(old.FromSecond, old.FromFirst);
        return security with
        {
            DiplomaticRelations = links.SetItem(key, old),
            Disputes = [.. security.Disputes.Select(d => (d.SideA == home && d.SideB == other ||
                d.SideA == other && d.SideB == home) ? d with
                {
                    AttitudeA = Math.Max(-100, d.AttitudeA - penalty),
                    AttitudeB = Math.Max(-100, d.AttitudeB - penalty)
                } : d)]
        };
    }

    internal static ForeignNetwork Expel(ForeignNetwork network, DateOnly date) =>
        network with { Reach = 0, Exposure = 0, ClosedUntil = date.AddDays(180) };

    internal static ServiceCase Investigate(ServiceCase item, DateOnly date, int skill, string? suspect, double error,
        double leads = .5)
    {
        if (item.Closed != null || date <= item.On) return item;
        // Evidence must be recoverable. A cold case stays cold across monthly reviews
        // and a defunded service cannot turn the passage of time into proof.
        var evidence = Score(item.Evidence + .20 * skill * (.2 + 1.4 * leads));
        if (evidence < 68 && date.DayNumber - item.On.DayNumber < 150) return item with { Evidence = evidence };
        var finding = evidence < 55 || item.Origin == null ? null : error < .12 * (1 - skill / 100d) ? suspect : item.Origin;
        return item with
        {
            Closed = date,
            Finding = finding,
            Evidence = evidence,
            Domestic = evidence >= 55 && item.Origin == null && item.Kind is "violence" or "extremism" or "abuse"
        };
    }
}
