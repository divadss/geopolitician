using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.WarProduction;

namespace WorldSim.Simulation;

internal static class CampaignCapacityModel
{
    internal static HeavyRounds Requirements(EquipmentEstimate? stock)
    {
        var mix = stock?.Ground;
        var rocket = mix?.Rocket ?? 0;
        return new((stock?.Tanks ?? 0) * .18 + (mix?.Fighting ?? 0) * .04,
            Math.Max(0, (stock?.Artillery ?? 0) - rocket) * .63, rocket * 1.3);
    }

    internal static HeavyRounds Reconcile(HeavyRounds stored, HeavyRounds plan, double opening)
    {
        if (stored.Total > opening) return stored.Scale(opening / stored.Total);
        if (stored.Total == opening) return stored;
        var mix = plan.Total > 0 ? plan.Scale(1 / plan.Total) : new HeavyRounds(0, 1, 0);
        return stored.Add(mix.Scale(opening - stored.Total));
    }

    // Reconcile legacy saves and proportional aid withdrawals without converting
    // leftover shells of one type into a different type on a shortage day.
    internal static CampaignCapacity Issue(CampaignCapacity previous, HeavyRounds plan, double opening,
        double production, double target, HeavyRounds requested, HeavyRounds held = default)
    {
        var mix = plan.Total > 0 ? plan.Scale(1 / plan.Total) : new HeavyRounds(0, 1, 0);
        HeavyRounds Split(double tons) => mix.Scale(tons);
        var stored = Reconcile(previous.Magazine, plan, opening);
        var available = stored.Add(Split(production));
        var fired = requested.Limit(available.Add(held.Limit(available).Scale(-1)));
        var remaining = stored.Add(fired.Limit(stored).Scale(-1));
        var after = available.Add(fired.Scale(-1));
        var balance = after.Limit(Split(target));
        // A legacy balance above today's allocation does not disappear.
        balance = new(Math.Max(balance.Tank, remaining.Tank), Math.Max(balance.Tube, remaining.Tube),
            Math.Max(balance.Rocket, remaining.Rocket));
        var replenished = balance.Add(fired).Add(stored.Scale(-1));
        static double Ratio(double used, double demand, double left, double max) =>
            demand > 0 ? Unit(used / demand) : max > 0 ? Unit(15 * left / max) : 1;
        var limit = Split(target);
        return previous with
        {
            Magazine = balance,
            Expended = fired,
            Produced = new(Math.Max(0, replenished.Tank), Math.Max(0, replenished.Tube), Math.Max(0, replenished.Rocket)),
            Coverage = new(Ratio(fired.Tank, requested.Tank, balance.Tank, limit.Tank),
                Ratio(fired.Tube, requested.Tube, balance.Tube, limit.Tube),
                Ratio(fired.Rocket, requested.Rocket, balance.Rocket, limit.Rocket))
        };
    }

    internal static WarReadiness Close(DefenseState force, WarReadiness book, double pressure, long deaths,
        double failures, double deployed, double engaged, double dissent)
    {
        var old = book.Capacity ?? new();
        var people = Math.Max(1d, force.ActivePersonnel ?? 0);
        var shock = Unit(deaths / people);
        var mobilisation = Unit(force.MobilizedPersonnel / people);
        var instructors = Unit((.5 * book.Officers + .5 * old.Specialists) /
            Math.Max(.05, 2 * mobilisation + book.InTraining / people));
        var staff = Unit(old.Specialists + (1 - old.Specialists) * book.Training / 540 -
            shock * (1.3 + .7 * mobilisation) - .0003 * Unit(failures));
        var skill = Unit(.34 * staff + .24 * book.Officers + .22 * book.Training + .2 * CampaignCommand.StandingQuality(force));
        double Train(double before, double goal) => Unit(before + (goal - before) / (before > goal ? 35 : 180));
        var scar = Unit(old.LabourScar * .9987 + shock * 2 + mobilisation * pressure / 1350);
        var charter = Unit(pressure * 1.8 + book.TransportLoad * .5) * (1 - .5 * (force.Approaches?.Interdiction ?? 0)) /
            (1 + book.MerchantTonsLost / Math.Max(10000, 2 * people));
        var orders = old.Orders.Where(x => x.Due > book.On).ToImmutableArray().ToBuilder();
        double Line(EquipmentCategory category, double rate, int days)
        {
            var arrived = old.Orders.Where(x => x.Category == category && x.Due <= book.On).Sum(x => x.Units);
            if (force.Armaments != null) return arrived;
            var row = force.FieldInventory?.FirstOrDefault(x => x.Category == category);
            if (row == null || rate <= 0) return arrived;
            var need = row.Destroyed + row.Abandoned - row.Replaced - row.ReplacementCredit - arrived -
                orders.Where(x => x.Category == category).Sum(x => x.Units);
            var units = Math.Min(need, rate * staff * book.Compatibility);
            if (units <= 0) return arrived;
            // Group a week's orders into one batch, never before the minimum build time.
            var due = book.On.AddDays(days + (int)(days * (1 - book.Compatibility)));
            due = due.AddDays((7 - (int)due.DayOfWeek) % 7);
            var batch = orders.FirstOrDefault(x => x.Category == category && x.Due == due);
            if (batch == null) orders.Add(new(category, due, units));
            else orders[orders.IndexOf(batch)] = batch with { Units = batch.Units + units };
            return arrived;
        }
        return book with
        {
            TankOutput = Line(EquipmentCategory.Tanks, book.TankOutput, 150),
            ArmourOutput = Line(EquipmentCategory.ArmoredVehicles, book.ArmourOutput, 60),
            GunOutput = Line(EquipmentCategory.Artillery, book.GunOutput, 90),
            SkilledLabour = Unit(book.SkilledLabour * (1 - .32 * scar)),
            Capacity = old with
            {
                Orders = orders.ToImmutable(),
                Deployed = (int)Math.Min(people, deployed),
                Engaged = (int)Math.Min(people, Math.Min(engaged, deployed)),
                Specialists = staff,
                GroundTraining = Train(old.GroundTraining, skill * (1 - .3 * mobilisation) * (.72 + .28 * instructors)),
                AirTraining = Train(old.AirTraining, skill * (.45 + .55 * book.Pilots)),
                FleetTraining = Train(old.FleetTraining, skill * (.65 + .35 * book.FuelCoverage)),
                MerchantShare = Unit(old.MerchantShare + (charter - old.MerchantShare) / 18),
                LabourScar = scar,
                Friction = Unit(old.Friction * .97 + .03 * dissent + shock + .003 * Unit(failures)),
                AidShare = old.AidShare * .99
            }
        };
    }
}
