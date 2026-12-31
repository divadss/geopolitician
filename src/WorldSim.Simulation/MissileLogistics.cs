using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MissileLogistics
{
    internal static readonly MissileKind[] Kinds = Enum.GetValues<MissileKind>();
    internal static int Life(MissileKind kind) => kind switch
    {
        MissileKind.AntiTank => 14,
        MissileKind.AirDefense or MissileKind.AirToAir => 18,
        MissileKind.AirToGround => 16,
        MissileKind.Ballistic => 24,
        _ => 20
    };

    // Game-scale requirements. The opening register supplies the mix of platforms,
    // while active personnel, aircraft, hulls and refits continue to evolve.
    internal readonly record struct Demand(int AirDefense, int AirToAir, int AirToGround, int AntiShip,
        int Cruise, int Ballistic, int AntiTank)
    {
        internal int For(MissileKind k) => k switch
        {
            MissileKind.AirDefense => AirDefense,
            MissileKind.AirToAir => AirToAir,
            MissileKind.AirToGround => AirToGround,
            MissileKind.AntiShip => AntiShip,
            MissileKind.Cruise => Cruise,
            MissileKind.Ballistic => Ballistic,
            MissileKind.AntiTank => AntiTank,
            _ => 0
        };
    }

    internal static Demand Needs(DefenseState force, EquipmentEstimate? equipment, DateOnly on)
    {
        if (force.ActivePersonnel is not > 0 || force.Composition == null) return default;
        var tech = EquipmentTechnology.Opening(force.CountryId, equipment?.TechBaseline ?? 40);
        var people = force.ActivePersonnel.Value;
        var air = force.Composition.Services.Sum(s => s.Plan.Aircraft ?? 0);
        var airRatio = air / (double)Math.Max(1, equipment?.Aircraft ?? air);
        var combat = (equipment?.CombatAircraft ?? air * .35) * airRatio;
        var strike = (equipment?.AttackHelicopters ?? 0) * airRatio;
        var hulls = NavalReadiness.SurfaceHulls(force, on, operational: false);
        var fleet = equipment?.Fleet;
        var seaRatio = hulls / (double)Math.Max(1, equipment?.SurfaceFleet ?? hulls);
        var ships = (equipment?.Warships ?? hulls * .28) * seaRatio;
        var fleetWeight = (fleet?.NuclearAttack ?? 0) * seaRatio;
        var army = Math.Clamp((tech.Armour + (force.Refits?.Land ?? 0)) / 80d, .22, 1);
        var aviation = Math.Clamp((tech.Air + (force.Refits?.Air ?? 0)) / 85d, .15, 1);
        var advanced = Math.Clamp((tech.Surface + (force.Refits?.Navy ?? 0) - 48) / 40d, 0, 1);
        // A generic surface ship or rocket launcher does not imply a long-range
        // arsenal. Existing programmes maintain a reserve. Investment can open
        // a new programme, including in countries founded after the start.
        var programme = equipment?.Missiles;
        var inheritedCruise = force.Conventional?[MissileKind.Cruise].Opening ?? 0;
        var inheritedBallistic = force.Conventional?[MissileKind.Ballistic].Opening ?? 0;
        var navalBase = Math.Max(programme?.Cruise ?? 0, inheritedCruise);
        var landBase = Math.Max(programme?.Ballistic ?? 0, inheritedBallistic);
        var navalGrowth = Math.Clamp(((force.Refits?.Navy ?? 0) - 3) / 6, 0, 1);
        var landGrowth = Math.Clamp(((force.Refits?.Land ?? 0) - 4) / 6, 0, 1);
        var cruise = Math.Max(navalBase * 1.24 * seaRatio,
            (ships * 17 + fleetWeight * 6) * advanced * advanced * navalGrowth);
        var rockets = equipment?.Ground?.Rocket ?? people / 1200;
        var ballistic = Math.Max(landBase * 1.15, .28 * rockets * landGrowth * Math.Min(1, people / 120000d));
        return new((int)((people * .012 + ships * 18) * army),
            (int)(combat * 4.6 * aviation), (int)((2.5 * combat + 3 * strike) * aviation),
            (int)((ships * 7 + Math.Min(hulls, combat) * .7) * (.25 + .75 * tech.NavalIndustry)),
            (int)cruise, (int)ballistic,
            (int)(people * .044 * army));
    }

    internal static MissileReserve Open(DefenseState force, EquipmentEstimate? equipment, DateOnly on, bool migrate = false)
    {
        var needs = Needs(force, equipment, on);
        var technology = EquipmentTechnology.Opening(force.CountryId, equipment?.TechBaseline ?? 40);
        var stores = ImmutableArray.CreateBuilder<MissileMagazine>(Kinds.Length);
        foreach (var k in Kinds)
        {
            var grade = Math.Clamp(Grade(technology, force, k), 1, 100);
            var qty = (int)(needs.For(k) * (.61 + .003 * Math.Clamp(force.Readiness, 0, 100)));
            if (equipment?.Missiles is { } register && force.ActivePersonnel > 0 && !migrate)
            {
                if (k == MissileKind.Cruise) qty = register.Cruise;
                if (k == MissileKind.Ballistic) qty = register.Ballistic;
            }
            // A pre-ledger checkpoint may have already spent the old naval allowance.
            if (migrate && k == MissileKind.Cruise && force.Strikes is { } naval) qty = (int)naval.Missiles;
            if (migrate && k == MissileKind.AntiShip && force.AirCampaign is { } air) qty = (int)air.AntiShip;
            if (migrate && k == MissileKind.AirToGround && force.AirCampaign?.Precision is { } guided) qty = (int)guided;
            qty = Math.Max(qty, 0);
            stores.Add(new(k, qty, qty, grade, []));
        }
        return new(on, on, stores.MoveToImmutable());
    }

    internal static int Grade(EquipmentTechnology t, DefenseState f, MissileKind kind) =>
        (int)Math.Clamp(kind switch
        {
            MissileKind.Cruise or MissileKind.AntiShip => t.Surface + (f.Refits?.Navy ?? 0),
            MissileKind.AntiTank or MissileKind.Ballistic => t.Guns + (f.Refits?.Land ?? 0),
            _ => t.Air + (f.Refits?.Air ?? 0)
        }, 1, 100);

    internal static MissileMagazine Age(MissileMagazine bin, DateOnly since, DateOnly on)
    {
        var life = Life(bin.Kind);
        var months = (on.Year - since.Year) * 12 + on.Month - since.Month;
        var kept = Math.Min(bin.Original, (int)Math.Ceiling(bin.Opening * Math.Max(0, 12 * life - months) / (12d * life)));
        var expired = bin.Original - kept;
        var batches = bin.Batches;
        while (!batches.IsEmpty && batches[0].Year + life <= on.Year)
        {
            expired += batches[0].Count;
            batches = batches.RemoveAt(0);
        }
        return expired == 0 ? bin : bin with { Original = kept, Batches = batches, Expired = bin.Expired + expired };
    }

    internal static MissileMagazine Receive(MissileMagazine bin, int quantity, int year, int grade)
    {
        var lots = bin.Batches;
        if (lots.IsEmpty || lots[^1].Year != year)
            return bin with { Batches = lots.Add(new(year, quantity, grade)) };
        var old = lots[^1];
        var total = old.Count + quantity;
        var quality = (int)Math.Round((old.Count * (double)old.Grade + quantity * grade) / total);
        return bin with { Batches = lots.SetItem(lots.Length - 1, new(year, total, quality)) };
    }

    internal static MissileReserve Portion(MissileReserve book, double share, bool child)
    {
        MissileMagazine Divide(MissileMagazine stock)
        {
            var n = (int)(stock.Original * share);
            var lots = stock.Batches.Select(batch => batch with
            {
                Count = child
                ? (int)(batch.Count * share) : batch.Count - (int)(batch.Count * share)
            })
                .Where(batch => batch.Count > 0).ToImmutableArray();
            var sent = stock.Batches.Sum(batch => (int)(batch.Count * share));
            return child ? new(stock.Kind, n, n, stock.OriginalGrade, lots) { NetTransfers = sent } :
                stock with
                {
                    Original = stock.Original - n,
                    Opening = stock.Opening - n,
                    NetTransfers = stock.NetTransfers - sent,
                    Batches = lots
                };
        }
        return book with { Stocks = [.. book.Stocks.Select(Divide)] };
    }

    internal static int Power(DefenseState force, MissileKind kind, int platform) =>
        force.Conventional is { } book ? (3 * platform + book[kind].Grade) / 4 : platform;

    internal static int Available(DefenseState force, MissileKind kind, string? region = null)
    {
        if (force.Conventional is not { } book) return int.MaxValue;
        var available = book[kind].Quantity;
        if (region == null || force.Depots.IsDefaultOrEmpty) return available;
        foreach (var depot in force.Depots)
        {
            if (depot.Region == region) return Math.Min(book[kind].Quantity, depot.Rounds[(int)kind]);
            available -= depot.Rounds[(int)kind];
        }
        return Math.Max(0, available);
    }

    internal static DefenseState Missed(DefenseState f, MissileKind kind, int count)
    {
        if (count < 1 || f.Conventional is not { } book) return f;
        var bin = book[kind];
        return f with
        {
            Conventional = book with
            {
                Stocks = book.Stocks.SetItem((int)kind,
            bin with { Shortfall = bin.Shortfall + count })
            }
        };
    }

    internal static DefenseState Spend(DefenseState f, MissileKind kind, int requested, string? region = null)
    {
        if (requested <= 0 || f.Conventional is not { } book) return f;
        var bin = book[kind];
        var issued = Math.Min(requested, Available(f, kind, region));
        if (issued > 0 && !f.Depots.IsDefaultOrEmpty)
        {
            var j = (int)kind;
            // A national issue uses unassigned rounds first. If it draws on
            // forward allocations, remove those earmarks in the same posting.
            var debitDue = region == null ? issued - bin.Quantity + f.Depots.Sum(d => d.Rounds[j]) : issued;
            for (int i = 0; i < f.Depots.Length && debitDue > 0; i++)
            {
                var store = f.Depots[i];
                if (region != null && region != store.Region) continue;
                var n = Math.Min(debitDue, store.Rounds[j]);
                if (n <= 0) continue;
                f = f with { Depots = f.Depots.SetItem(i, store with { Rounds = store.Rounds.SetItem(j, store.Rounds[j] - n) }) };
                debitDue -= n;
            }
        }
        var original = Math.Min(bin.Original, issued);
        var lots = bin.Batches;
        for (var left = issued - original; left > 0;)
        {
            var batch = lots[0];
            var debit = Math.Min(left, batch.Count);
            left -= debit;
            lots = debit == batch.Count ? lots.RemoveAt(0) : lots.SetItem(0, batch with { Count = batch.Count - debit });
        }
        bin = bin with
        {
            Original = bin.Original - original,
            Batches = lots,
            Used = bin.Used + issued,
            Shortfall = bin.Shortfall + requested - issued
        };
        return f with { Conventional = book with { Stocks = book.Stocks.SetItem((int)kind, bin) } };
    }
}
