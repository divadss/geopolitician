using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class InterventionMarket
{
    private void NationalCapacity()
    {
        var effect = _country.PlayerEffect ?? new();
        effect = _metric.Id switch
        {
            "admissions" when _scenario.Migration != null && _country.Institutions?.HasState != false =>
                effect with { Admissions = Change(effect.Admissions, 5, .1, "×") },
            "loanPremium" when _country.Banking != null && _country.Institutions?.UsesMoney != false =>
                effect with { LoanPremium = Change(effect.LoanPremium, .25, -.25) },
            "retraining" when _country.EconomyReport?.Labour != null =>
                effect with { Retraining = Change(effect.Retraining, 5, .1, "×") },
            _ => throw Invalid()
        };
        _country = _country with { PlayerEffect = effect };
    }

    private void RegionalCapacity()
    {
        var services = _metric.Id is "schoolPlaces" or "medicalStaff"
            ? _scenario.PublicServices?.Regions.ToDictionary(r => r.RegionId) : null;
        var beds = _metric.Id == "beds" ? _scenario.Tourism?.Destinations.ToDictionary(r => r.RegionId) : null;
        double before = 0, after = 0, weight = 0;
        foreach (var i in _targets)
        {
            var region = _regions[i];
            var effect = Effect(i);
            var service = services?.GetValueOrDefault(region.Id);
            double Scale(double current, double units)
            {
                var next = Valid(current * _factor, .1, 5);
                weight += units;
                before += current * units;
                after += next * units;
                return next;
            }
            switch (_metric.Id)
            {
                case "attractiveness" when region.Community is { } community && _scenario.Migration != null:
                    var value = Valid(community.Attractiveness + _delta / 100, 0, 1);
                    _regions[i] = region with { Community = community with { Attractiveness = value } };
                    weight += People(i);
                    before += community.Attractiveness * People(i);
                    after += value * People(i);
                    continue;
                case "construction" when region.Housing is { Homes: > 0 } homes:
                    effect = effect with { Construction = Scale(effect.Construction, homes.Homes) };
                    break;
                case "schoolPlaces" when service?.Education is { PhysicalUnits: > 0 } school:
                    effect = effect with { SchoolPlaces = Scale(effect.SchoolPlaces, school.PhysicalUnits) };
                    break;
                case "medicalStaff" when service?.Healthcare is { StaffFte: > 0 } clinic:
                    effect = effect with { MedicalStaff = Scale(effect.MedicalStaff, clinic.StaffFte) };
                    break;
                case "beds" when beds?.GetValueOrDefault(region.Id) is { Beds: > 0 } hotel:
                    effect = effect with { Beds = Scale(effect.Beds, hotel.Beds) };
                    break;
                default: continue;
            }
            SetEffect(i, effect);
        }
        if (weight <= 0) throw Invalid();
        Record(_metric.Id, before / weight, after / weight, _metric.Mode == "pp" ? "share" : "×");
    }

    private void Activists()
    {
        var life = _country.Politics ?? throw Invalid();
        var party = life.Parties.FirstOrDefault(p => p.Id == _order.Party) ?? throw Invalid();
        if (party.Organization is not { Members: > 0 } a) throw Invalid();
        var share = (double)a.Activists / a.Members;
        var count = (long)Math.Round(Valid(share + _delta / 100, 0, 1) * a.Members);
        var next = (double)count / a.Members;
        Record(_metric.Id, share, next, "share");
        var organization = a with { Activists = count, ActivistAdjustment = a.ActivistAdjustment + (next - share) };
        _country = _country with
        {
            Politics = life with { Parties = life.Parties.Replace(party, party with { Organization = organization }) }
        };
    }

    public static string RouteKey(int index, PassengerLink route) =>
        FormattableString.Invariant($"{index}:{route.FromRegionId}:{route.ToRegionId}:{route.Mode}");

    public static bool OffersSeats(PassengerLink route) =>
        route.MonthlyCapacity > 0 && route.AnnualOvernightDemand + route.AnnualDayDemand > 0;

    public static IEnumerable<InterventionTarget> TransportTargets(Scenario scenario, WorldState world, string country)
    {
        var rows = Territories(scenario, world);
        var protectedRegions = PlayerProtection.Territories(scenario, world);
        var regions = rows.Where(r => r.Owner == country).Select(r => r.Region.Id).ToHashSet();
        var names = rows.ToDictionary(r => r.Region.Id, r => r.Region.Name);
        foreach (var (index, route) in (scenario.Tourism?.Links ?? []).Index())
        {
            if (!regions.Contains(route.FromRegionId) || !OffersSeats(route) || PlayerProtection.ProtectedRoute(protectedRegions, route) ||
                !names.TryGetValue(route.ToRegionId, out var to)) continue;
            yield return new("seats", RouteKey(index, route),
                $"{names[route.FromRegionId]} → {to} · {route.Mode} #{index + 1}", route.FromRegionId, route.MonthlyCapacity);
        }
        foreach (var port in scenario.CivilTransport?.Terminals ?? [])
            if (port.Mode == "port" && port.MonthlyCapacity.Food > 0 && regions.Contains(port.RegionId) &&
                protectedRegions?.Contains(port.RegionId) != true)
                yield return new("portFood", port.Id, $"{port.Name} · {names[port.RegionId]}", port.RegionId);
    }

    private void TransportCapacity()
    {
        var target = TransportTargets(_scenario, _world, _country.Id)
            .FirstOrDefault(t => t.Metric == _metric.Id && t.Id == _order.Target) ?? throw Invalid();
        var i = _targets.FirstOrDefault(index => _definitions[index].Id == target.Region, -1);
        if (i < 0) throw Invalid();
        _targetName = target.Name;
        var effect = Effect(i);
        if (_metric.Id == "portFood")
        {
            var ports = effect.PortFood ?? ImmutableDictionary<string, double>.Empty;
            var factor = Change(ports.GetValueOrDefault(target.Id, 1), 5, .1, "×");
            SetEffect(i, effect with { PortFood = ports.SetItem(target.Id, factor) });
            return;
        }
        var seats = effect.Seats ?? ImmutableDictionary<string, int>.Empty;
        var opening = target.OpeningSeats ?? throw Invalid();
        var current = seats.GetValueOrDefault(target.Id, opening);
        var next = (int)Valid(Math.Round(current * _factor), Math.Max(1, .1 * opening), Math.Min(int.MaxValue, 5d * opening));
        Record(_metric.Id, current, next, "míst");
        SetEffect(i, effect with { Seats = seats.SetItem(target.Id, next) });
    }
}
