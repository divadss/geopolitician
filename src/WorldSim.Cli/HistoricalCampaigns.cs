using System.Globalization;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Reduced historical theatres. No World 2000 country overrides or outcome
// observations are accepted here. Reference matching lives in the Python driver.
internal static class HistoricalCampaigns
{
    internal sealed record Experiment(string Name, DateOnly Start, string Objective, double Distance, double Width,
        double Tempo, double Works, double Importance, double Density, string Participants, int Seeds,
        CampaignTuning? Tuning = null, bool Monthly = false, double ObservationA = 0, double CounterA = 0,
        double ObservationB = 0, double CounterB = 0);

    private sealed class Contingent(string[] fields, int side, double readiness)
    {
        private double Value(int i) => double.Parse(fields[i], CultureInfo.InvariantCulture);
        public string Id => fields[0];
        public int Side => side;
        public double Total => Value(1) * 1000;
        public double Share => Value(2);
        public int Preparation => (int)Value(3);
        public bool Base => Value(4) > 0;
        public double Guns => Value(5);
        public double Training => Value(6);
        public double Supply => Value(7);
        public double Aid => Value(8);
        public double Heavy => Value(9);
        public double Access => Value(10);
        public double Readiness => readiness;
        public double Deployed, Losses, Coverage, Waiting;
        public FieldCargo Stock;
        public int FirstLanding;
        public int Crew => fields.Length > 12 ? int.Parse(fields[12], CultureInfo.InvariantCulture) : 210;
        public int Hulls = int.Parse(fields[11], CultureInfo.InvariantCulture);
    }

    internal static int Run(string path)
    {
        foreach (var row in File.ReadLines(path))
        {
            var e = JsonSerializer.Deserialize<Experiment>(row) ?? throw new InvalidDataException();
            for (var seed = 1; seed <= e.Seeds; seed++)
                Console.WriteLine(JsonSerializer.Serialize(Simulate(e, seed)));
        }
        return 0;
    }

    private static object Simulate(Experiment e, int seed)
    {
        var t = e.Tuning ?? CampaignTuning.Default;
        var random = new Random(seed);
        // Keep land and reinforcement draws stable when the last escort leaves combat.
        var naval = new Random(seed ^ 0x4E415659);
        double Noise() => .8 + .4 * random.NextDouble();
        var sides = e.Participants.Split(" | ").Select((line, i) => line.Split(' ')
            .Select(c => new Contingent(c.Split('/'), i, Noise())).ToArray()).ToArray();
        var units = sides.SelectMany(x => x).ToArray();
        // Pack routes limit people and vehicles on a ridge. Emplaced guns
        // can still cover it from outside the narrow approaches.
        var ridges = e.Objective == "ridges";
        double Allocation(Contingent c) => c.Total * c.Share * (ridges ? c.Access * (1 - .5 * e.Works) : 1);
        var months = new Dictionary<string, int>();
        var opening = new Dictionary<string, int>();
        var peak = new Dictionary<string, int>();
        double objective = 0, fatigue = 0, killed = 0, wounded = 0, civilians = 0, hours = 0;
        int active = 0, peakEngaged = 0, run = 0, days = 0, airDays = 0;
        double airDeaths = 0;
        // A prepared force in its own theatre starts with a local garrison.
        // Transfer these personnel from the same establishment as arrivals.
        foreach (var c in units.Where(c => c.Base && c.Preparation > 0))
        {
            var local = Math.Min(1, e.Width * 150 / c.Total);
            c.Deployed = c.Total * c.Share * Math.Min(1, Math.Min(c.Readiness, .5 * c.Share * (1 + local)));
        }
        void Casualties(Contingent[] group, double cases, double fatal)
        {
            var present = group.Sum(c => c.Deployed);
            if (present <= 0) return;
            var count = Math.Min(present, cases);
            killed += count * fatal;
            wounded += count * (1 - fatal);
            foreach (var c in group)
            {
                var lost = count * c.Deployed / present;
                c.Deployed -= lost;
                c.Losses += lost;
            }
        }
        var tempo = Math.Min(1, e.Tempo * Noise());
        var distance = e.Distance * Noise();
        var limit = Math.Min(3650, new DateOnly(2025, 1, 1).DayNumber - e.Start.DayNumber);
        for (var day = -units.Max(x => x.Preparation); day < limit; day++)
        {
            var date = e.Start.AddDays(day);
            var pace = day < 0 ? .08 : Math.Clamp(tempo * Noise(), .1, 1);
            foreach (var c in units)
            {
                if (day < -c.Preparation) continue;
                var reinforcement = Math.Min(6, Math.Max(0, day - 60) / 240d) * e.Importance * e.Importance;
                // Expeditionary contributors still require a new sea lift to
                // expand their mandate. They can replace personnel up to the
                // planned contingent while the home reserve expands.
                var overseas = c.Preparation == 0 && c.Side == 1;
                var target = Allocation(c) * c.Readiness * (overseas ? 1 : 1 + reinforcement);
                var reach = c.Access * (c.Base ? 1 : .45);
                var capacity = CampaignModel.Throughput(c.Total * (1 + reinforcement), c.Supply, e.Importance, reach, t);
                // A friendly port can take cargo before the expeditionary force lands.
                if (overseas) reach *= .2;
                var lift = capacity * reach * (c.Base ? .8 : 1.8);
                var sea = e.Objective == "islands" && c.Side == 1;
                if (sea)
                {
                    c.Waiting += lift;
                    lift = day < 6 / (c.Access * .45) || c.Waiting < c.Total * c.Share * .15 ? 0 :
                        Math.Min(c.Waiting, c.Hulls * 250);
                }
                var room = Math.Max(0, Math.Min(target, c.Total * (1 + reinforcement) - c.Losses) - c.Deployed);
                var moved = Math.Min(room, lift * Noise());
                if (sea)
                {
                    moved = Math.Min(lift, moved);
                    c.Waiting -= moved;
                }
                c.Deployed += moved;
                if (sea && c.FirstLanding == 0 && moved > 0) c.FirstLanding = (int)Math.Round(moved);
                var need = CampaignModel.Consumption(c.Deployed, c.Heavy, pace, moved / Math.Max(1, c.Deployed));
                var request = c.Stock.ShortOf(need.Scale(2));
                var delivery = request.Scale(Math.Min(1, capacity * (1 + .6 * e.Importance) * Noise() / Math.Max(.001, request.Tons)));
                var depot = CampaignModel.Consume(c.Stock, delivery, default, need, default, default, 0);
                c.Stock = depot.Stock;
                c.Coverage = depot.Coverage;
                var people = (int)Math.Round(c.Deployed);
                var key = FormattableString.Invariant($"{c.Id}-{date:yyyy-MM}");
                months[key] = Math.Max(people, months.GetValueOrDefault(key));
                peak[c.Id] = Math.Max(people, peak.GetValueOrDefault(c.Id));
                if (day == 0) opening[c.Id] = people;
            }
            if (day < 0) continue;
            days++;
            var frontage = FieldOperations.TheatreFrontage(e.Width * .7, e.Width, days, e.Works, e.Importance);
            var width = Math.Min(frontage, FieldOperations.MaxSectorKm);
            FieldForce Side(Contingent[] group)
            {
                var people = (int)group.Sum(x => x.Deployed);
                double Mean(Func<Contingent, double> f) => group.Sum(x => x.Deployed * f(x)) / Math.Max(1, people);
                var supply = Mean(x => x.Coverage);
                var training = Mean(x => x.Training);
                var dispersion = CampaignModel.Dispersion(width, people, 0);
                var contact = Math.Min((int)(people * (.22 + .48 * supply) * (.6 + .4 * pace) * (1 - dispersion)),
                    CampaignModel.ContactCapacity(width, .65, e.Importance, supply, training, t));
                var guns = group.Sum(x => x.Guns * Math.Min(1, x.Deployed / Allocation(x)));
                return new FieldForce(people, contact, supply, supply, supply, supply, .2, training,
                    training * Mean(x => x.Heavy), 0, training, Mean(x => x.Heavy), 0, 0, 0, 0, 1,
                    distance, Mean(x => x.Aid), .2, 0, 0, 0, (int)guns, 0)
                { SupportPersonnel = people / 5 };
            }
            var a = Side(sides[0]);
            var b = Side(sides[1]);
            if (a.Committed > 0 && b.Committed > 0 || e.Objective == "islands")
            {
                var ready = sides.Select(group => group.Sum(c => c.Hulls)).ToArray();
                foreach (var c in units.Where(c => c.Hulls > 0 && ready[1 - c.Side] > 0))
                {
                    var (sunk, damaged) = ConflictRecoveryCalendar.HullLosses(c.Hulls, pace, 1.4 - .6 * c.Training,
                        naval.NextDouble(), naval.NextDouble(), naval.NextDouble() < .003 * pace);
                    var rescue = ConflictRecoveryCalendar.RescueAccess(100 * c.Training, c.Supply, 0, c.Hulls, sunk, damaged);
                    var lost = ConflictRecoveryCalendar.NavalCasualties(c.Crew, sunk, damaged, rescue, .06 + .15 * naval.NextDouble());
                    c.Hulls -= sunk + damaged;
                    killed += lost.Count * lost.FatalShare;
                    wounded += lost.Count * (1 - lost.FatalShare);
                }
            }
            var staged = e.Objective == "liberation";
            var assembled = sides[1].Sum(x => x.Deployed) / sides[1].Sum(x => x.Total * x.Share);
            var buildup = staged && assembled < .82;
            // Coalition air preparation can start before heavy ground forces
            // finish arriving. Only forward elements are exposed to each strike.
            if (buildup && assembled >= .62 && b.Air > a.Air && a.Committed > 0)
            {
                airDays++;
                var sorties = b.Committed * .003 * b.Delivery * pace;
                var hits = sorties * Math.Clamp(b.Air - a.Air + .2, 0, 1) * (1 - .5 * e.Works);
                var losses = Math.Min(a.Committed * .008, hits * (1 + 6 * a.Equipment));
                var before = killed;
                Casualties(sides[0], losses, ConflictRecoveryCalendar.FieldFatalShare(.22, a.Aid, 0));
                airDeaths += killed - before;
            }
            if (Math.Min(a.Engaged, b.Engaged) == 0 || buildup || random.NextDouble() > .35 + .65 * pace)
            {
                run = 0;
                continue;
            }
            active++;
            run++;
            peakEngaged = Math.Max(peakEngaged, a.Engaged + b.Engaged);
            var duration = (int)Math.Clamp(17 * pace * Noise(), 1, 24);
            hours += duration;
            // The reduced theatre has no individual strike missions. Observation
            // improves fire correction and reveals cover without generating a
            // second set of casualties or altering the physical fortifications.
            FieldForce Observe(FieldForce force, double capability, double counter)
            {
                var spotting = capability * (1 - counter) * force.Delivery * force.Experience;
                return force with { Drones = spotting, Recon = Math.Min(1, force.Recon + .18 * spotting) };
            }
            a = Observe(a, e.ObservationA, e.CounterB);
            b = Observe(b, e.ObservationB, e.CounterA);
            var sector = new ContactSector(.45, .45, e.Works * (1 - b.Drones), e.Works * (1 - a.Drones))
            { Hours = duration, Intensity = pace, EngagedA = a.Engaged, EngagedB = b.Engaged };
            var line = new FieldFront(date, "Holding", 0, width, .2, .8, e.Works, pace, a, b, [sector], 0, 0, 0)
            {
                ConsecutiveContactDays = run,
                BattleDay = active,
                IslandFront = e.Objective == "islands",
                ConstrainedApproach = ridges || e.Objective == "corridor"
            };
            foreach (var group in sides)
            {
                var side = group[0].Side == 0 ? ConflictSide.A : ConflictSide.B;
                var force = line.Side(side);
                var member = new BattleParticipation(group[0].Id, side, 1, 70, 70, DeployedPersonnel: force.Committed);
                var exposure = ConflictRecoveryCalendar.Exposure(line, member, out _, t);
                var casualties = Math.Min(force.Committed, exposure);
                Casualties(group, casualties, ConflictRecoveryCalendar.FieldFatalShare(.22, force.Aid, 0));
            }
            // Initial shelling of populated approaches precedes dispersal and
            // evacuation. Later fighting retains only the recurring exposure.
            var openingRisk = Math.Exp(-(active - 1) / 3d) * (1 - e.Works) *
                Math.Min(1, (a.Guns + b.Guns) / Math.Max(1, width * 2)) *
                Math.Max(0, 1 - e.Importance) * Math.Max(0, 1 - distance / 300);
            var exposedWidth = e.Objective == "islands" ? e.Width : width;
            civilians += e.Density * exposedWidth * pace * (.001 + .05 * openingRisk) * Noise();
            double Power(FieldForce f) => Math.Sqrt(f.Engaged) * (.25 + f.Experience) * (.4 + f.Air) * (.4 + f.Delivery);
            var ratio = Math.Abs(Math.Log(Power(a) / Power(b)));
            // Fortified opponents of similar strength can trade the same ground repeatedly.
            var breakthrough = Math.Max(0, ratio - e.Works * .5);
            var concentration = Math.Clamp((a.Guns + b.Guns) / Math.Max(1, width * 3d), 0, 1);
            var speed = (.18 + 24 * breakthrough) * Math.Pow(1 - e.Works, 2) * pace * Noise() *
                (1 + .27 * concentration * Math.Max(0, 1 - distance / 300)) * (ridges ? 1 - e.Works : 1);
            var direction = Power(a) > Power(b) ? 1 : -1;
            // The reduced theatre simulates a single sector. A local breakthrough
            // only moves the corresponding share of a wider front.
            objective += direction * speed * (width / frontage) * (e.Objective is "border" or "attrition" ? .15 : 1);
            var replacementBurden = sides.Max(group =>
                group.Sum(c => c.Losses) / group.Sum(c => c.Total));
            fatigue += CampaignModel.Endurance(.00025 + .007 * Math.Pow(1 - e.Importance, 2) +
                .00038 * (2 - a.Delivery - b.Delivery) +
                .0016 * Math.Max(0, replacementBurden - .5) * (1 - e.Importance),
                .8, e.Importance, t);
            if (Math.Abs(objective) >= distance || fatigue >= e.Importance) break;
        }
        return new
        {
            e.Name,
            seed,
            days,
            censored = days == limit,
            active,
            peakEngaged,
            airDays,
            airDeaths,
            hours,
            killed,
            wounded,
            civilians,
            opening,
            peak,
            months = e.Monthly ? months : null,
            beach = units.Max(c => c.FirstLanding),
            tuning = t
        };
    }
}
