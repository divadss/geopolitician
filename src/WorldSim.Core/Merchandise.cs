using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record CommerceDirective(string Mode, string Product, int Priority, int Days, int SupplierLimit,
    string? Partner, string Instrument, int Percent, long Mandate, int Term);

// Monetary amounts in millions of USD. Physical quantities in millions at base prices.
// A dispatch is invoiced once, arrival only moves quantities from pipeline to inventory.
public sealed record MerchandiseAccount(ImmutableArray<ProductMarket> Products, ImmutableArray<TradeInvoice> Invoices,
    ImmutableArray<LocalMarket> Regions, ImmutableArray<MarketMonth> History, double Duties, double Support,
    double TransitIncome, double Congestion, double Hub, double Arrears, double CreditLoss, double Netted,
    double Reexports, double PricePressure, double EmploymentPressure, double Unfunded, double Blocked,
    double TransportLoss, double SupplyGap, double CustomerConcentration, double Exposure, double Approval);

// A border change transfers physical goods and prepaid deliveries, never last month's invoices.
public readonly record struct MerchandiseStock(double Stock, double ForeignStock, string? Origin, double Transit)
{
    public static MerchandiseStock From(ProductMarket? market) => market == null ? default :
        new(market.Stock, market.ForeignStock, market.Origin, market.Transit);
}

public sealed record ProductMarket(string Id, double WorldPrice, double Price, double Quality, double Capacity,
    double Opening, double Output, double Demand, double Used, double Stock, double Waste, double ForeignStock,
    string? Origin, double Dispatched, double Transit, double Received, double Sold, double Imports, double Exports,
    double Reexports, double Concentration, string? Supplier, double SupplierShare, double Days, double Target,
    double Freight, double Duty, double Substitution, double Unmet);

public sealed record TradeInvoice(string Seller, string Origin, string Mode, string? Via, int Days,
    string Currency, double Fx, double CurrencyRisk, double Amount, double Freight, double Duty,
    double Forward, DateOnly Until, double Price, double Deferred, double Insured, double Arrears,
    double Defaulted, double Netted, double Retaliation, ImmutableArray<double> Goods)
{
    // One financial claim per seller, even if a later load takes a second route.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TradeShipment? Additional { get; init; }
}

public sealed record TradeShipment(string Mode, string? Via, int Days, double Amount, double Freight);

public sealed record LocalMarket(string Region, string? From, double Delivered, double Distributed,
    double Warehouse, double Access, double Margin, double Informal, double Price, double Lost);

public sealed record MarketMonth(DateOnly Month, ImmutableArray<double> Imports, ImmutableArray<double> Exports,
    ImmutableArray<double> Prices);
