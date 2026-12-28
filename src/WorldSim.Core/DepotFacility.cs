using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Capacity and age describe ammunition only. Costs are today's charges
// against the deployment budget, in millions of local currency.
public sealed record DepotFacility(string Role, DateOnly OpenedOn, DateOnly On, double CapacityTons,
    double BuiltTons, double Condition, double AgeDays, double Maintenance, double Investment, int ShortageDays)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AmmunitionLoad ExpiredToday { get; init; }
}
