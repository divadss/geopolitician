using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class EquipmentPurchasing
{
    internal static double Cost(EquipmentOffer offer, int quality, int quantity, double unitsPerDollar) =>
        offer.UnitPrice(quality) * quantity * unitsPerDollar;

    public static WorldState Order(Scenario scenario, WorldState world, WorldCommand command)
    {
        var order = command.Equipment!;
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The world advanced. Review the current budget and crew before ordering.");
        var country = scenario.At(world).Countries.FirstOrDefault(item => item.Id == order.CountryId);
        var government = world.Countries.FirstOrDefault(item => item.Id == order.CountryId);
        var offer = EquipmentMarket.Offers.FirstOrDefault(item => item.Type == order.Type);
        if (world.Date is { Year: 9999, Month: 12 } || world.Security is not { } security || country is null || government is null || offer is null ||
            order.TechPower is < 0 or > 100 || order.Quantity <= 0 || order.Quantity > int.MaxValue / offer.CrewPerUnit)
            throw new InvalidOperationException("Invalid equipment order.");
        var force = security.Defense.FirstOrDefault(item => item.CountryId == order.CountryId);
        if (force?.Composition is not { } composition || force.Governance?.CanAuthorize == false ||
            government.Institutions is { HasState: false } or { UsesMoney: false })
            throw new InvalidOperationException("The government cannot authorize equipment orders.");
        if (order.TechPower > EquipmentMarket.QualityLimit(scenario, world, force, offer))
            throw new InvalidOperationException("The selected technology is unavailable from domestic industry and current suppliers.");
        var controller = ArmyFormations.Controllers(security).GetValueOrDefault(order.RegionId);
        var ownsRegion = country.Regions.Any(region => region.Id == order.RegionId);
        if ((controller is null ? !ownsRegion : controller != country.Id) ||
            !EquipmentMarket.CanStation(composition, offer.Branch, order.RegionId))
            throw new InvalidOperationException("Choose a region under this government's control with facilities for this service.");
        var currency = world.Currencies.Single(item => item.Id == country.CurrencyId);
        var cost = Cost(offer, order.TechPower, order.Quantity, currency.UnitsPerDollar);
        var quote = ArmamentFactory.Quote(scenario, world, force, offer, order.TechPower, cost / currency.UnitsPerDollar);
        if (quote.Months <= 0) throw new InvalidOperationException("No eligible production line has capacity for this order.");
        if (cost / quote.Months > EquipmentMarket.AvailableBudget(force, government.PublicAccounts?.Law) + 1e-9)
            throw new InvalidOperationException("The order exceeds the available defense investment budget.");
        if (order.Quantity * offer.CrewPerUnit > EquipmentMarket.AvailableCrew(force, order.CrewSource, order.RegionId))
            throw new InvalidOperationException("The selected personnel pool cannot staff this order.");
        var category = EquipmentRoster.CategoryOf(order.Type);
        var stock = (force.EquipmentPurchases ?? []).Where(item => item.Status != ProcurementStatus.Cancelled &&
            EquipmentRoster.CategoryOf(item.Type) == category).Sum(item => (long)item.Quantity);
        if (stock + order.Quantity > int.MaxValue)
            throw new InvalidOperationException("The order exceeds the inventory capacity.");

        var purchase = new EquipmentPurchase(command.Id, order.Type, order.Quantity, order.TechPower, order.RegionId,
            order.CrewSource, offer.CrewPerUnit, cost, world.Date)
        { Instalments = quote.Months, Supplier = quote.Supplier, Plant = quote.Plant };
        var next = force with { EquipmentPurchases = (force.EquipmentPurchases ?? []).Add(purchase) };
        return world with
        {
            Revision = world.Revision + 1,
            Security = security with { Defense = security.Defense.Replace(force, next) },
            Events = [new WorldEvent($"equipment-{purchase.Id:N}-order", "equipment_ordered", world.Date,
                country.Id, order.RegionId, "Equipment order authorized", "The order reserves investment funds and a crew allocation.", null)]
        };
    }

    public static DefenseState Settle(DefenseState force, DateOnly date, bool hasAuthority,
        Func<string, bool> controlsRegion, ImmutableArray<WorldEvent>.Builder events, Func<EquipmentPurchase, bool>? reserve = null)
    {
        if (force.EquipmentPurchases is not { } purchases || !purchases.Any(item => item.Status == ProcurementStatus.Pending))
            return force.EquipmentSpending == 0 ? force : force with { EquipmentSpending = 0 };
        var composition = force.Composition;
        var budget = composition?.Services.Sum(item => item.Investment.GetValueOrDefault()) ?? 0;
        var spent = 0d;
        var settled = purchases.ToBuilder();
        for (var index = 0; index < settled.Count; index++)
        {
            var purchase = settled[index];
            if (purchase.Status != ProcurementStatus.Pending) continue;
            var months = (date.Year - purchase.OrderedOn.Year) * 12 + date.Month - purchase.OrderedOn.Month;
            if (months <= purchase.Paid) continue;
            var stages = Math.Max(1, purchase.Instalments);
            var paid = purchase.Paid;
            var payment = paid + 1 == stages ? purchase.CostMillions - paid * purchase.MonthlyPayment : purchase.MonthlyPayment;
            var offer = EquipmentMarket.Offers.Single(item => item.Type == purchase.Type);
            var crew = purchase.Quantity * purchase.CrewPerUnit;
            var reason = !hasAuthority || force.Governance?.CanAuthorize == false ? "The government could not authorize delivery."
                : composition is null || !controlsRegion(purchase.RegionId) ||
                    !EquipmentMarket.CanStation(composition, offer.Branch, purchase.RegionId) ? "The receiving base became unavailable."
                : payment > budget - spent + 1e-9 ? "The settled investment budget is too low."
                : EquipmentMarket.CrewAvailable(composition, purchase.CrewSource, purchase.RegionId) < crew
                    ? "The personnel pool no longer has enough members." : null;
            if (reason is null && purchase.Supplier != null && reserve != null && !reserve(purchase))
            {
                if (purchase.Held < 12)
                {
                    settled[index] = purchase with { Held = purchase.Held + 1 };
                    continue;
                }
                reason = "Production or export access interrupted.";
            }
            if (reason is null)
            {
                // The paid stages are sunk investment. The crew stays with
                // its old unit and no equipment joins the roster before handover.
                spent += payment;
                paid++;
                if (paid < stages)
                {
                    settled[index] = purchase with { Paid = paid, Held = 0 };
                    continue;
                }
                composition = AssignCrew(composition!, purchase, offer.Branch, crew, date);
            }
            settled[index] = purchase with
            {
                Status = reason is null ? ProcurementStatus.Delivered : ProcurementStatus.Cancelled,
                SettledOn = date,
                Paid = paid,
                Reason = reason
            };
            events.Add(new($"equipment-{purchase.Id:N}-settlement",
                reason is null ? "equipment_delivered" : "equipment_order_cancelled", date, force.CountryId, purchase.RegionId,
                reason is null ? "Equipment delivered" : "Equipment order cancelled",
                reason ?? "The equipment entered the inventory and the crew joined its service.", $"equipment-{purchase.Id:N}-order"));
        }
        return force with { Composition = composition, EquipmentPurchases = settled.ToImmutable(), EquipmentSpending = spent };
    }

    private static MilitaryCompositionState AssignCrew(MilitaryCompositionState composition, EquipmentPurchase purchase,
        MilitaryBranch branch, int crew, DateOnly date)
    {
        var source = purchase.CrewSource == CrewSource.Infantry ? MilitaryBranch.Land : MilitaryBranch.Unallocated;
        var formations = ArmyFormations.For(composition).ToBuilder();
        if (source == MilitaryBranch.Land)
        {
            var remaining = crew;
            for (var index = formations.Count - 1; index >= 0 && remaining > 0; index--)
            {
                var formation = formations[index];
                if (!EquipmentMarket.CanReassignInfantry(formation, purchase.RegionId)) continue;
                var taken = Math.Min(remaining, formation.Personnel);
                if (formation.Personnel == taken) formations.RemoveAt(index);
                else formations[index] = formation with { Personnel = formation.Personnel - taken };
                remaining -= taken;
            }
        }
        formations.Add(new($"equipment-crew-{purchase.Id:N}", purchase.RegionId, branch, crew,
            EquipmentPurchaseId: purchase.Id));

        var services = composition.Services.Select(service =>
        {
            var plan = service.Plan;
            var debit = plan.Branch == source ? crew : 0;
            var credit = plan.Branch == branch ? crew : 0;
            return debit == 0 && credit == 0 ? service : service with
            {
                Plan = plan with
                {
                    Personnel = plan.Personnel - debit + credit,
                    Infantry = source == MilitaryBranch.Land && plan.Branch == source ? plan.Infantry - crew : plan.Infantry
                }
            };
        }).ToImmutableArray();
        return ArmyFormations.Apply(composition with
        {
            Services = services,
            UnassignedPersonnel = source == MilitaryBranch.Unallocated ? composition.UnassignedPersonnel - crew
                : composition.UnassignedPersonnel,
            LastStaffingChange = date
        }, formations, date);
    }
}
