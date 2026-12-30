using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private sealed class LabourPool
    {
        public double Jobs, Payroll, Liquid, Earnings, TransferDemand, ExpectedReceipts, HouseholdSpending;
        public long Temporary, Abroad, Incoming, Outgoing, Foreign;
        public double Received, Paid, NetWages;
        public double Wage => Jobs > 0 ? Payroll / Jobs : 0;
    }

    private void SettleLabourMobility(WorldState opening, WorldState world, CrossBorder[] accounts,
        int[] owners, CommunitySettlement communities)
    {
        var countries = world.Countries;
        var pools = countries.Select(_ => new LabourPool()).ToArray();
        bool Active(int i) => countries[i].Development?.Observation.Population > 0 && countries[i].Institutions?.UsesMoney != false;
        foreach (var (r, region) in world.Regions.Index())
        {
            if (region.Accounts is not { } a || !Active(owners[r])) continue;
            var pool = pools[owners[r]];
            var quote = opening.Currencies[_regionCurrencies[r]].UnitsPerDollar;
            pool.Jobs += a.Production.Industry.Jobs + a.Production.Services.Jobs;
            pool.Payroll += (a.Production.Industry.Wages + a.Production.Services.Wages) / quote;
            pool.HouseholdSpending += Math.Max(0, a.Expenditure.HouseholdConsumption) / quote;
            pool.Liquid += Math.Max(0, Math.Min(a.HouseholdSavings, a.HouseholdIncome)) / quote;
        }

        // Residents abroad send part of their earnings repeatedly, even in a month
        // without any migration. Returning households settle their savings separately.
        var transfers = new List<(int Home, int Host, double Amount)>();
        foreach (var (home, links) in communities.Links.Index())
            foreach (var link in links)
            {
                var host = _countryIndex[link.Host];
                if (link.Residents == 0 || !Active(host) || !Active(home)) continue;
                var source = countries[home];
                var destination = countries[host];
                var pool = pools[host];
                pool.Foreign += link.Residents;
                pool.Temporary += link.TemporaryWorkers;
                pools[home].Abroad += link.TemporaryWorkers;
                var access = Math.Min(source.Access?.FinancialAccess ?? 1, destination.Access?.FinancialAccess ?? 1);
                if (access <= 0 || communities.Wars.Contains(BilateralDiplomacy.Key(source.Id, link.Host))) continue;
                var settled = link.Residents - link.TemporaryWorkers - link.PendingReturns;
                var employed = (settled - .38 * Math.Min(settled, link.Integrating)) * .45 * destination.Development!.Observation.Employment;
                var wage = pool.Wage * WorkPermits.WageRatio(link.Host);
                var earnings = wage * (employed + link.TemporaryWorkers);
                var amount = wage * (employed * .075 + link.TemporaryWorkers * .31) * access;
                pool.Earnings += earnings;
                pool.TransferDemand += amount;
                pools[home].ExpectedReceipts += amount;
                transfers.Add((home, host, amount));
            }

        // Resolve current owners of land, ferry and fixed-link corridors,
        // collapse reciprocal edges and avoid counting a border district's jobs twice.
        var borders = new HashSet<(int From, int To)>();
        var demand = new List<(int From, int To, double Workers)>();
        var requested = new double[owners.Length];
        var offered = new double[owners.Length];
        var interest = new double[pools.Length];
        var departures = new double[pools.Length];
        var newCommuters = new List<(int From, int To, double Weight, double Spare)>();
        var month = world.Date.AddMonths(-1);
        var firstPermits = _scenario.Civil is { } data && month.Year is 2000 or 2001
            ? data.Permits[month.Year - 1999] / 12d : 0;
        var crossings = Exposure.LandCrossings(_scenario);
        if (_scenario.Id == "world-2000")
            crossings = crossings.Append(("SE-M", "DK-84")).Append(("SE-K", "DK-84")).Append(("DK-81", "NO-10"));
        foreach (var edge in crossings)
        {
            if (!_regionIndex.TryGetValue(edge.From, out var from)
                || !_regionIndex.TryGetValue(edge.To, out var to)) continue;
            if (pools[owners[from]].Wage > pools[owners[to]].Wage) (from, to) = (to, from);
            var home = owners[from];
            var host = owners[to];
            if (home == host || !borders.Add((from, to)) || pools[home].Wage <= 0 || pools[host].Wage <= pools[home].Wage) continue;
            var source = countries[home];
            var destination = countries[host];
            if (source.TravelAccess?.Exit >= .9 || destination.TravelAccess?.Entry >= .9 ||
                communities.Wars.Contains(BilateralDiplomacy.Key(source.Id, destination.Id))) continue;
            var affinity = source.TravelAccess is null && destination.TravelAccess is null ? 0 :
                AccessModel.Affinity(_scenario, world, source.Id, destination.Id);
            var labourAccess = OrganizationPolicy.LabourAccess(opening, source.Id, destination.Id);
            var openBorder = opening.Europe?.OpenBorder(source.Id, destination.Id) == true;
            var permission = AccessModel.Permission(source.TravelAccess, destination.TravelAccess, false, affinity, labourAccess, openBorder);
            permission *= Math.Min(CivilRelations.Access(source, destination.Id), CivilRelations.Access(destination, source.Id));
            var attraction = Math.Clamp(1 - pools[home].Wage / pools[host].Wage, 0, .8);
            var origin = world.Regions[from].Accounts!;
            var target = world.Regions[to].Accounts!;
            if (destination.Id == "CHE")
            {
                var pay = (target.Production.Industry.Wages + target.Production.Services.Wages) /
                    Math.Max(1, target.Production.Industry.Jobs + target.Production.Services.Jobs) /
                    opening.Currencies[_regionCurrencies[to]].UnitsPerDollar;
                attraction = Math.Clamp(1 - pools[home].Wage / Math.Max(1e-10, pay), 0, .8);
            }
            var workers = origin.LaborForce ?? 0;
            var jobs = target.Production.Industry.Jobs + target.Production.Services.Jobs;
            // Small employment centres draw on much larger neighbouring populations.
            var hub = destination.Id is "LUX" or "LIE" or "MCO" or "SMR" or "VAT";
            var vacancies = Math.Clamp(world.Regions[to].Employment - .75, 0, .25) * 4;
            var applicants = workers * (hub ? .09 : .009) * attraction *
                (labourAccess ? 1.15 : 1) * (openBorder ? 1.10 : 1);
            var positions = jobs * (hub ? .24 : .012) * vacancies;
            // Approximate opening commuter corridors. The later payroll, job and household caps still apply.
            var corridor = (source.Id, destination.Id) switch
            {
                ("PSX", "ISR") => 10d,
                ("MYS", "SGP") => 5,
                ("MEX", "USA") => 2.2,
                ("FRA" or "ITA" or "DEU" or "AUT", "CHE") => 4.8 * AlpineEconomy.Access(_regions[to].Id, month, world.Regions[to]),
                _ => 1
            };
            corridor *= NorthSeaEconomy.Crossing(_regions[from].Id, _regions[to].Id, month);
            var count = Math.Min(applicants, positions) * corridor * permission;
            if (firstPermits > 0 && source.Id == "CZE" && destination.Id == "DEU" && !labourAccess &&
                applicants > 0 && positions > applicants && permission > 0)
                newCommuters.Add((from, to, applicants, (positions - applicants) * permission));
            if (count < 1) continue;
            demand.Add((from, to, count));
            requested[from] += count;
            offered[to] += count;
            interest[host] += count;
            departures[home] += count;
        }

        // The register counts first permits, not the existing commuter stock.
        // Offer one month's new entrants across eligible land crossings, subject
        // to the same job, wage and home labour limits as continuing workers.
        var totalWeight = newCommuters.Sum(c => c.Weight);
        foreach (var route in newCommuters)
        {
            var count = Math.Min(route.Spare, firstPermits * route.Weight / totalWeight);
            if (count < 1) continue;
            demand.Add((route.From, route.To, count));
            requested[route.From] += count;
            offered[route.To] += count;
            interest[owners[route.To]] += count;
            departures[owners[route.From]] += count;
        }

        static double Scale(double available, double wanted) => wanted <= 0 ? 1 : Math.Clamp(available / wanted, 0, 1);
        foreach (var (from, to, workers) in demand)
        {
            var home = owners[from];
            var host = owners[to];
            var payer = pools[host];
            var recipient = pools[home];
            var regional = world.Regions[to].Accounts!.Production;
            var localJobs = regional.Industry.Jobs + regional.Services.Jobs;
            var limit = countries[home].Id == "PSX" && countries[host].Id == "ISR" ? .22 : .08;
            var supply = Math.Min(Scale(limit * (world.Regions[from].Accounts!.LaborForce ?? 0), requested[from]),
                Scale(recipient.Jobs - recipient.Temporary, departures[home]));
            var hiring = Math.Min(Scale(.55 * localJobs, offered[to]), Scale(payer.Jobs - payer.Temporary, interest[host]));
            var funded = Scale(payer.Liquid, interest[host] * payer.Wage + payer.TransferDemand);
            var count = (long)Math.Floor(workers * Math.Min(Math.Min(supply, hiring), funded));
            var amount = count * payer.Wage;
            payer.Incoming += count;
            recipient.Outgoing += count;
            payer.NetWages -= amount;
            recipient.NetWages += amount;
            accounts[home].Income += amount;
            accounts[host].Income -= amount;
        }
        foreach (var (home, host, requestedAmount) in transfers)
        {
            var pool = pools[host];
            // Wages already assigned to non-residents cannot generate remittances.
            var remaining = pool.Payroll - pool.Wage * pool.Incoming;
            var funded = Scale(pool.Liquid - pool.Incoming * pool.Wage, pool.TransferDemand);
            var recipient = pools[home];
            var output = countries[home].Development!.Observation.NominalOutputUsd;
            var accepted = RemittanceShare(recipient.ExpectedReceipts, recipient.HouseholdSpending, output);
            var amount = requestedAmount * accepted * Math.Min(funded, Scale(remaining, pool.Earnings));
            pool.Paid += amount;
            pools[home].Received += amount;
            accounts[home].Transfers += amount;
            accounts[host].Transfers -= amount;
        }
        foreach (var (i, p) in pools.Index())
        {
            accounts[i].ForeignResidents = p.Foreign;
            accounts[i].Mobility = new(p.Temporary, p.Abroad, communities.Issued[i], communities.Expired[i],
                p.Incoming, p.Outgoing, p.Received, p.Paid, p.NetWages);
        }
    }

    // Local consumption at current prices proxies the cost of supporting resident
    // households. At high inflows extra earnings are increasingly retained abroad.
    // The value and slope join continuously at half the estimated ceiling.
    internal static double RemittanceShare(double offered, double spending, double output)
    {
        var half = .5 * Math.Min(.5 * spending, .30 * output);
        if (offered <= half) return 1;
        var ratio = Math.Clamp(half / offered, 0, 1);
        return ratio * (2 - ratio);
    }
}
