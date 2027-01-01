using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct TourismAllocation(TourismAccounts Accounts, double VisitorServiceUnits, double PassengerServiceUnits);
internal sealed record TourismSettlement(TourismAllocation?[] Regions, TourismState State);

internal sealed class TourismMarket
{
    private const double PerMillion = 1_000_000;
    private readonly TourismDefinition _definition;
    private readonly IReadOnlyDictionary<string, int> _gateway;
    private readonly Scenario _scenario;
    private readonly Dictionary<string, AccessState?> _openingControls;
    private readonly (int Index, TourismDestination Settings)[] _destinations;
    private readonly Route[] _routes;
    private readonly TourismCalibration[] _regions;
    private readonly long[] _scenarioPopulation;

    public TourismMarket(Scenario scenario, TourismDefinition definition, IReadOnlyDictionary<string, int> regionIndex)
    {
        _gateway = regionIndex;
        _definition = definition;
        _scenarioPopulation = [.. scenario.Countries.SelectMany(c => c.Regions.Select(r => r.Population))];
        _scenario = scenario;
        _openingControls = scenario.Countries.ToDictionary(c => c.Id, AccessState.Open);
        _modeled = scenario.GlobalCalibration;
        var currencies = scenario.Currencies.Select((currency, index) => (currency.Id, index)).ToDictionary();
        _regions = [.. scenario.Countries.SelectMany(country =>
        {
            var currency = currencies[country.CurrencyId];
            return country.Regions.Select(region => new TourismCalibration(country.Id, currency,
                scenario.Currencies[currency].UnitsPerDollar, region.MonthlyOutputMillions,
                country.IncomeTaxRate, country.SalesTaxRate, country.Fiscal?.PayrollContributionRate ?? 0,
                region.Labor?.WageMultiplier ?? 1, scenario.GlobalCalibration ? country.Fiscal?.CivilPurchasesShare : null));
        })];
        var destinations = definition.Destinations.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        _destinations = [.. definition.Destinations.Select(item => (regionIndex[item.RegionId], item))];
        _routes = [.. definition.Links.Select(link =>
        {
            var from = regionIndex[link.FromRegionId];
            var to = regionIndex[link.ToRegionId];
            var operatorIndex = link.OperatorRegionId is { } provider ? regionIndex[provider] : from;
            return new Route(link, from, to, operatorIndex, destinations[link.ToRegionId], _regions[from].CountryId != _regions[to].CountryId,
                _regions[from].CountryId != _regions[operatorIndex].CountryId);
        })];
    }

    internal PassengerRestriction[] Restrictions(WorldState world, DateOnly month)
    {
        if (_definition.Restriction?.Month == month) return [_definition.Restriction];
        if (!_modeled) return [];
        return [.. _routes.Where(r => r.Link.MonthlyCapacity > 0)
            .Select(r => new PassengerRestriction(r.Link.FromRegionId, r.Link.ToRegionId, month,
                RegionalDisruption.Travel(world.Regions[r.To])))
            .Where(x => x.LostShare > 0).DistinctBy(x => (x.FromRegionId, x.ToRegionId))];
    }

    private readonly bool _modeled;

    private readonly struct Scratch(int size) : IDisposable
    {
        public readonly double[] Data = System.Buffers.ArrayPool<double>.Shared.Rent(size);
        public void Dispose() => System.Buffers.ArrayPool<double>.Shared.Return(Data);
    }

    public TourismSettlement Close(WorldState world, DateOnly month, ReadOnlySpan<double> serviceCapacity,
        ReadOnlySpan<double> availableFunding, bool restrictionEnabled, CivilTransportNetwork.TerminalMonth? terminals = null,
        bool recordTerminals = true, RandomEventMonth? randomEvents = null, PassengerRestriction[]? restrictions = null)
    {
        var losses = restrictionEnabled ? (restrictions ?? Restrictions(world, month))
            .ToDictionary(r => (r.FromRegionId, r.ToRegionId), r => r.LostShare) : null;
        var regionCount = _regions.Length;
        using var scratch = new Scratch(checked(6 * regionCount + _routes.Length));
        var data = scratch.Data.AsSpan();
        data.Clear();
        var budgets = data[..regionCount];
        var bedCapacity = new long[regionCount];
        var plannedBedNights = data.Slice(1 * regionCount, regionCount);
        var plannedServices = data.Slice(2 * regionCount, regionCount);
        var plannedSpending = data.Slice(3 * regionCount, regionCount);
        var reservedVisitorServices = data.Slice(4 * regionCount, regionCount);
        var plannedPassengerServices = data.Slice(5 * regionCount, regionCount);
        var results = new TourismTotals[regionCount];
        var days = DateTime.DaysInMonth(month.Year, month.Month);

        foreach (var (index, settings) in _destinations)
        {
            var factor = world.Security?.PlayerEffects?.GetValueOrDefault(settings.RegionId)?.Beds ?? 1;
            bedCapacity[index] = (long)Math.Round((long)settings.Beds * days * factor);
            results[index].Participates = true;
        }

        for (var index = 0; index < regionCount; index++)
        {
            var income = PreviousIncome(world.Regions[index], _regions[index]);
            budgets[index] = Math.Min(availableFunding[index], income * (_modeled ? .105 : .06)) / Exchange(world, index);
        }

        var controls = world.Countries.Where(c => c.TravelAccess != null).ToDictionary(c => c.Id, c => c.TravelAccess);
        var requests = new Booking[_routes.Length];
        var nations = world.Countries.ToDictionary(c => c.Id);
        double SalesTax(int index)
        {
            var c = nations[_regions[index].CountryId];
            var compliance = c.PublicAccounts?.Law.Taxes is { } s
                ? PublicRevenue.Collection(c, PublicRevenue.Capacity(c, s)) : Economy.TaxCollection;
            return c.SalesRate(_regions[index].SalesTax) * compliance *
                (1 - ContractReforms.Share(c, world.Regions[index].Id));
        }
        var hosting = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var country in world.Countries)
            if (country.PublicAffairs?.Archive is { IsEmpty: false } archive && archive[^1] is
                { Status: "completed", Closed: { } closed, Kind: not ("techPark" or "scienceCentre") } eventHost &&
                month.DayNumber - closed.DayNumber is >= 0 and < 90)
                hosting[eventHost.Region] = eventHost.Kind switch { "games" => .30, "summit" => .04, _ => .15 };
        var alternatives = new Dictionary<(string, string), (double Lost, double Open)>();
        var permissions = data.Slice(6 * regionCount, _routes.Length);
        if (_modeled)
            foreach (var (i, route) in _routes.Index())
            {
                if (!route.CrossBorder) continue;
                var purpose = route.Link.Purpose ?? "Other";
                var target = nations[_regions[route.To].CountryId];
                var origin = nations[_regions[route.From].CountryId];
                var fear = Math.Max(target.Society?.Civic?.ReputationLoss ?? 0,
                    world.Regions[route.To].Community?.Resilience?.Risk ?? 0);
                var sensitivity = purpose switch { "Business" => .66, "Pilgrimage" => .95, "Culture" => 1.16, _ => 1.4 };
                var instability = Math.Max(0, .55 - (target.Politics?.Power.Stability ?? 65) / 100);
                var access = Math.Min(CivilRelations.Access(origin, target.Id), CivilRelations.Access(target, origin.Id));
                var place = world.Regions[route.To];
                var congestion = RegionalBalance.Congestion(place, _scenarioPopulation[route.To]);
                var expense = ServicePrice(place) * _regions[route.To].ReferenceExchangeRate / Exchange(world, route.To);
                var scarcity = Math.Max(0, (place.Accounts?.Tourism?.Occupancy ?? 0) - .8);
                var friction = .22 * congestion + .35 * scarcity + .25 * Math.Clamp(expense - 1, 0, 1);
                permissions[i] = access * Math.Clamp(1 - sensitivity * (fear + friction) - .38 * instability, .02, 1);
                var key = (origin.Id, purpose);
                var prior = alternatives.GetValueOrDefault(key);
                var volume = (route.Link.AnnualOvernightDemand + route.Link.AnnualDayDemand) *
                    route.Destination.SeasonWeights[month.Month - 1];
                alternatives[key] = (prior.Lost + volume * (1 - permissions[i]), prior.Open + volume * permissions[i]);
            }
        for (var index = 0; index < requests.Length; index++)
        {
            var route = _routes[index];
            var link = route.Link;
            var price = ServicePrice(world.Regions[route.To]);
            var priceIndex = price * _regions[route.To].ReferenceExchangeRate / Exchange(world, route.To);
            var localPriceToUsd = priceIndex;
            // Domestic visitors use a mix of host stays and local lodging.
            // International expenditure per trip includes a different basket.
            if (_modeled && !route.CrossBorder && RegionalProfile.RegionalMarket(_regions[route.From].CountryId))
            {
                var origin = _regions[route.From];
                var monthly = ReferenceIncome(origin) * PerMillion /
                    (origin.ReferenceExchangeRate * Math.Max(1L, _scenarioPopulation[route.From]));
                localPriceToUsd *= Math.Clamp(.095 * monthly / Math.Max(1, route.Destination.OvernightSpendUsd), .08, .68);
            }
            var nightPriceUsd = route.Destination.OvernightSpendUsd * localPriceToUsd;
            var dayPriceUsd = route.Destination.DaySpendUsd * localPriceToUsd;
            var incomeRatio = PreviousIncome(world.Regions[route.From], _regions[route.From]) / ReferenceIncome(_regions[route.From]);
            var originPriceRatio = priceIndex * Exchange(world, route.From) / _regions[route.From].ReferenceExchangeRate;
            var demandFactor = Math.Clamp(incomeRatio / originPriceRatio, 0, 3) * route.Destination.SeasonWeights[month.Month - 1];

            if (link.Purpose == "Culture" && world.Regions[route.To].Recreation is { } venue)
                demandFactor *= Math.Clamp(1 + .006 * (venue.Culture - venue.OpeningCulture), .82, 1.18);
            if (hosting.Count != 0 && hosting.TryGetValue(world.Regions[route.To].Id, out var extra))
                demandFactor *= 1 + extra;
            demandFactor *= randomEvents?.Get("tourism", route.To).Factor ?? 1;
            if (_regions[route.From].CountryId != _regions[route.To].CountryId)
                demandFactor *= 1 - (world.Security?.NuclearAffairs?.MarketShock ?? 0);
            var from = _regions[route.From].CountryId;
            var to = _regions[route.To].CountryId;
            if (_modeled && route.CrossBorder)
            {
                if (IslandEconomy.For(to) is { } island)
                {
                    var community = world.Regions[route.To].Community;
                    var reef = community?.ReefHealth ?? .9;
                    var access = link.GatewayRegionId is { } via ? world.Regions[_gateway[via]].Community : community;
                    var transfer = access?.Resilience?.Congestion ?? 0;
                    if (link.GatewayRegionId is { } terminal)
                        demandFactor *= RegionalBalance.IslandTransfer(world.Regions[_gateway[terminal]], world.Regions[route.To]);
                    demandFactor *= Math.Clamp(1 + island.ReefDependence * (reef - .9)
                        - .2 * Math.Max(0, (community?.Stress ?? 0) - .2) - .22 * transfer, .2, 1.12);
                }
                var pool = alternatives[(from, link.Purpose ?? "Other")];
                demandFactor *= permissions[index] * (1 + Math.Min(.28, .55 * pool.Lost / Math.Max(1, pool.Open)));
            }
            var openBorder = from != to && !HomeRule.Applies(from, link.FromRegionId) &&
                !HomeRule.Applies(to, link.ToRegionId) && world.Europe?.OpenBorder(from, to) == true;
            if (openBorder) demandFactor *= 1.04;
            if (from != to)
                demandFactor *= 1 - .95 * Math.Max(nations[from].Exposure?.Restrictions ?? 0, nations[to].Exposure?.Restrictions ?? 0);
            if (from != to && (controls.ContainsKey(from) || controls.ContainsKey(to)))
            {
                var access = AccessModel.Permission(controls.GetValueOrDefault(from), controls.GetValueOrDefault(to),
                    false, AccessModel.Affinity(_scenario, world, from, to), openBorder: openBorder);
                if (_modeled && DrylandProfile.For(to) != null && Exposure.For(to).Arrivals > 0)
                {
                    // Border counts include opening entry and exit controls.
                    var initial = AccessModel.Permission(_openingControls.GetValueOrDefault(from),
                        _openingControls.GetValueOrDefault(to), false, 0);
                    access = Math.Min(1.6, access / Math.Max(.12, initial));
                }
                demandFactor *= access;
            }
            var overnight = link.AnnualOvernightDemand * demandFactor;
            var sameDay = link.AnnualDayDemand * demandFactor;
            var requested = overnight + sameDay;
            var loss = losses?.GetValueOrDefault((link.FromRegionId, link.ToRegionId)) ?? 0;
            var seats = world.Security?.PlayerEffects?.GetValueOrDefault(link.FromRegionId)?.Seats;
            var capacity = seats?.GetValueOrDefault(InterventionMarket.RouteKey(index, link), link.MonthlyCapacity) ?? link.MonthlyCapacity;
            var limit = (int)Math.Floor(capacity * (1 - loss));
            var capacityRatio = Fit(limit, requested);
            requests[index] = new(overnight * capacityRatio, sameDay * capacityRatio, requested, limit, nightPriceUsd, dayPriceUsd);
            plannedBedNights[route.To] += requests[index].Overnight * link.NightsPerStay;
            results[route.From].Participates = true;
        }

        for (var index = 0; index < requests.Length; index++)
        {
            var route = _routes[index];
            ref var booking = ref requests[index];
            booking = booking with
            {
                Overnight = booking.Overnight * Fit(bedCapacity[route.To], plannedBedNights[route.To])
            };
            plannedServices[route.To] += NetSpending(route, booking) * ServiceUnitsPerUsd(world, route.To);
        }

        for (var index = 0; index < requests.Length; index++)
        {
            var route = _routes[index];
            ref var booking = ref requests[index];
            var share = Fit(serviceCapacity[route.To] * route.Destination.VisitorServiceShare, plannedServices[route.To]);
            booking = booking with { Overnight = booking.Overnight * share, SameDay = booking.SameDay * share };
            reservedVisitorServices[route.To] += NetSpending(route, booking) * ServiceUnitsPerUsd(world, route.To);
            plannedPassengerServices[route.Operator] += Fare(route, booking.Overnight + booking.SameDay) * ServiceUnitsPerUsd(world, route.Operator);
        }

        for (var index = 0; index < requests.Length; index++)
        {
            var route = _routes[index];
            ref var booking = ref requests[index];
            var transportShare = route.Link.FareUsd > 0
                ? Fit(Math.Max(0, serviceCapacity[route.Operator] - reservedVisitorServices[route.Operator]), plannedPassengerServices[route.Operator])
                : 1;
            booking = booking with { Overnight = booking.Overnight * transportShare, SameDay = booking.SameDay * transportShare };
            plannedSpending[route.From] += NetSpending(route, booking) * (1 + SalesTax(route.To)) +
                Fare(route, booking.Overnight + booking.SameDay);
        }
        for (var index = 0; index < requests.Length; index++)
        {
            var route = _routes[index];
            ref var booking = ref requests[index];
            var originShare = Fit(budgets[route.From], plannedSpending[route.From]);
            booking = booking with
            {
                Overnight = Math.Floor(Math.BitIncrement(booking.Overnight * originShare)),
                SameDay = Math.Floor(Math.BitIncrement(booking.SameDay * originShare))
            };
        }
        var terminalSeats = terminals?.Settle(TerminalTraffic.Passengers,
            [.. requests.Select(booking => booking.Overnight + booking.SameDay)], recordTerminals);
        var flows = System.Collections.Immutable.ImmutableArray.CreateBuilder<VisitorFlow>(_routes.Length);
        for (var index = 0; index < requests.Length; index++)
        {
            var route = _routes[index];
            var booking = requests[index];
            var overnight = (long)booking.Overnight;
            var sameDay = (long)booking.SameDay;
            if (terminalSeats is not null && terminalSeats[index] < overnight + sameDay)
            {
                var accepted = (long)terminalSeats[index];
                var overnightShare = booking.Overnight / (booking.Overnight + booking.SameDay);
                sameDay = Math.Min(sameDay, accepted - (long)Math.Floor(accepted * overnightShare));
                overnight = accepted - sameDay;
            }
            var nights = overnight * route.Link.NightsPerStay;
            var net = nights * booking.NightPriceUsd / PerMillion + sameDay * booking.DayPriceUsd / PerMillion;
            var tax = net * SalesTax(route.To);
            var gross = net + tax;
            var to = Exchange(world, route.To);
            var from = Exchange(world, route.From);
            var fare = Fare(route, overnight + sameDay);
            var operatorQuote = Exchange(world, route.Operator);

            results[route.From].TravelSpending += gross * from;
            results[route.From].PassengerFaresPaid += fare * from;
            results[route.To].Overnight += overnight;
            results[route.To].SameDay += sameDay;
            results[route.To].Nights += nights;
            results[route.To].VisitorTaxes += tax * to;
            results[route.To].VisitorValueAdded += net * to;
            results[route.To].ServiceUnits += net * ServiceUnitsPerUsd(world, route.To);
            if (fare > 0)
            {
                results[route.Operator].Participates = true;
                results[route.Operator].PassengerFareRevenue += fare * operatorQuote;
                results[route.Operator].PassengerServiceUnits += fare * ServiceUnitsPerUsd(world, route.Operator);
                if (route.FareCrossBorder)
                {
                    results[route.Operator].PassengerFareExports += fare * operatorQuote;
                    results[route.From].PassengerFareImports += fare * from;
                }
            }
            if (route.CrossBorder)
            {
                results[route.To].ForeignReceipts += gross * to;
                results[route.From].ForeignSpending += gross * from;
            }

            var link = route.Link;
            flows.Add(new(link.FromRegionId, link.ToRegionId, link.Mode, route.CrossBorder, booking.Limit,
                booking.Requested, overnight, sameDay, nights, gross, tax, fare,
                link.FareUsd > 0 ? world.Regions[route.Operator].Id : null, link.FareUsd > 0 && route.FareCrossBorder, link.Purpose, link.GatewayRegionId,
                link.DepartureRegionId, link.Access, link.Transfer));
        }

        var allocations = new TourismAllocation?[regionCount];
        for (var index = 0; index < allocations.Length; index++)
        {
            var item = results[index];
            if (item.Participates)
            {
                allocations[index] = new(new TourismAccounts(item.Overnight, item.SameDay, item.Nights, bedCapacity[index],
                    item.VisitorValueAdded, item.VisitorTaxes, item.TravelSpending, item.ForeignReceipts,
                    item.ForeignSpending, null, item.PassengerFaresPaid, item.PassengerFareRevenue,
                    item.PassengerFareExports, item.PassengerFareImports), item.ServiceUnits, item.PassengerServiceUnits);
            }
        }
        return new(allocations, new(flows.MoveToImmutable()));
    }

    private double Exchange(WorldState world, int index) => world.Currencies[_regions[index].CurrencyIndex].UnitsPerDollar;
    private double ServiceUnitsPerUsd(WorldState world, int index) => Exchange(world, index) / ServicePrice(world.Regions[index]);
    private static double ServicePrice(RegionState region) => region.Accounts?.NextPrices.Services ?? region.PriceIndex;
    private static double Fit(double capacity, double demand) => demand > 0 ? Math.Min(1, capacity / demand) : 1;
    private static double NetSpending(Route route, Booking booking) =>
        (booking.Overnight * route.Link.NightsPerStay * booking.NightPriceUsd + booking.SameDay * booking.DayPriceUsd) / PerMillion;
    private static double Fare(Route route, double trips) => trips * route.Link.FareUsd / PerMillion;
    private static double PreviousIncome(RegionState region, TourismCalibration calibration) =>
        region.Accounts?.HouseholdIncome ?? ReferenceIncome(calibration);
    private static double ReferenceIncome(TourismCalibration region) =>
        Economy.ReferenceHouseholdIncome(region.MonthlyOutput, region.IncomeTax, region.PayrollContributionRate,
            region.WageMultiplier, region.CivilPurchasesShare);

    private sealed record Route(PassengerLink Link, int From, int To, int Operator, TourismDestination Destination,
        bool CrossBorder, bool FareCrossBorder);
    private readonly record struct TourismCalibration(string CountryId, int CurrencyIndex, double ReferenceExchangeRate,
        double MonthlyOutput, double IncomeTax, double SalesTax, double PayrollContributionRate,
        double WageMultiplier, double? CivilPurchasesShare);
    private readonly record struct Booking(double Overnight, double SameDay, double Requested, int Limit,
        double NightPriceUsd, double DayPriceUsd);

    private struct TourismTotals
    {
        public bool Participates;
        public long Overnight, SameDay, Nights;
        public double VisitorValueAdded, VisitorTaxes, TravelSpending, ForeignReceipts, ForeignSpending, ServiceUnits;
        public double PassengerFaresPaid, PassengerFareRevenue, PassengerFareExports, PassengerFareImports, PassengerServiceUnits;
    }
}
