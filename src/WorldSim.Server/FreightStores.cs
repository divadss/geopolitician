using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Server;

// Physical units for staples, TWh for fuels. Arrived and sent are recorded
// at the warehouse door. In-transit goods are outside the closing balance.
internal sealed record StockMovement(double Opening, double Production, double Arrived, double Sent,
    double Demand, double Used, double Closing, double InTransit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double AidReceived = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double AidSent = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double AidInTransit = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Loss = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Target = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Released = 0);

// Build the small national totals during the existing regional scan. Keep
// references to the closed fuel books, not to the world or its regions.
internal sealed class FreightStores(InputStocks? inputs, FuelBook[]? fuels)
{
    internal InputStocks? Inputs => inputs;
    private double _harvest, _arrived, _sent, _demand, _used, _closing, _aidReceived, _aidSent,
        _storageLoss, _inTransit, _aidInTransit;
    private bool _hasFood;

    internal Dictionary<string, double>? FoodDays { get; private set; }

    internal void Include(string region, FoodAccounts food, int days)
    {
        _hasFood = true;
        if (food.Demand > 0) (FoodDays ??= [])[region] = days * food.ClosingStock / food.Demand;
        _demand += food.Demand;
        _closing += food.ClosingStock;
        _harvest += food.Harvest;
        _arrived += food.Imports;
        _sent += food.Exports;
        _used += food.Consumed;
        _aidReceived += food.AidReceived;
        _aidSent += food.AidSent;
        _storageLoss += food.StorageLoss;
    }

    internal void OnWater(CargoBatch shipment)
    {
        if (shipment.Order.Relief) _aidInTransit += shipment.Quantity;
        else _inTransit += shipment.Quantity;
    }

    internal StockCover Cover(string country, int days)
    {
        double? Fuel(int k) => fuels != null && k < fuels.Length && fuels[k].Demand > 0 ? fuels[k].ReserveDays : null;
        return new(country, inputs is { DemandUsd: > 0 } ? inputs.Days : null,
            _demand > 0 ? days * _closing / _demand : null, Fuel(0), Fuel(1), Fuel(2), Fuel(3));
    }

    // Only the selected country needs the detailed balances. Domestic
    // transfers appear on both sides of the regional food totals.
    internal Dictionary<string, StockMovement>? Movements()
    {
        if (!_hasFood && fuels is not { Length: > 0 }) return null;
        var result = new Dictionary<string, StockMovement>(5);
        if (_hasFood)
        {
            var opening = _closing + _used + _sent + _aidSent + _storageLoss - _aidReceived - _harvest - _arrived;
            result["food"] = new(Math.Max(0, opening), _harvest, _arrived, _sent, _demand, _used, _closing,
                _inTransit, _aidReceived, _aidSent, _aidInTransit, _storageLoss);
        }
        if (fuels != null)
        {
            for (var k = 0; k < Math.Min(4, fuels.Length); k++)
            {
                var f = fuels[k];
                var kind = k switch { 0 => "oil", 1 => "lng", 2 => "coal", _ => "products" };
                result[kind] = new(f.Opening, f.Production, f.Imports, f.Exports, f.Demand, f.Used, f.Closing,
                    f.InTransit, Target: f.TargetStock, Released: f.Released);
            }
        }
        return result;
    }
}
