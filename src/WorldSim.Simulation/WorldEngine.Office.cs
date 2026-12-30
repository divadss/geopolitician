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
            }, FoundingCatalog.Routes.First(r => r.Id == player.Route).InitialCapital + (player.Story?.Capital ?? 0))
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

    private int[] OfficeRegions(WorldState world, int index)
    {
        var regions = _countryRegions[index].RegionIndexes;
        if (world.Security?.Administration is not { IsEmpty: false } changes) return regions;
        var id = world.Countries[index].Id;
        List<int>? current = null;
        foreach (var area in changes)
        {
            if (area.EffectiveOn > world.Date || area.AccountingAuthority == area.RecognizedTerritory) continue;
            if (area.RecognizedTerritory == id) (current ??= [.. regions]).Remove(_regionIndex[area.RegionId]);
            else if (area.AccountingAuthority == id) (current ??= [.. regions]).Add(_regionIndex[area.RegionId]);
        }
        return current?.ToArray() ?? regions;
    }

    private OfficeCheckpoint MeasureOffice(WorldState world, string id, int[]? accounts = null)
    {
        var index = _countryIndex[id];
        var country = world.Countries[index];
        var regions = accounts ?? OfficeRegions(world, index);
        var delivered = 0d;
        var required = 0d;
        var power = 0d;
        var weight = 0d;
        // A uniform supply needs no regional weighting. Only reconstruct the resident ledger for uneven outages.
        var uniform = regions.Length == 0 || regions.All(i => world.Regions[i].EnergyCoverage == world.Regions[regions[0]].EnergyCoverage);
        var presence = uniform ? null : DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        foreach (var r in regions)
        {
            var current = world.Regions[r];
            if (current.Accounts?.Food is { } food)
            {
                delivered += food.Consumed;
                required += food.Demand;
            }
            if (presence == null) continue;
            var residents = Math.Max(0, _regions[r].Population + presence.GetValueOrDefault(current.Id));
            weight += residents;
            power += residents * current.EnergyCoverage;
        }
        var coverage = uniform && regions.Length > 0 ? world.Regions[regions[0]].EnergyCoverage : power / Math.Max(1, weight);
        var military = world.Security!;
        var soldiers = military.Defense.FirstOrDefault(d => d.CountryId == id)?.ActivePersonnel ?? 0;
        var losses = (military.ServiceLosses ?? []).Where(s => s.CountryId == id)
            .Sum(s => (long)(s.Deaths ?? 0) + (s.Injuries ?? 0) + s.Missing);
        var fronts = military.Disputes.Where(d => d.Involves(id) && d.WarSince != null && d.PeaceOn == null)
            .Sum(d => d.Battles.Count(b => NationalDecisions.EligibleFront(b, id, world.Date)));
        return new(world.Date, country.Budget?.Cash ?? 0, country.Debt, country.Development?.Observation.Population ?? 0,
            country.Development?.Observation.NominalOutputUsd ?? 0, soldiers, losses, fronts, country.GovernmentSupport,
            required > 0 ? Math.Min(1, delivered / required) : 0, coverage);
    }

    private static GovernmentOffice RequestReview(GovernmentOffice office, DateOnly on, string action, string sponsor,
        string subject, int days, double cost = 0)
    {
        if (office.Leader.Status != "office" || office.Agenda.Any(m => m.Action == action) || office.Agenda.Length >= 12)
            return office;
        var item = new OfficialMotion(Guid.Empty, office.Leader.Mandate, action, subject, null, 0, false,
            on, LimitDate(on, Math.Max(days, ResponseDays(office))), "request", "cabinet", sponsor, cost);
        return office with { Agenda = office.Agenda.Add(item) };
    }

    private static GovernmentOffice Minuted(GovernmentOffice office, OfficeRecord note) => office with
    {
        Minutes = office.Minutes.Length < 64 ? office.Minutes.Add(note) : office.Minutes.RemoveAt(0).Add(note)
    };

    // The economic month is closed before the first day's review. Day two also covers
    // saves made on the first under the previous reporting schedule.
    private static bool ProgrammeCloseDue(GovernmentOffice office, DateOnly date)
    {
        if (date.Day > 2) return false;
        var close = date.AddDays(1 - date.Day);
        return (office.LastReview == null || office.LastReview < close) && office.LastProgrammeClose != close;
    }

    private GovernmentOffice ReviewProgramme(WorldState world, PlayerState player, GovernmentOffice office)
    {
        var country = world.Countries[_countryIndex[player.Id]];
        var districts = OfficeRegions(world, _countryIndex[player.Id]);
        var facts = MeasureOffice(world, player.Id, districts);
        ProgrammeBalance? observed = null;
        var leader = office.Leader;
        var due = world.Date >= office.NextReview;
        var month = ProgrammeCloseDue(office, world.Date);
        var close = world.Date.AddDays(1 - world.Date.Day);
        var supplied = 0d;
        var outlay = 0d;
        var routes = 0;
        if (month)
        {
            office = office with { LastProgrammeClose = close };
            var ids = districts.Select(i => world.Regions[i].Id).ToHashSet(StringComparer.Ordinal);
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
        DateOnly? nextCommitment = null;
        foreach (var (index, g) in office.Goals.Index())
        {
            if (g.Status != "open") continue;
            double? reading = g.Metric switch
            {
                "food" => facts.Food,
                "power" => facts.Power,
                "approval" => facts.Approval,
                _ => (observed ??= ProgrammeBalance.Read(_scenario, world, country,
                    StateFrontier.Read(_scenario, world, player.Id))).Value(g.Metric, g.Allocation?.Region)
            };
            var value = reading ?? g.Current;
            var settled = month && g.Started < close;
            var interrupted = g.Interruptions + (settled && g.Metric is "food" or "power" && value + 1e-8 < .9 ? 1 : 0);
            var outcome = "open";
            if (g.Deadline <= world.Date)
            {
                var reached = g.Metric == "debtRatio" ? value <= g.Target + 1e-8 : value + 1e-8 >= g.Target;
                if (reading.HasValue && reached && interrupted <= 1) { outcome = "kept"; success++; }
                else { outcome = "missed"; failed++; }
            }
            else if (g.Allocation != null && !(nextCommitment <= g.Deadline)) nextCommitment = g.Deadline;
            goals[index] = g with
            {
                Current = value,
                Unavailable = !reading.HasValue,
                Status = outcome,
                Interruptions = interrupted,
                Delivered = g.Delivered + (settled && g.Metric == "food" ? supplied : 0),
                Paid = g.Paid + (settled && g.Metric == "food" ? outlay : 0),
                Routes = g.Metric == "food" && settled ? routes : g.Routes
            };
        }
        if (due)
        {
            var period = world.Date.DayNumber - player.Effective.DayNumber;
            var next = period < 365 ? 365 - period : DateTime.IsLeapYear(world.Date.Year) ? 366 : 365;
            goals.AddRange(Programme(facts, leader, next));
            office = office with { NextReview = LimitDate(world.Date, next) };
        }
        if (due || success + failed > 0)
        {
            var terms = office.Terms;
            if (leader.Status == "office" && terms.Length > 0)
            {
                var current = terms[^1];
                terms = terms.SetItem(terms.Length - 1, current with
                {
                    Kept = current.Kept + success,
                    Broken = current.Broken + failed,
                    Crises = current.Crises + (due && (facts.Fronts > 0 || facts.Food < .8 || country.Budget?.PaymentArrears > 0) ? 1 : 0)
                });
                leader = leader with
                {
                    Capital = Math.Clamp(leader.Capital + 8 * success - 4 * failed, 0, 100),
                    Standing = Math.Clamp(leader.Standing + 2 * success - 3 * failed, 0, 100)
                };
            }
            office = Minuted(office with { Terms = terms },
                new(world.Date, "programme", "review", "delivery", "cabinet", "finance", Votes: success, Required: success + failed));
        }
        // A multi-year contract cannot age out of the rolling history before
        // its vote, including a withdrawal still under a no-refiling period.
        while (goals.Count > 21)
        {
            var oldest = goals.First(g => g.Status != "open" && g.Deadline <= world.Date);
            goals.Remove(oldest);
        }
        return office with { Leader = leader, Goals = goals.ToImmutable(), NextCommitment = nextCommitment };
    }
}
