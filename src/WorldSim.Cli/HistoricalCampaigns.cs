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
        CampaignTuning? Tuning = null, bool Monthly = false);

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
        double Noise() => .8 + .4 * random.NextDouble();
        var sides = e.Participants.Split(" | ").Select((line, i) => line.Split(' ')
            .Select(c => new Contingent(c.Split('/'), i, Noise())).ToArray()).ToArray();
        var units = sides.SelectMany(x => x).ToArray();
        var months = new Dictionary<string, int>();
        var opening = new Dictionary<string, int>();
        var peak = new Dictionary<string, int>();
        double objective = 0, fatigue = 0, killed = 0, wounded = 0, civilians = 0, hours = 0;
        int active = 0, peakEngaged = 0, run = 0, days = 0;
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
                var target = c.Total * c.Share * c.Readiness * (1 + reinforcement);
                var reach = c.Access * (c.Base ? 1 : .45);
                var capacity = CampaignModel.Throughput(c.Total * (1 + reinforcement), c.Supply, e.Importance, reach, t);
                // A friendly port can take cargo before the expeditionary force lands.
                var overseas = c.Preparation == 0 && c.Side == 1;
                if (overseas) reach *= .2;
                var lift = capacity * reach * (c.Base ? .8 : 1.8);
                var sea = e.Objective == "islands" && c.Side == 1;
                if (sea)
                {
                    c.Waiting += lift;
                    lift = day < 6 / (c.Access * .45) || c.Waiting < c.Total * c.Share * .15 ? 0 :
                        Math.Min(c.Waiting, c.Hulls * 180);
                    c.Waiting -= lift;
                }
                var room = Math.Max(0, Math.Min(target, c.Total * (1 + reinforcement) - c.Losses) - c.Deployed);
                var moved = Math.Min(room, lift * Noise());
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
            var width = FieldOperations.Frontage(e.Width * .7, e.Width, days, e.Works, e.Importance);
            FieldForce Side(Contingent[] group)
            {
                var people = (int)group.Sum(x => x.Deployed);
                double Mean(Func<Contingent, double> f) => group.Sum(x => x.Deployed * f(x)) / Math.Max(1, people);
                var supply = Mean(x => x.Coverage);
                var training = Mean(x => x.Training);
                var contact = Math.Min((int)(people * (.22 + .48 * supply) * (.6 + .4 * pace)),
                    CampaignModel.ContactCapacity(width, .65, e.Importance, supply, training, t));
                var guns = group.Sum(x => x.Guns * Math.Min(1, x.Deployed / (x.Total * x.Share)));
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
                        random.NextDouble(), random.NextDouble(), random.NextDouble() < .003 * pace);
                    var rescue = ConflictRecoveryCalendar.RescueAccess(100 * c.Training, c.Supply, 0, c.Hulls, sunk, damaged);
                    var lost = ConflictRecoveryCalendar.NavalCasualties(210, sunk, damaged, rescue, .06 + .15 * random.NextDouble());
                    c.Hulls -= sunk + damaged;
                    killed += lost.Count * lost.FatalShare;
                    wounded += lost.Count * (1 - lost.FatalShare);
                }
            }
            var buildup = e.Objective == "liberation" && sides[1].Sum(x => x.Deployed) <
                .82 * sides[1].Sum(x => x.Total * x.Share);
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
            var sector = new ContactSector(.45, .45, e.Works, e.Works)
            { Hours = duration, Intensity = pace, EngagedA = a.Engaged, EngagedB = b.Engaged };
            var line = new FieldFront(date, "Holding", 0, width, .2, .8, e.Works, pace, a, b, [sector], 0, 0, 0)
            { ConsecutiveContactDays = run };
            foreach (var group in sides)
            {
                var side = group[0].Side == 0 ? ConflictSide.A : ConflictSide.B;
                var force = line.Side(side);
                var member = new BattleParticipation(group[0].Id, side, 1, 70, 70, DeployedPersonnel: force.Committed);
                var casualties = Math.Min(force.Committed, ConflictRecoveryCalendar.Exposure(line, member, out _, t));
                var dead = casualties * ConflictRecoveryCalendar.FieldFatalShare(.22, force.Aid, 0);
                killed += dead;
                wounded += casualties - dead;
                foreach (var c in group)
                {
                    var lost = Math.Min(c.Deployed, casualties * c.Deployed / force.Committed);
                    c.Deployed -= lost;
                    c.Losses += lost;
                }
            }
            civilians += e.Density * width * pace * .001 * Noise();
            double Power(FieldForce f) => Math.Sqrt(f.Engaged) * (.25 + f.Experience) * (.4 + f.Air) * (.4 + f.Delivery);
            var ratio = Math.Abs(Math.Log(Power(a) / Power(b)));
            // Fortified opponents of similar strength can trade the same ground repeatedly.
            var breakthrough = Math.Max(0, ratio - e.Works * .5);
            var speed = (.18 + 24 * breakthrough) * Math.Pow(1 - e.Works, 2) * pace * Noise();
            var direction = Power(a) > Power(b) ? 1 : -1;
            objective += direction * speed * (e.Objective is "border" or "attrition" ? .15 : 1);
            fatigue += CampaignModel.Endurance(.00025 + .007 * Math.Pow(1 - e.Importance, 2) +
                .00038 * (2 - a.Delivery - b.Delivery),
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
