using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Aggregate financial contracts. Existing investment appropriations cap purchases.
// ArmamentFactory converts the equipment share of these contracts into deliveries.
internal sealed partial class DefenseIndustryMarket
{
    private readonly Scenario _scenario;
    private readonly Dictionary<string, CountryDefinition> _countries;
    private readonly Dictionary<string, string> _currency;
    private readonly record struct Partner(string Key, BilateralRelationship? Opening);
    private readonly Dictionary<string, Dictionary<string, Partner>> _partners;

    internal DefenseIndustryMarket(Scenario scenario)
    {
        _scenario = scenario;
        _countries = scenario.Countries.ToDictionary(c => c.Id);
        _currency = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.CurrencyId))).ToDictionary();
        var owner = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id))).ToDictionary();
        var trade = scenario.IndustrialTrade.ToLookup(l => owner[l.ToRegionId]);
        var rates = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var large = scenario.Countries.OrderByDescending(c => c.Regions.Sum(r => r.MonthlyOutputMillions * r.IndustrialShare)
            / rates[c.CurrencyId]).Take(8).Select(c => c.Id).ToArray();
        _partners = scenario.Countries.ToDictionary(c => c.Id, c =>
        {
            var ties = (scenario.Security?.OpeningRelationships?.GetValueOrDefault(c.Id, []) ?? [])
                .DistinctBy(r => r.PartnerId).ToDictionary(r => r.PartnerId);
            return trade[c.Id].OrderByDescending(l => l.MonthlyValueUsdMillions)
                .Select(l => owner[l.FromRegionId]).Distinct().Take(10)
                .Concat(ties.Keys).Concat(large).Where(id => id != c.Id).Distinct()
                .ToDictionary(id => id, id => new Partner(BilateralDiplomacy.Key(c.Id, id), ties.GetValueOrDefault(id)));
        });
    }

    private sealed class Book(DefenseState force, CountryState government, RegionDefinition[] regions, double budget,
        double costs, List<DefenseFirm> firms)
    {
        public readonly DefenseState Force = force;
        public readonly CountryState Government = government;
        public readonly RegionDefinition[] Regions = regions;
        public readonly List<DefenseFirm> Firms = firms;
        public readonly double Budget = budget, Cost = costs;
        public readonly List<IndustryDeal> Deals = [];
        public readonly List<IndustryRestriction> Restrictions = [];
        public IndustryPartnership? Program;
        public double Imports, Exports, Domestic;
        public string Id => Force.CountryId;
        private readonly double _capacity = firms.Sum(f => f.Capacity) * (.28 + .72 * MaterialMarket.MilitarySupply(government)) *
            (force.Sustainment is { } w ? (1 + .42 * w.Conversion) * w.SkilledLabour : 1);
        public double Room => Math.Max(0, _capacity - Exports - Domestic);
        public double Open => (Government.Institutions?.Practice.Axes.Economic.Trade ?? 50) / 100;
    }

    internal ImmutableArray<DefenseState> Close(WorldState world, SecurityState security, DateOnly month,
        ImmutableArray<DefenseState> forces, Dictionary<string, DefenseAllocation> allocations,
        IReadOnlyDictionary<string, RegionDefinition[]>? accounting, Dictionary<string, DefenseReview> reviews, ImmutableArray<WorldEvent>.Builder events)
    {
        var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var regions = world.Regions.ToDictionary(r => r.Id);
        var governments = world.Countries.ToDictionary(c => c.Id);
        var books = new Dictionary<string, Book>(StringComparer.Ordinal);
        var wars = WarCoalition.HostilePairs(security);
        var access = new TransitRoutes.CommercialAccess(world);
        var disputes = BilateralDiplomacy.IndexDisputes(security.Disputes, new HashSet<string>());
        var materials = world.Commodities?.MaterialCost ?? 1;
        foreach (var force in forces)
        {
            var id = force.CountryId;
            var government = governments[id];
            var def = _countries[id];
            var rate = rates[def.CurrencyId];
            var areas = accounting?[id] ?? def.Regions.ToArray();
            var capital = force.Composition?.Services.Sum(s => s.Investment ?? 0) ?? 0;
            var budget = Math.Max(0, capital - force.EquipmentSpending - (force.Navy?.LocalOrders ?? 0)) / rate;
            var electricity = world.Power?.Countries.GetValueOrDefault(id)?.Price ?? world.Commodities?.EnergyCost ?? 1;
            var cost = Math.Clamp(.54 + .28 * materials + .18 * electricity, .7, 2.4);
            var active = government.Institutions is not { HasState: false } and not { UsesMoney: false } && areas.Length > 0;
            var firms = (force.Industry?.Firms ?? []).Where(f => f.Capacity > 0 && areas.Any(r => r.Id == f.RegionId)).Select(f => f with { Change = null }).ToList();
            double Output(RegionDefinition r) => regions[r.Id].NominalOutput * r.IndustrialShare / rates[_currency[r.Id]];
            // Failed firms stay closed until the next annual entry window.
            if (active && budget > 0 && firms.Count == 0 && (force.Industry == null || month.Month == 1))
            {
                var sites = areas.OrderByDescending(Output).ThenBy(r => r.Id, StringComparer.Ordinal).Take(3).ToArray();
                var total = sites.Sum(Output);
                var ownership = government.Institutions?.Practice.Ownership.Industry;
                var publicShare = ownership is null ? .35 : ownership.Public / Math.Max(.001, ownership.Total);
                var baseCapacity = Math.Min(.06 * total, budget * (.65 + .12 * Math.Log10(1 + total)));
                foreach (var site in sites)
                {
                    if (total <= 0 || Output(site) <= 0) continue;
                    var value = baseCapacity * Output(site) / total;
                    var owned = RandomEventCalendar.Sample(_scenario.EventSeed, _scenario.Start, "contract-owner", site.Id) < publicShare;
                    firms.Add(new($"{id}-{site.Id}", site.Id, owned, value, 0, 0, 0, value * .48, 0, 0, null));
                }
            }
            if (active && firms.Count is > 0 and < 6 && month.Month == 1 && force.Industry is { } history &&
                budget > 0 && history.Domestic + history.Exports >= .88 * firms.Sum(f => f.Capacity))
            {
                var site = areas.Where(r => firms.All(f => f.RegionId != r.Id)).OrderByDescending(Output)
                    .ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
                if (site != null)
                {
                    // Reinvest retained equity. New floor space starts at a fraction of the parent.
                    var i = firms.FindIndex(f => f.Equity > .8 * f.Capacity && f.LossMonths == 0);
                    if (i >= 0)
                    {
                        var parent = firms[i];
                        var value = Math.Min(.012 * Output(site), .15 * parent.Capacity);
                        if (value > .05)
                        {
                            firms[i] = parent with { Equity = parent.Equity - value };
                            firms.Add(new($"{id}-{site.Id}", site.Id, parent.Public, value, 0, 0, 0, .35 * value, 0, 0, "Opened"));
                        }
                    }
                }
            }
            if (!active) firms.Clear();
            if (firms.Count == 0 && budget <= 0 && force.Industry is null) continue;
            var book = new Book(force, government, areas, active ? budget : 0, cost, firms);
            var foreignShare = Math.Clamp(.08 + .26 * book.Open - .018 * Math.Log10(1 + budget), .03, .4);
            book.Domestic = Math.Min(book.Room, book.Budget * (1 - foreignShare));
            books.Add(id, book);
        }

        var embargoes = security.Disputes.Where(w => w.PeaceOn == null && WarAccountability.Severe(w))
            .SelectMany(w => w.Responsibility!.Coalition.Select(seller => (Seller: seller, Buyer: w.Initiator!))).ToHashSet();
        // Re-evaluate old partners before extending any joint financing or purchase.
        foreach (var buyer in books.Values.OrderBy(b => RandomEventCalendar.Sample(_scenario.EventSeed, month, "public-orders", b.Id)))
        {
            if (buyer.Budget <= 0) continue;
            var old = buyer.Force.Industry;
            var prior = (old?.Deals ?? []).Where(d => d.Buyer == buyer.Id).ToDictionary(d => d.Seller);
            var partners = _partners[buyer.Id];
            // Prefer a partner able to replenish an exhausted class. Existing
            // access checks and the financial import ceiling still apply.
            MissileKind? shortage = null;
            if (buyer.Force.Conventional is { } reserve)
            {
                var equipment = _scenario.Security!.EquipmentEstimates?.GetValueOrDefault(buyer.Id);
                var mix = EquipmentTechnology.Opening(buyer.Id, equipment?.TechBaseline ?? 40);
                var needs = MissileLogistics.Needs(buyer.Force, equipment, month);
                var ratio = .45;
                foreach (var bin in reserve.Stocks)
                {
                    var target = needs.For(bin.Kind);
                    if (target <= 0 || bin.Quantity >= target * ratio ||
                        ArmamentFactory.Specialist(buyer.Force, mix, bin.Kind, equipment?.Missiles)) continue;
                    ratio = bin.Quantity / (double)target;
                    shortage = bin.Kind;
                }
            }
            var offers = new List<(Book Seller, double Score, double Relation)>();
            foreach (var (id, partner) in partners) Consider(id, partner);
            // A saved contract can outlive the scenario's original set of partners.
            foreach (var id in prior.Keys)
                if (!partners.ContainsKey(id)) Consider(id, new(BilateralDiplomacy.Key(buyer.Id, id), null));

            void Consider(string id, Partner partner)
            {
                if (!books.TryGetValue(id, out var seller)) return;
                var dispute = disputes.GetValueOrDefault(partner.Key);
                var relation = BilateralDiplomacy.Score(buyer.Id, id, partner.Opening,
                    dispute, security.DiplomaticRelations, partner.Key);
                var diplomaticBan = security.NuclearAffairs?.Countries.GetValueOrDefault(buyer.Id)?.Programme?.Pressure >= .6 &&
                    security.NuclearAffairs.Countries.GetValueOrDefault(id)?.Posture == "Seek agreements";
                var reason = diplomaticBan || embargoes.Contains((id, buyer.Id)) ? "Export embargo" : access.DefenceRestriction(partner.Key) ??
                    Restriction(wars.Contains(partner.Key), relation, seller.Open, buyer.Open);
                if (reason != null)
                {
                    var ban = new IndustryRestriction(id, buyer.Id, reason);
                    buyer.Restrictions.Add(ban);
                    seller.Restrictions.Add(ban);
                    if (prior.ContainsKey(id))
                        events.Add(new($"industry-ban-{buyer.Id}-{id}-{month:yyyyMM}", "IndustryEmbargo", month.AddMonths(1),
                            buyer.Id, null, "Export embargo", "An existing public contract was suspended.", null, PartnerCountryId: id));
                    return;
                }
                if (seller.Room <= 0 || seller.Budget <= 0) return;
                var affinity = Math.Min(relation.FromFirst, relation.FromSecond);
                var score = affinity + seller.Open * 15 - 22 * (seller.Cost - 1) + (prior.ContainsKey(id) ? 12 : 0);
                if (shortage is { } missing && seller.Force.Governance?.CanAuthorize != false)
                {
                    var estimate = _scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id);
                    if (ArmamentFactory.Specialist(seller.Force, EquipmentTechnology.Opening(id,
                        estimate?.TechBaseline ?? 40), missing, estimate?.Missiles)) score += 32;
                }
                offers.Add((seller, score, affinity));
            }
            foreach (var (seller, _, affinity) in offers.OrderByDescending(o => o.Score).ThenBy(o => o.Seller.Id, StringComparer.Ordinal))
            {
                var order = Math.Min(buyer.Budget - buyer.Domestic - buyer.Imports,
                    Math.Min(.18 * buyer.Budget, seller.Room));
                if (order < 1e-10) continue;
                var deal = new IndustryDeal(seller.Id, buyer.Id, order, 1 + (prior.GetValueOrDefault(seller.Id)?.Months ?? 0));
                buyer.Imports += order;
                seller.Exports += order;
                buyer.Deals.Add(deal);
                seller.Deals.Add(deal);
                if (affinity >= 35 && buyer.Program is null && seller.Program is null && deal.Months >= 3 &&
                    buyer.Domestic > 0 && seller.Domestic > 0)
                {
                    var previous = old?.Program;
                    var since = previous?.First == buyer.Id && previous.Second == seller.Id ? previous.Since : month;
                    buyer.Program = seller.Program = new(buyer.Id, seller.Id, since, .045 * buyer.Domestic, .045 * seller.Domestic);
                }
            }
        }

        return [.. forces.Select(force =>
        {
            if (!books.TryGetValue(force.CountryId, out var b)) return force;
            b.Domestic += Math.Min(b.Room, Math.Max(0, b.Budget - b.Domestic - b.Imports));
            return Settle(b, month, rates, regions, allocations, reviews[force.CountryId], events);
        })];
    }

    internal static string? Restriction(bool conflict, BilateralScore relation, double sellerOpen, double buyerOpen) =>
        conflict ? "Conflict" : relation.FromSecond <= -45 ? "Export embargo" :
        relation.FromFirst <= -55 ? "Import ban" : Math.Min(sellerOpen, buyerOpen) < .12 ? "Trade controls" : null;

    internal static double Preference(CountryState government) =>
        new CabinetMandate(government).BySeats(static p => p.Defence, 50);
}
