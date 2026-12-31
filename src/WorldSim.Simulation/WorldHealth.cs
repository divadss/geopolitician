using WorldSim.Core;

namespace WorldSim.Simulation;

// Only accounting impossibilities abort a step. Unusual but possible outcomes
// (hyperinflation, sovereign default, population shocks) belong in the audit.
public static class WorldHealth
{
    public static void Validate(WorldState world)
    {
        void Nonnegative(double v, string id, string field)
        {
            if (!double.IsFinite(v) || v < -1e-8)
                throw new InvalidDataException($"{world.Date:yyyy-MM-dd} {id} {field}={v:R}");
        }
        void Range(double v, double upper, string id, string field)
        {
            Nonnegative(v, id, field);
            if (v > upper + 1e-8) throw new InvalidDataException($"{world.Date:yyyy-MM-dd} {id} {field}={v:R}");
        }
        void Balance(double supply, double use, string id, string field)
        {
            if (!double.IsFinite(supply) || !double.IsFinite(use) ||
                Math.Abs(supply - use) > 1e-8 * Math.Max(1, Math.Max(Math.Abs(supply), Math.Abs(use))))
                throw new InvalidDataException($"{world.Date:yyyy-MM-dd} {id} {field} {supply:R} != {use:R}");
        }
        // Only migration is zero-sum. Player changes and natural population
        // change have separate ledgers and must not enter this balance.
        long net = 0;
        foreach (var m in world.Migration?.Regions ?? [])
        {
            Nonnegative(m.TotalArrivals, m.RegionId, nameof(m.TotalArrivals));
            Nonnegative(m.TotalDepartures, m.RegionId, nameof(m.TotalDepartures));
            net = checked(net + m.TotalArrivals - m.TotalDepartures);
        }
        if (net != 0) throw new InvalidDataException($"{world.Date:yyyy-MM-dd} world net migration {net}");
        foreach (var v in world.Security?.VitalBalances ?? [])
        {
            Nonnegative(v.TotalBirths, v.RegionId, nameof(v.TotalBirths));
            Nonnegative(v.TotalOrdinaryDeaths, v.RegionId, nameof(v.TotalOrdinaryDeaths));
        }
        if (world.Power is { } power)
        {
            foreach (var (id, book) in power.Countries)
            {
                foreach (var fuel in book.Fuels)
                {
                    Nonnegative(fuel.Closing, id, nameof(fuel.Closing));
                    Balance(fuel.Opening + fuel.Production + fuel.Imports,
                        fuel.Used + fuel.Exports + fuel.Closing, id, "fuel");
                }
                Balance(book.Generation + book.Imports + book.Storage.Sum(s => s.Discharge),
                    book.Used + book.Lost + book.Spill + book.Exports + book.Storage.Sum(s => s.Charge), id, "power");
            }
        }
        foreach (var r in world.Regions)
        {
            Nonnegative(r.RealOutput, r.Id, nameof(r.RealOutput));
            Nonnegative(r.NominalOutput, r.Id, nameof(r.NominalOutput));
            Range(r.Employment, 1, r.Id, nameof(r.Employment));
            Range(r.Satisfaction, 100, r.Id, nameof(r.Satisfaction));
            if (r.District?.Recovery is { } gap)
            {
                if (gap.Cohorts.Length != LearningRecovery.Grades || gap.QuietMonths is < 0 or > 120)
                    throw new InvalidDataException($"Invalid education ledger for {r.Id} at {world.Date}.");
                Range(gap.Missed, 1, r.Id, "missed instruction");
                Range(gap.CaughtUp, 1, r.Id, "make-up instruction");
                Range(gap.Insecurity, 1, r.Id, "insecurity");
                Range(gap.WorkerGap, 144, r.Id, "working-age learning gap");
                double total = 0;
                foreach (var months in gap.Cohorts)
                {
                    Range(months, 144, r.Id, "pupil cohort gap");
                    total += months;
                }
                Balance(total, gap.PupilGap * LearningRecovery.Grades, r.Id, "pupil learning gap");
            }
            if (!double.IsFinite(r.PriceIndex) || r.PriceIndex <= 0)
                throw new InvalidDataException($"{world.Date:yyyy-MM-dd} {r.Id} PriceIndex={r.PriceIndex:R}");
        }
        if (world.International is { } review)
        {
            var regions = new HashSet<string>();
            foreach (var f in review.Factions)
            {
                if (!regions.Add(f.Region)) throw new InvalidDataException($"Duplicate faction claim in {f.Region}");
                Range(f.Control, 1, f.Host, nameof(f.Control));
                Range(f.Defection, 1, f.Host, nameof(f.Defection));
            }
            foreach (var mission in review.Missions)
            {
                Nonnegative(mission.Personnel, mission.Host, nameof(mission.Personnel));
                Nonnegative(mission.CostUsd, mission.Host, nameof(mission.CostUsd));
                Range(mission.OperationsUsd, mission.CostUsd, mission.Host, nameof(mission.OperationsUsd));
            }
        }
        foreach (var c in world.Countries)
        {
            Range(c.GovernmentSupport, 100, c.Id, nameof(c.GovernmentSupport));
            Nonnegative(c.Debt, c.Id, nameof(c.Debt));
            if (c.Development?.Observation is { } o)
            {
                Nonnegative(o.Population, c.Id, nameof(o.Population));
                Nonnegative(o.Births, c.Id, nameof(o.Births));
                Nonnegative(o.Deaths, c.Id, nameof(o.Deaths));
            }
            if (c.Progress?.History is { Current: var period } history)
            {
                if (period.Through >= world.Date || period.Months is < 1 or > 12 ||
                    history.Years.Length > DevelopmentLedger.RetainedYears ||
                    period.Population != period.OpeningPopulation + period.Births - period.Deaths +
                        period.NetMigration + period.TerritoryChange + period.OtherChange)
                    throw new InvalidDataException($"Invalid annual population account for {c.Id} at {world.Date}.");
                Nonnegative(period.Turned15, c.Id, nameof(period.Turned15));
                Nonnegative(period.Turned65, c.Id, nameof(period.Turned65));
                Range(period.TechnologyShare, 1, c.Id, nameof(period.TechnologyShare));
                Range(period.PupilGap, 144, c.Id, nameof(period.PupilGap));
                Range(period.WorkerGap, 144, c.Id, nameof(period.WorkerGap));
                Range(period.WorkingAge + period.Seniors, period.Population, c.Id, "population by age");
            }
            if (c.EconomyReport is not { } r) continue;
            if (r.Merchandise is { } trade)
            {
                double imports = 0, exports = 0, charges = 0;
                foreach (var p in trade.Products)
                {
                    Balance(p.Opening + p.Output + p.Received, p.Stock + p.Sold + p.Used + p.Waste, c.Id, p.Id);
                    Range(p.ForeignStock, p.Stock, c.Id, nameof(p.ForeignStock));
                    Range(p.Concentration, 1, c.Id, nameof(p.Concentration));
                    Nonnegative(p.Price, c.Id, nameof(p.Price));
                    imports += p.Imports;
                    exports += p.Exports;
                    charges += p.Freight + p.Duty;
                }
                Balance(imports, r.External.Other?.Purchases ?? 0, c.Id, "merchandise invoices");
                Balance(exports, r.External.Other?.Sales ?? 0, c.Id, "merchandise sales");
                Balance(imports + charges, r.External.Other?.Orders?.MatchedUsd ?? 0, c.Id, "landed merchandise cost");
                Range(imports + charges, r.External.Other?.Orders?.ApprovedUsd ?? 0, c.Id, "merchandise budget");
            }
            if (r.External.FrozenUsd is { } frozen) Range(frozen, r.External.ReservesUsd, c.Id, nameof(r.External.FrozenUsd));
            Nonnegative(r.Treasury.DebtRatio, c.Id, nameof(r.Treasury.DebtRatio));
            foreach (var group in r.Households.Groups)
            {
                Nonnegative(group.Savings, c.Id, nameof(group.Savings));
                Nonnegative(group.Debt, c.Id, nameof(group.Debt));
            }
        }
        foreach (var t in world.Technology?.Countries ?? [])
        {
            Nonnegative(t.Knowledge.Industry, t.CountryId, "industrial knowledge");
            Nonnegative(t.Knowledge.Services, t.CountryId, "services knowledge");
            if (t.Research is not { } research) continue;
            Nonnegative(research.LatestFunding, t.CountryId, "research funding");
            Nonnegative(t.FundedResearch, t.CountryId, "total research");
            Range(research.PublicResearch, t.FundedResearch, t.CountryId, "government research");
            if (research.Months is < 0 or > 11 || research.ReportedMonths > research.Months ||
                research.UnpaidShare is < 0 or > 1 || !double.IsFinite(research.UnpaidShare))
                throw new InvalidDataException($"Invalid research ledger for {t.CountryId} at {world.Date}.");
        }
        foreach (var c in world.Currencies)
            if (!double.IsFinite(c.UnitsPerDollar) || c.UnitsPerDollar <= 0)
                throw new InvalidDataException($"{world.Date:yyyy-MM-dd} {c.Id} UnitsPerDollar={c.UnitsPerDollar:R}");
    }
}
