using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("DEU")]
    [InlineData("ESP")]
    public void StationSuccessionSeparatesInheritedBasesFromReturningGuestsAndRepairsEarlierSaves(string country)
    {
        var world = February.Value;
        var state = world.Security!;
        var book = state.Stations!;
        var parent = Scenario.Countries.Single(c => c.Id == country);
        var original = book.Sites.Where(s => s.Country == country && s.Host == country &&
            s.Branch == MilitaryBranch.Land && s.Permanent > 0)
            .OrderByDescending(s => book.Agreements.Any(a => a.Region == s.Region)).ThenByDescending(s => s.Permanent).First();
        var date = world.Date.AddDays(1);
        var successor = new Independence("TMP", "Test", "tmp", parent.Id, [original.Region], date);
        var oldLease = new StationAgreement("FRA", country, original.Region, world.Date.AddYears(-1), world.Date.AddYears(1),
            "Agreement", null, 65, 0, world.Date, "Expired");
        var liveLease = oldLease with { Guest = "BEL", Ended = null, Reason = null, FeeUsd = 2 };
        var opening = state with { Stations = book with { Agreements = [.. book.Agreements, oldLease, liveLease] } };
        var divided = MilitarySuccession.Divide(opening, Scenario.Security!, parent, successor, .12, 0, out _);
        var revised = Scenario.At(world with { Constitution = new([], [successor], []) });
        var calendar = new StationCalendar(revised);
        var first = calendar.Reconcile(divided, date);
        var sites = first.Stations!;
        var inherited = Assert.Single(sites.Sites, s => s.Region == original.Region && s.Country == successor.Id &&
            s.Branch == original.Branch);
        Assert.Equal($"TMP/{original.Region}/Land", inherited.Id);
        Assert.Equal(successor.Id, inherited.Host);
        Assert.Equal(original.History[0], inherited.History[0]);
        Assert.Equal(original.Capacity, inherited.Capacity);
        Assert.Equal(oldLease, sites.Agreements[^2]);
        Assert.Equal(date, sites.Agreements[^1].Ended);
        Assert.Equal(0, sites.Agreements[^1].FeeUsd);
        foreach (var guest in book.Sites.Where(s => s.Region == original.Region && s.Country != country))
            Assert.Equal(successor.Id, Assert.Single(sites.Sites, s => s.Id == guest.Id).Host);

        // A unit from the former sovereign now arrives as a visitor.
        var force = first.Defense.Single(f => f.CountryId == country);
        var roster = ArmyFormations.For(force.Composition!);
        var unit = roster.First(g => g.Branch == original.Branch && g.Home != original.Region && g.Mission == null);
        var arrival = date.AddDays(1);
        var moved = force with
        {
            Composition = ArmyFormations.Apply(force.Composition!,
            roster.Replace(unit, unit with { RegionId = original.Region }), arrival)
        };
        var visiting = calendar.Reconcile(first with { Defense = first.Defense.Replace(force, moved) }, arrival);
        var register = visiting.Stations!;
        var temporary = Assert.Single(register.Sites, s => s.Id == original.Id);
        Assert.Equal(country, temporary.Country);
        Assert.Equal(successor.Id, temporary.Host);
        Assert.Equal(unit.Personnel, temporary.Temporary);
        Assert.Equal(inherited, Assert.Single(register.Sites, s => s.Id == inherited.Id));

        // Old snapshots can have a stale inherited ID, a newer account for
        // the same building and a legitimate visitor under the original ID.
        var savedOn = arrival.AddDays(1);
        var current = inherited with { History = [new(savedOn, "Active", inherited.Permanent + inherited.Temporary)] };
        var stale = inherited with { Id = original.Id };
        foreach (var copy in new[] { register.Sites.Replace(inherited, stale),
            register.Sites.Replace(inherited, stale).Add(current), register.Sites.Replace(inherited, current).Add(stale) })
        {
            var legacy = visiting with { Stations = register with { Sites = copy } };
            var restored = calendar.RestoreSites(legacy, savedOn);
            var fixedSites = restored.Stations!.Sites;
            Assert.Equal(register.Sites.Length, fixedSites.Length);
            Assert.Equal(temporary, Assert.Single(fixedSites, s => s.Id == original.Id));
            var repaired = Assert.Single(fixedSites, s => s.Id == inherited.Id);
            Assert.Equal(original.History[0], repaired.History[0]);
            Assert.Equal(inherited.Permanent + inherited.Temporary, repaired.Permanent + repaired.Temporary);
            Assert.Same(restored, calendar.RestoreSites(restored, savedOn));
            var countries = world.Countries.ToDictionary(c => c.Id);
            countries.Add(successor.Id, countries[country] with { Id = successor.Id });
            for (var month = 1; month <= 2; month++)
            {
                restored = calendar.Update(restored, countries, world.Date.AddMonths(month));
                var updated = restored.Stations!.Sites;
                Assert.Equal(updated.Length, updated.DistinctBy(s => s.Id).Count());
                Assert.Equal(temporary.Temporary, Assert.Single(updated, s => s.Id == original.Id).Temporary);
                Assert.Single(updated, s => s.Id == inherited.Id);
            }
        }
        Assert.Equal(country, Assert.Single(book.Sites, s => s.Id == original.Id).Country);
    }
}
