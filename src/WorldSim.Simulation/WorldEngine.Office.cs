using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState EstablishOffice(WorldState world, PlayerState player)
    {
        var country = world.Countries[_countryIndex[player.Id]];
        var on = world.Date;
        var regime = country.Institutions!.Government!;
        var founding = new OfficeHolder(1, 1, on.AddYears(-Math.Min(44, on.Year - 1)), on, "office", player.Form,
            country.GovernmentTerm, 89, country.GovernmentSupport, player.Terms.Risk switch
            {
                0 => 72,
                1 => 59,
                2 => 50,
                3 => 41,
                _ => 32
            }, player.Route == "vote" ? 45 : 30)
        {
            Acceded = regime.Charter?.Crown?.Acceded,
            LastCoup = regime.LastCoup
        };
        var checkpoint = MeasureOffice(world, player.Id);
        var leadership = new LeadershipTerm(1, player.Form, null, player.Route, checkpoint);
        var policy = player.Instructions ?? new Delegation();
        var groups = PlayerAuthority.Groups(world, player, country, founding, []);
        var goals = Programme(checkpoint, founding, 90);
        var office = new GovernmentOffice(founding, policy, groups, [], [], [leadership], goals)
        {
            LastReview = on,
            Checkpoint = checkpoint,
            NextReview = LimitDate(on, 90)
        };
        office = RequestReview(office, on, "supplies", "finance", "food", 14);
        return ReplaceState(world, player with { Office = office });
    }

    private static ImmutableArray<GovernmentGoal> Programme(OfficeCheckpoint basis, OfficeHolder leader, int days)
    {
        var deadline = LimitDate(basis.On, days);
        return [
            new("food", "economy", "Emergency", basis.Food, Math.Max(.95, basis.Food), basis.Food, basis.On,
                deadline, "open", leader.Generation) { Mandate = leader.Mandate },
            new("power", "economy", "Maintenance", basis.Power, Math.Max(.94, basis.Power), basis.Power,
                basis.On, deadline, "open", leader.Generation) { Mandate = leader.Mandate },
            new("approval", "cabinet", "Administration", basis.Approval, Math.Max(50, basis.Approval - 3),
                basis.Approval, basis.On, deadline, "open", leader.Generation) { Mandate = leader.Mandate }
        ];
    }

    public OfficeCheckpoint Standing(WorldState world, string id) => For(world).MeasureOffice(world, id);

    private OfficeCheckpoint MeasureOffice(WorldState world, string id)
    {
        var index = _countryIndex[id];
        var country = world.Countries[index];
        var regions = _scenario.Countries[index].Regions;
        var delivered = 0d;
        var required = 0d;
        var power = 0d;
        var weight = 0d;
        foreach (var r in regions)
        {
            var current = world.Regions[_regionIndex[r.Id]];
            if (current.Accounts?.Food is { } food)
            {
                delivered += food.Consumed;
                required += food.Demand;
            }
            weight += r.Population;
            power += r.Population * current.EnergyCoverage;
        }
        var military = world.Security!;
        var soldiers = military.Defense.FirstOrDefault(d => d.CountryId == id)?.ActivePersonnel ?? 0;
        var losses = (military.ServiceLosses ?? []).Where(s => s.CountryId == id)
            .Sum(s => (long)(s.Deaths ?? 0) + (s.Injuries ?? 0) + s.Missing);
        var fronts = military.Disputes.Where(d => d.Involves(id) && d.WarSince != null && d.PeaceOn == null)
            .Sum(d => d.Battles.Count(b => b.ClosedOn == null));
        return new(world.Date, country.Budget?.Cash ?? 0, country.Debt, country.Development?.Observation.Population ?? 0,
            country.Development?.Observation.NominalOutputUsd ?? 0, soldiers, losses, fronts, country.GovernmentSupport,
            required > 0 ? Math.Min(1, delivered / required) : 0, power / Math.Max(1, weight));
    }

    private static GovernmentOffice RequestReview(GovernmentOffice office, DateOnly on, string action, string sponsor,
        string subject, int days, double cost = 0)
    {
        if (office.Leader.Status != "office" || office.Agenda.Any(m => m.Action == action) || office.Agenda.Length >= 12)
            return office;
        var item = new OfficialMotion(Guid.Empty, office.Leader.Mandate, action, subject, null, 0, false,
            on, LimitDate(on, days), "request", "cabinet", sponsor, cost);
        return office with { Agenda = office.Agenda.Add(item) };
    }

    private static GovernmentOffice Minuted(GovernmentOffice office, OfficeRecord note) => office with
    {
        Minutes = office.Minutes.Length < 64 ? office.Minutes.Add(note) : office.Minutes.RemoveAt(0).Add(note)
    };

    private GovernmentOffice ReviewProgramme(WorldState world, PlayerState player, GovernmentOffice office)
    {
        var country = world.Countries[_countryIndex[player.Id]];
        var facts = MeasureOffice(world, player.Id);
        var leader = office.Leader;
        var due = world.Date >= office.NextReview;
        var month = world.Date.Day == 2 && office.LastReview != world.Date;
        var supplied = 0d;
        var outlay = 0d;
        var routes = 0;
        if (month)
        {
            var ids = _scenario.Countries[_countryIndex[player.Id]].Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var f in world.FoodMarket?.Flows ?? [])
            {
                if (!ids.Contains(f.ToRegionId) || ids.Contains(f.FromRegionId) || f.Delivered <= 0) continue;
                routes++;
                supplied += f.Delivered;
                outlay += f.Delivered * world.FoodMarket!.UnitPriceUsd;
            }
        }
        var goals = office.Goals.ToBuilder();
        var success = 0;
        var failed = 0;
        foreach (var (index, g) in office.Goals.Index())
        {
            if (g.Status != "open") continue;
            var value = g.Metric switch { "food" => facts.Food, "power" => facts.Power, _ => facts.Approval };
            var interrupted = g.Interruptions + (month && g.Metric != "approval" && value < .9 ? 1 : 0);
            var outcome = "open";
            if (due)
            {
                if (value + 1e-8 >= g.Target && interrupted <= 1) { outcome = "kept"; success++; }
                else { outcome = "missed"; failed++; }
            }
            goals[index] = g with
            {
                Current = value,
                Status = outcome,
                Interruptions = interrupted,
                Delivered = g.Delivered + (g.Metric == "food" ? supplied : 0),
                Paid = g.Paid + (g.Metric == "food" ? outlay : 0),
                Routes = g.Metric == "food" && month ? routes : g.Routes
            };
        }
        if (due)
        {
            var period = world.Date.DayNumber - player.Effective.DayNumber;
            var next = period < 365 ? 365 - period : DateTime.IsLeapYear(world.Date.Year) ? 366 : 365;
            goals.AddRange(Programme(facts, leader, next));
            var terms = office.Terms;
            if (leader.Status == "office" && terms.Length > 0)
            {
                var current = terms[^1];
                terms = terms.SetItem(terms.Length - 1, current with
                {
                    Kept = current.Kept + success,
                    Broken = current.Broken + failed,
                    Crises = current.Crises + (facts.Fronts > 0 || facts.Food < .8 || country.Budget?.PaymentArrears > 0 ? 1 : 0)
                });
                leader = leader with
                {
                    Capital = Math.Clamp(leader.Capital + 8 * success - 4 * failed, 0, 100),
                    Standing = Math.Clamp(leader.Standing + 2 * success - 3 * failed, 0, 100)
                };
            }
            office = Minuted(office with { Terms = terms, NextReview = LimitDate(world.Date, next) },
                new(world.Date, "programme", "review", "delivery", "cabinet", "finance", Votes: success, Required: success + failed));
        }
        return office with { Leader = leader, Goals = [.. goals.TakeLast(21)] };
    }
}
