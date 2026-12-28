using WorldSim.Core;

namespace WorldSim.Simulation;

// A lookup into the closed month's ledgers. Agreements do not create a second
// shipment, debit a treasury or move goods that have not actually arrived.
internal sealed class DiplomaticFlows
{
    internal const string Energy = "Energy security";
    internal const string Food = "Food security";
    internal const string Industry = "Industrial supplies";
    internal const string Aid = "Development finance";
    internal const string Technology = "Technology exchange";

    internal readonly record struct Route(string Buyer, string Supplier, string Topic, int? Carrier = null);
    private readonly Dictionary<Route, double> _volumes = [];
    private readonly Dictionary<Route, double> _previous = [];
    private readonly Dictionary<Route, int> _fundedMonths = [];
    private readonly Dictionary<(string Buyer, string Topic), double> _totals = [];
    private readonly Dictionary<(string Buyer, string Topic, int? Carrier), double> _minimum = [];
    private readonly Dictionary<(string Supplier, string Topic, int? Carrier), double> _exports = [];
    internal void Record(Route key, double volume)
    {
        if (key.Buyer == key.Supplier || !double.IsFinite(volume) || volume <= 0) return;
        _volumes[key] = _volumes.GetValueOrDefault(key) + volume;
        var buyer = (key.Buyer, key.Topic);
        var supplier = (key.Supplier, key.Topic, key.Carrier);
        _totals[buyer] = _totals.GetValueOrDefault(buyer) + volume;
        _exports[supplier] = _exports.GetValueOrDefault(supplier) + volume;
    }

    internal double Delivered(Route route) => _volumes.GetValueOrDefault(route);
    internal double Share(Route route) => Delivered(route) / Math.Max(1e-10, _totals.GetValueOrDefault((route.Buyer, route.Topic)));
    internal double Available(Route route) => _exports.GetValueOrDefault((route.Supplier, route.Topic, route.Carrier));
    internal ILookup<string, Route> Candidates() => _volumes.Keys.ToLookup(x => x.Buyer);

    // Small balancing shipments can represent the entirety of a country's
    // imports without meeting a meaningful fraction of its domestic demand.
    // They still count towards existing obligations and national accounts.
    internal bool Material(Route route) => Delivered(route) >=
        Math.Max(1e-8, _minimum.GetValueOrDefault((route.Buyer, route.Topic, route.Carrier))) &&
        FundingWindow(route) >= 6;

    // Allow time for up to four further rounds before a facility closes.
    internal int FundingWindow(Route route) => _fundedMonths.GetValueOrDefault(route, int.MaxValue);

    // A single large spot order is a weak basis for a long commitment.
    // Give more weight to the smaller of the last two observed volumes.
    internal double Reference(Route route)
    {
        var current = Delivered(route);
        if (route.Topic == Technology) return current;
        var last = _previous.GetValueOrDefault(route);
        if (last == 0) return .62 * current;
        return Math.Min(current, .72 * Math.Min(last, current) + .28 * Math.Min(1.5 * current, Math.Max(last, current)));
    }

    private void Previous(Route key, double volume)
    {
        if (volume > 0 && double.IsFinite(volume) && _volumes.ContainsKey(key))
            _previous[key] = _previous.GetValueOrDefault(key) + volume;
    }

    internal static DiplomaticFlows Read(WorldState world, int[] owners, IReadOnlyDictionary<string, int> regions,
        ForeignFlows[]? finance, HashSet<TradeContact> contacts, WorldState? opening = null)
    {
        var ledger = new DiplomaticFlows();
        var countries = world.Countries;
        string Owner(string region) => countries[owners[regions[region]]].Id;
        if (world.Power != null)
            foreach (var (buyer, book) in world.Power.Countries)
            {
                ledger._minimum[(buyer, Energy, 4)] = .001 * book.Demand;
                for (var k = 0; k < book.Fuels.Length; k++)
                    ledger._minimum[(buyer, Energy, k)] = .001 * book.Fuels[k].Demand;
                foreach (var deal in book.Purchases)
                    if (deal.Mode != "LNG") ledger.Record(new(buyer, deal.Supplier, Energy, deal.Carrier), deal.Volume);
            }
        // LNG enters the buyer's gas balance one settlement after loading.
        if (opening?.Power != null)
            foreach (var (buyer, book) in opening.Power.Countries)
                foreach (var deal in book.Purchases)
                {
                    var key = new Route(buyer, deal.Supplier, Energy, deal.Carrier);
                    if (deal.Mode == "LNG") ledger.Record(key, deal.Volume);
                    else ledger.Previous(key, deal.Volume);
                }

        var demand = new double[countries.Length];
        foreach (var (i, region) in world.Regions.Index())
            if (region.Accounts?.Food is { Demand: > 0 } food) demand[owners[i]] += food.Demand;
        foreach (var flow in world.FoodMarket?.Flows ?? [])
            if (flow.Delivered > 0)
                ledger.Record(new(Owner(flow.ToRegionId), Owner(flow.FromRegionId), Food), flow.Delivered);
        foreach (var flow in opening?.FoodMarket?.Flows ?? [])
            if (flow.Delivered > 0)
                ledger.Previous(new(Owner(flow.ToRegionId), Owner(flow.FromRegionId), Food), flow.Delivered);
        foreach (var (i, c) in countries.Index())
        {
            ledger._minimum[(c.Id, Food, null)] = .001 * demand[i];
            ledger._minimum[(c.Id, Industry, null)] = .0005 * (c.EconomyReport?.External.ImportsUsd ?? 0);
            ledger._minimum[(c.Id, Aid, null)] = .0001 * (c.Development?.Observation.NominalOutputUsd ?? 0);
            foreach (var contract in c.EconomyReport?.Suppliers ?? [])
                ledger.Record(new(c.Id, contract.Supplier, Industry), contract.DeliveredUsd);
            if (finance == null) continue;
            foreach (var project in finance[i].Programs)
                if (project.Organization == null && project.Purpose != "Civil cooperation")
                {
                    var facility = new Route(project.Recipient, c.Id, Aid);
                    ledger.Record(facility, project.GrantUsd + project.DisbursedUsd);
                    ledger._fundedMonths[facility] = Math.Max(0, 60 - project.Months - 4);
                }
        }
        foreach (var c in opening?.Countries ?? [])
        {
            foreach (var contract in c.EconomyReport?.Suppliers ?? [])
                ledger.Previous(new(c.Id, contract.Supplier, Industry), contract.DeliveredUsd);
            foreach (var project in c.Progress?.Finance.Programs ?? [])
                if (project.Organization == null && project.Purpose != "Civil cooperation")
                    ledger.Previous(new(project.Recipient, c.Id, Aid), project.GrantUsd + project.DisbursedUsd);
        }
        // An exchange month requires contact and funded research on both sides.
        // Count at most one per pair regardless of the number of commercial links.
        if (world.Technology is { } technology)
            foreach (var contact in contacts)
            {
                var a = contact.First;
                var b = contact.Second;
                if (Current(technology.Countries[a]) <= 0 || Current(technology.Countries[b]) <= 0) continue;
                ledger.Record(new(countries[a].Id, countries[b].Id, Technology), 1);
                ledger.Record(new(countries[b].Id, countries[a].Id, Technology), 1);
            }
        return ledger;

        static double Current(NationalTechnology country) => country.Research?.LatestFunding ?? country.FundedResearch;
    }
}

internal static class AgreementPerformance
{
    internal const string Relief = "Emergency relief clause";
    internal const string Verified = "Verified delivery";
    internal const string Ordinary = "Standard terms";

    internal static string Outcome(AgreementTerms terms) =>
        terms.Outcome is "Repudiation" or "Suspended" or "Incomplete" or "Completed" ? terms.Outcome : "In force";

    internal static double Requested(AgreementTerms terms, double share) =>
        (terms.Months < terms.Duration ? terms.Reference * share : 0) + Math.Max(0, terms.Due - terms.Received);

    internal static double Instalment(string topic, AgreementTerms terms, double share)
    {
        if (topic != DiplomaticFlows.Technology) return terms.Reference * share;
        // A research exchange is either active or inactive in a closed month.
        // Distribute a whole number of required months across the agreed term.
        double Quota(int month) => Math.Ceiling(month * share - 1e-9);
        return terms.Months >= terms.Duration ? 0 : Quota(terms.Months + 1) - Quota(terms.Months);
    }

    // Both sides may agree one prospective reduction after two impaired
    // instalments. Neither the old debt nor the recorded deliveries are rewritten.
    internal static AgreementTerms Amend(AgreementTerms before, AgreementTerms current, double offer, DateOnly date)
    {
        if (current.AmendedOn != null || current.Outcome != "Capacity loss" || current.Delay != 2 ||
            current.Months + 2 >= current.Duration || current.Safeguard == Verified || offer <= 0) return current;
        var minimum = offer * current.Reference;
        var sustainable = .5 * (current.LastDelivery + before.LastDelivery);
        if (sustainable < minimum * .35 || sustainable > minimum * .95) return current;
        return current with
        {
            AmendedOn = date,
            OriginalMinimum = minimum,
            Reference = Math.Max(.5 * minimum, .85 * sustainable) / offer
        };
    }

    internal static AgreementTerms Settle(AgreementTerms terms, double monthly, double delivered, DateOnly date,
        bool unable, bool repudiated, bool blocked)
    {
        if (terms.SignedOn is not { } signed || (terms.SettledOn ?? signed).AddMonths(1) > date || Outcome(terms) != "In force")
            return terms;
        // A government can decide to withdraw, but it does not retroactively
        // cancel a shipment in the closed month's accounts.
        var months = terms.Months + 1;
        var due = terms.Due + (months <= terms.Duration ? monthly : 0);
        var received = Math.Min(due, terms.Received + Math.Max(0, delivered));
        var behind = received + 1e-8 * monthly < due;
        var excused = behind && unable && delivered < monthly && terms.Safeguard == Relief &&
            terms.Excused < 3 && months <= terms.Duration;
        if (excused)
        {
            // Only the missing instalment is waived. Earlier arrears remain due.
            due -= Math.Min(monthly, Math.Max(0, monthly - delivered));
            behind = received + 1e-8 * monthly < due;
        }
        var delay = behind ? terms.Delay + 1 : 0;
        var grace = terms.Safeguard == Verified ? 2 : 3;
        var finished = months >= terms.Duration;
        var outcome = blocked ? "Suspended" : repudiated && !unable ? "Repudiation" :
            finished && !behind ? "Completed" :
            behind && (delay >= grace + 2 || months >= terms.Duration + grace) ? "Incomplete" :
            excused ? "Relief applied" : behind ? unable ? "Capacity loss" : "In arrears" :
            terms.Delay > 0 ? "Made good" : "On schedule";
        return terms with
        {
            Months = months,
            Due = due,
            Received = received,
            LastDelivery = delivered,
            Delay = delay,
            Excused = terms.Excused + (excused ? 1 : 0),
            Outcome = outcome,
            SettledOn = date
        };
    }
}
