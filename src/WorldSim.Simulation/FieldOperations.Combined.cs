using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Compatibility stops falling after the sixth participating army.
    private static int CountPartners(List<UnitArrival> units)
    {
        Span<int> representatives = stackalloc int[6];
        var partners = 0;
        for (var i = 0; i < units.Count && partners < representatives.Length; i++)
        {
            if (units[i].Present <= 0) continue;
            var found = false;
            foreach (var index in representatives[..partners])
                if (units[index].Country == units[i].Country)
                {
                    found = true;
                    break;
                }
            if (!found) representatives[partners++] = i;
        }
        return partners;
    }

    internal static FieldReport Combine(List<FieldLot> lots, List<UnitArrival> units, Ground ground, FieldForce? prior,
        int people, double ammunition, double deliveries, double consumption, double movement, double parts,
        double experience, double technology, double coordination, double recon, double armed, double fpv, int gap, HeavyRounds? coverage = null,
        AmmunitionLoad? delivered = null)
    {
        var n = Math.Max(1, people);
        // Preserve the encounter order within each role, even for mixed contingents.
        var fire = new Dictionary<string, double>(StringComparer.Ordinal);
        const int block = 64;
        Span<double> power = stackalloc double[block];
        Span<double> ready = stackalloc double[block];
        for (int start = 0; start < lots.Count; start += block)
        {
            int length = Math.Min(block, lots.Count - start);
            for (int i = 0; i < length; i++)
            {
                power[i] = .6 + .4 * lots[start + i].Power;
                ready[i] = lots[start + i].Ready;
            }
            NumericBatch.Product(ready[..length], power[..length], power[..length]);
            for (int i = 0; i < length; i++)
            {
                var role = lots[start + i].Role;
                fire[role] = fire.GetValueOrDefault(role) + power[i];
            }
        }
        double Value(string type) => fire.GetValueOrDefault(type);
        double Density(string type, int ratio) => Unit(Value(type) * ratio / n);
        var trucks = Density("Trucks", 64);
        var engineers = Density("Engineers", 900);
        var recovery = Density("Recovery", 1350);
        var generations = new Dictionary<string, (int Low, int High)>(StringComparer.Ordinal);
        int converting = 0;
        int crew = 0, domestic = 0, imported = 0, procured = 0;
        checked
        {
            foreach (var lot in lots)
            {
                if (lot.Ready == 0) continue;
                if (lot.Category != EquipmentCategory.Aircraft) crew += lot.Ready * lot.Crew;
                if (lot.Ready < 0) continue;
                if (lot.Arrived > 0) converting += Math.Min(lot.Ready, lot.Arrived);
                var range = generations.GetValueOrDefault(lot.Role, (Low: lot.Grade, High: lot.Grade));
                generations[lot.Role] = (Math.Min(range.Low, lot.Grade), Math.Max(range.High, lot.Grade));
                if (lot.Order != null) procured += lot.Ready;
                else if (lot.ImportShare >= .65) imported += lot.Ready;
                else domestic += lot.Ready;
            }
        }
        var infantry = Unit(1 - crew / (double)n);
        var incoming = units.Sum(g => g.Integrating) / (double)n;
        var common = Math.Max(procured, Math.Max(domestic, imported));
        var variety = 1 - common / Math.Max(1d, checked(domestic + imported + procured));
        var partners = CountPartners(units);
        var compatibility = Unit(1 - .34 * variety - .035 * Math.Min(5, Math.Max(0, partners - 1)) * (1 - coordination));
        double Fit(string role) => generations.TryGetValue(role, out var g) ? 1 - .26 * Unit((g.High - g.Low) / 55d) : 1;
        var refit = converting / Math.Max(1d, domestic + imported + procured);
        var teamwork = (1 - .17 * refit) * Unit((.46 + .25 * coordination + .18 * experience + .11 * technology) * compatibility * (1 - .4 * incoming));
        var distribution = (.72 + .28 * trucks) * (1 - .16 * ground.Damage) * (1 - .1 * ground.Wear);
        var service = (.58 + .42 * parts) * compatibility *
            (generations.Count == 0 ? 1 : generations.Keys.Average(Fit));
        var workshop = (.32 + .68 * recovery) * service;
        var observation = Unit(recon + .18 * Density("ArmoredReconnaissanceVehicles", 450) +
            .13 * Density("ReconnaissanceAircraft", 5500)) * (1 - .23 * ground.Forest);
        var precision = Unit(observation * teamwork * (.27 + .73 * technology));
        var tank = Value("MainBattleTanks");
        var light = Value("LightTanks");
        var ifv = Value("InfantryFightingVehicles");
        var apc = Value("ArmoredPersonnelCarriers");
        var towed = Value("TowedArtillery");
        var self = Value("SelfPropelledArtillery");
        var rocket = Value("RocketArtillery");
        var aircraft = Value("AttackHelicopters") + Value("Bombers") + Value("Fighters");
        var previous = prior?.Report;
        // Balances are fractions of a finite local magazine. A day is measured at
        // today's burn rate. Zero demand is explicitly reported as idle.
        FireStock Supply(string kind, double rate, int capacity, double match, double? ceiling)
        {
            var start = previous?.Ammunition.FirstOrDefault(x => x.Class == kind)?.Balance ?? ammunition;
            var flow = Math.Min(deliveries, ceiling ?? 1) * distribution * match;
            var used = consumption * rate;
            var balance = Stock(Stock(start, flow * gap, 0, capacity), flow, used, capacity);
            return new(kind, balance, used, used > 0 ? Math.Round(balance * capacity / used, 1) : 0);
        }
        var small = Supply("Infantry", .58 + .24 * infantry, 10, 1, delivered?.SmallArms);
        var shells = Supply("Tank", Math.Min(1.55, (tank + light + .35 * ifv) * 90 / n), 7, compatibility * Fit("MainBattleTanks") * (coverage?.Tank ?? 1), delivered?.Tank);
        var guns = Supply("Artillery", Math.Min(1.7, (towed + self) * 185 / n), 9, compatibility * Math.Min(Fit("TowedArtillery"), Fit("SelfPropelledArtillery")) * (coverage?.Tube ?? 1), delivered?.Tube);
        var rockets = Supply("Rocket", Math.Min(2.1, rocket * 900 / n), 5, compatibility * compatibility * Fit("RocketArtillery") * (coverage?.Rocket ?? 1), delivered?.Rocket);
        var air = Supply("Air", Math.Min(1.4, aircraft * 350 / n), 6, compatibility, delivered?.Aviation);
        var screen = Unit(infantry * 1.25) * teamwork;
        var armour = Unit((tank * 24 * (1 - .62 * ground.Obstruction) + light * 13 * (1 - .23 * ground.Obstruction)
            + ifv * 13 * (.65 + .35 * screen) + apc * 4) / n) * shells.Balance * (.48 + .52 * screen);
        var fires = ((towed * 30 * (1 - .45 * Unit(movement)) + self * 42) * guns.Balance +
            rocket * 58 * rockets.Balance) / n;
        var firepower = Unit(fires * (.7 + .25 * observation + .35 * precision));
        var protection = Unit((ifv + apc) * 8 / n) * (.5 + .5 * screen);
        var mobility = (.77 + .16 * trucks + .14 * protection + .09 * Unit((light + self) * 125 / n)) *
            (1 - .34 * ground.Obstruction - .16 * ground.Wear) * (1 - .22 * ground.Water * (1 - engineers));
        var antiTank = Unit(infantry * small.Balance * (.25 + .45 * technology + .3 * ground.Obstruction));
        var suppression = Unit(firepower * (.6 + .4 * teamwork) + .17 * armed + .12 * fpv);
        var counter = Unit((.3 + .7 * precision) * firepower * observation);
        var condition = (prior?.Fuel ?? 1) < .22 || small.Balance < .22 || previous is { Armour: > .16 } &&
            armour < previous.Armour * .45 ? "Resupply" : incoming > .24 ? "Reorganize" :
            prior?.Fatigue > .65 ? "Rotation" : armour > .26 && screen > .4 ? "Mobile warfare" :
            firepower > .22 ? "Artillery support" : "Light infantry";
        return new([.. lots], [], [.. units], [small, shells, guns, rockets, air], mobility, infantry,
            protection, suppression, recovery, engineers, precision, antiTank, counter, compatibility, teamwork,
            armed, fpv, observation, firepower, armour, service, workshop, distribution, ground.Wear, condition);
    }

    private static double JointEffect(FieldForce self, FieldForce other, double urban)
    {
        if (self.Report is not { } x || self.Engaged == 0) return 0;
        var enemy = other.Report;
        var screen = 1 - .48 * (enemy?.AntiTank ?? 0);
        var fire = x.Firepower * (1 - .42 * (enemy?.CounterBattery ?? 0));
        var helicopter = Unit(self.Air * x.Lots.Where(l => l.Type == EquipmentType.AttackHelicopters).Sum(l => l.Ready) / 9);
        return (3.4 * x.Armour * screen * self.Fuel + 2.8 * fire + 1.6 * helicopter +
            2 * x.Infantry * urban + 2 * x.Suppression + 1.5 * (x.Fpv + x.AttackDrones) * (1 - other.Jamming)) *
            x.Coordination - (self.Posture == "Reorganize" ? 1.5 : 0);
    }
}
