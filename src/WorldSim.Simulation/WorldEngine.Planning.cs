using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState CloseNationalPlans(WorldState opening, WorldState world)
    {
        var countries = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var previous = opening.Countries.ToDictionary(c => c.Id);
        var current = world.Countries.ToDictionary(c => c.Id);
        var investments = IndustrialCapital.Allocate(world, current);
        var enemies = WarCoalition.HostilePairs(world.Security);
        var treaties = DefensePact.Current(_scenario.History, world.Security)
            .Where(t => DefensePact.Covers(t) && t.Since <= world.Date).ToArray();
        var support = world.Countries.SelectMany(c => (c.Progress?.Finance.Programs ?? [])
            .Select(p => (p.Recipient, c.Id, Aid: p.GrantUsd + p.DisbursedUsd))).ToLookup(x => x.Recipient);
        var defense = (world.Security?.Defense ?? []).ToDictionary(f => f.CountryId);
        var claims = world.Countries.SelectMany(c => (c.Progress?.Finance.Programs ?? [])
            .Where(p => p.OutstandingUsd > 0).Select(p => (p.Recipient, Debt: ProductionRisks.Claim(c.Id, p))))
            .ToLookup(x => x.Recipient, x => x.Debt);
        var commitments = (world.Security?.Disputes ?? []).SelectMany(d => d.Councils ?? [])
            .Where(s => s.Activated && s.On > opening.Date.AddMonths(-1).AddDays(1) && s.On <= world.Date)
            .SelectMany(s => s.Decisions).ToLookup(x => x.CountryId);
        var threats = (world.Security?.Disputes ?? []).Where(d => d.PeaceOn == null)
            .SelectMany(d => d.SideA == d.SideB ? new[] { (d.SideA, d) } : new[] { (d.SideA, d), (d.SideB, d) })
            .ToLookup(x => x.Item1, x => x.d);
        var wars = (world.Security?.Disputes ?? []).Where(d => d.WarSince != null && d.PeaceOn == null).ToArray();
        // Compare value-added shares in one currency, independent of country ordering.
        var shares = new Dictionary<string, double>();
        var total = 0d;
        foreach (var (i, c) in world.Countries.Index())
        {
            var rate = world.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            foreach (var sector in c.EconomyReport?.Industries ?? [])
            {
                var value = Math.Max(0, sector.ValueAdded) / rate;
                shares[sector.Name] = shares.GetValueOrDefault(sector.Name) + value;
                total += value;
            }
        }
        foreach (var name in shares.Keys) shares[name] /= Math.Max(.001, total);
        foreach (var (i, c) in world.Countries.Index())
        {
            if (c is not { Institutions.HasState: true, Development: not null, EconomyReport: not null, Progress: { } progress } ||
                !previous.TryGetValue(c.Id, out var before)) continue;
            var conversion = defense.GetValueOrDefault(c.Id)?.Stores?.Conversion ?? 0;
            var course = NationalPlanning.Close(before, c, world.Date, wars.Any(w => w.Involves(c.Id)),
                conversion, shares, previous, events, world.Security == null ? null : IntelligenceCalendar.Service(world.Security, c.Id));
            var prior = before.Progress?.Review;
            var policy = NationalReviewModel.Plan(c, course, prior?.Strategy, world.Date);
            var year = NationalReviewModel.Year(c, prior, world.Date, wars.Any(w => w.Involves(c.Id)));
            var closing = year.Months == 12 && world.Date.Month == 1;
            var annual = closing ? year : prior?.Annual;
            var preceding = prior?.Annual?.Year == year.Year - 1;
            var allies = treaties.Where(t => t.Recipients.Contains(c.Id)).SelectMany(t => t.Providers).Distinct();
            var partners = NationalReviewModel.Partners(c, current, allies, support[c.Id].Select(x => (x.Id, x.Aid)), enemies);
            var sectors = investments[c.Id];
            var branches = c.EconomyReport.Industries;
            var efficiency = sectors.Select((s, j) => s.Efficiency * Math.Max(0, branches[j].ValueAdded)).Sum() /
                Math.Max(.001, branches.Sum(b => Math.Max(0, b.ValueAdded)));
            // Only part of a branch's efficiency gain reaches aggregate output.
            // Domestic diffusion needs workers with the relevant skills and inputs.
            efficiency *= c.Development.InputCoverage * (.2 + .55 * c.Development.Education);
            var b = c.Budget;
            var fx = c.EconomyReport.External;
            var review = new NationalReview(policy, sectors, efficiency, partners, year, annual,
                b?.NewBorrowing ?? 0, b?.PrincipalRepaid ?? 0, c.ForeignPrincipal?.Revaluation ?? 0, b?.DebtRelief ?? 0,
                fx.ImportsUsd > 0 ? fx.ReservesUsd / fx.ImportsUsd : 0, fx.BufferMonths)
            {
                PriorExports = closing ? preceding ? prior?.Annual?.Exports : null : prior?.PriorExports,
                EarlierExports = closing ? preceding ? prior?.PriorExports : null : prior?.EarlierExports,
                Affairs = StrategicReview.Close(c, course, partners, previous, world.Date, threats[c.Id],
                    [.. claims[c.Id]], commitments[c.Id], events),
                Network = SectorNetwork.Close(prior?.Network, branches, fx.Other?.InputCoverage ?? c.Development.InputCoverage,
                    c.Development.Observation.PriceIndex, c.Development.Education, NationalPlanning.Stress(c.EconomyReport),
                    Parameters(world.Date.AddMonths(-1)))
            };
            countries[i] = c with { Progress = progress with { Course = course, Review = review } };
        }
        return StrategicDiplomacy.Memberships(_scenario, world with { Countries = countries.MoveToImmutable(), Events = events.ToImmutable() });
    }
}
