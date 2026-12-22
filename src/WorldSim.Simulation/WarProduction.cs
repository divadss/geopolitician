using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class WarProduction
{
    internal static double Unit(double value) => Math.Clamp(value, 0, 1);
    internal static IEnumerable<string> Participants(DisputeState war) =>
        war.Members().Select(m => m.CountryId).Append(war.SideA).Append(war.SideB).Distinct();

    internal static WarReadiness Start(DefenseState force, SecurityDefinition rules, DateOnly date)
    {
        var stock = rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId);
        var people = Math.Max(0, force.ActivePersonnel ?? 0);
        var readiness = Unit(force.Readiness / 100);
        var daily = new WarStocks((stock?.Artillery ?? 0) * .63, people * .0016,
            (stock?.CombatAircraft ?? 0) * .35, people * .00085,
            people * .002 + (stock?.ArmoredVehicles ?? 0) * .17 + (stock?.CombatAircraft ?? 0) * .8);
        var target = daily.Scale(24 + 42 * readiness);
        return new(date.AddDays(-1), target, target.Scale(.58 + .42 * readiness), default, default,
            0, 1, 1, .6 + .4 * readiness, 1, 0, 0, 0, 0, 0, 0, 0,
            (int)(people * (.06 + .08 * readiness)));
    }

    internal static SecurityState Open(Scenario scenario, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var wars = state.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null && w.Surrender?.SignedOn == null).ToArray();
        if (wars.Length == 0 && state.WarRelations == null && !state.Defense.Any(f => f.Sustainment != null)) return state;
        var roles = wars.SelectMany(w => Participants(w).Select(id => (id, w))).ToLookup(p => p.id, p => p.w);
        var updated = state.Defense.ToBuilder();
        foreach (var (i, force) in state.Defense.Index())
        {
            var id = force.CountryId;
            var current = roles[id].OrderByDescending(WarEffort.Pressure).FirstOrDefault();
            if (current == null && force.Sustainment == null) continue;
            var book = force.Sustainment ?? Start(force, scenario.Security!, date) with
            {
                RecordedDeaths = (state.ServiceLosses ?? []).Where(l => l.CountryId == id).Sum(l => (long)(l.Deaths ?? 0))
            };
            var prior = book.Alert;
            if (date.Day == 1 || book.On == date.AddDays(-1) && force.Sustainment == null)
            {
                var nuclear = scenario.History?.NuclearPolicies.GetValueOrDefault(id)?.PublicStatus
                    is "Declared nuclear-weapon state" or "Publicly demonstrated nuclear capability" ||
                    scenario.Security?.NuclearReserves?.Any(r => r.CountryId == id && r.GameUnits > 0) == true;
                var mandate = current?.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == id);
                var danger = (state.Occupations ?? []).Any(o => o.Sovereign == id && o.WithdrawalOn == null);
                var target = !nuclear || current == null ? 0 : danger || mandate?.Threat > .8 ? 3 :
                    WarEffort.Pressure(current) > .58 || mandate?.Threat > .45 ? 2 : 1;
                book = book with { Alert = prior + Math.Sign(target - prior) };
                if (prior != book.Alert)
                    events.Add(new($"{date:yyyyMMdd}/alert/{id}", "nuclear_alert", date, id, null,
                        "Nuclear readiness changed", $"Alert level {book.Alert}", null));
            }
            updated[i] = force with { Sustainment = book, Command = current == null ? null : force.Command };
        }
        state = state with { Defense = updated.MoveToImmutable() };
        return WartimeDiplomacy.Advance(scenario, state, wars, date, events);
    }

    internal static SecurityState Close(Scenario scenario, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var fights = state.BattleUpdates.Where(u => u.Calculation != null && u.Line != null)
            .SelectMany(u => (u.Participation ?? []).Where(p => p.ActorName == null)
                .Select(p => (p.CountryId, Member: p, Line: u.Line!, u.BattleId))).ToLookup(x => x.CountryId);
        var raids = (state.StrategicHistory ?? []).Where(r => r.Incident.On == date && r.Mission != null).ToArray();
        var forces = state.Defense.ToBuilder();
        var roles = state.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null)
            .SelectMany(w => Participants(w).Select(id => (id, w))).ToLookup(p => p.id, p => p.w);
        foreach (var (i, f) in state.Defense.Index())
        {
            var id = f.CountryId;
            if (f.Sustainment is not { } old || old.On >= date) continue;
            double engaged = 0, guns = 0, armour = 0, failed = 0, sorties = 0;
            foreach (var (_, member, line, battle) in fights[id])
            {
                var side = line.Side(member.Side);
                var share = Unit((member.DeployedPersonnel ?? side.Committed * member.AllocatedShare) / Math.Max(1d, side.Committed));
                var tempo = share * line.Intensity;
                engaged += side.Engaged * tempo;
                var deployed = side.Contributions.FirstOrDefault(c => c.Country == id);
                guns += deployed.Guns * line.Intensity;
                armour += deployed.Vehicles * line.Intensity;
                sorties += side.Sorties * deployed.Aircraft / Math.Max(1d, side.Contributions.Sum(c => c.Aircraft));
                if (side.Isolation > 0 || side.Delivery < .35 || side.Stress > .6) failed += tempo;
                if (side.Mutiny)
                    events.Add(new($"{date:yyyyMMdd}/mutiny/{id}/{member.Side}/{battle}", "unit_mutiny",
                        date, id, null, "Units refused orders", "Operations disrupted by a collapse in morale", null));
            }
            var districts = AirBalance.Review(f, raids, date);
            sorties += raids.Where(r => r.Incident.CountryId == id).Sum(r => (r.AirRaid?.Committed ?? 0) + r.Mission!.Escort);
            var demand = new WarStocks(guns * 1.25, engaged * .005, sorties * 1.4,
                armour * .037 + sorties * .22 + engaged * .0006, armour * .21 + sorties * 3.8 + engaged * .002);
            var pressure = roles[id].Select(WarEffort.Pressure).DefaultIfEmpty().Max();
            var losses = (f.AircraftLosses ?? []).Where(l => l.On == date).Sum(l => l.Count);
            var fatalities = (state.ServiceLosses ?? []).Where(l => l.CountryId == id).Sum(l => (long)(l.Deaths ?? 0));
            var newDeaths = Math.Max(0, fatalities - old.RecordedDeaths);
            old = old with { RecordedDeaths = fatalities, Officers = Unit(old.Officers - 1.4 * newDeaths / Math.Max(1d, f.ActivePersonnel ?? 0)) };
            var book = Produce(f, scenario.Security!, date, old, demand, pressure, losses, engaged, failed);
            forces[i] = f with { Sustainment = book, AirDistricts = districts };
        }
        return state with { Defense = forces.MoveToImmutable() };
    }

    internal static WarReadiness Produce(DefenseState f, SecurityDefinition rules, DateOnly date, WarReadiness old,
        WarStocks demand, double intensity, int lostPlanes, double engaged, double failures)
    {
        var estimate = rules.EquipmentEstimates?.GetValueOrDefault(f.CountryId);
        var tech = EquipmentTechnology.Opening(f.CountryId, estimate?.TechBaseline ?? 40);
        var staff = Math.Max(1d, f.ActivePersonnel ?? 0);
        var mobilisation = Unit((f.MobilizedPersonnel + old.PersonnelAbroad) / staff);
        var labour = 1 - .41 * mobilisation - .08 * old.Conversion;
        var supply = f.Stores?.Availability ?? 1;
        var conversion = Unit(old.Conversion + (intensity - old.Conversion) / (intensity > old.Conversion ? 115 : 210));
        var domestic = f.Industry is { Budget: > 0 } plants ? Unit(plants.Domestic / plants.Budget) : tech.LandIndustry;
        var imports = f.Industry is { Budget: > 0 } industry ? Unit(industry.Imports / industry.Budget) : 0;
        var foreign = 1 - tech.LandIndustry;
        var restricted = f.Industry?.Restrictions.Count(r => r.Buyer == f.CountryId) ?? 0;
        var compatibility = Unit(1 - foreign * .35 * Unit(restricted / 3d) - .1 * imports);
        var funding = f.ApprovedMonthlyBudget > 0 ? Unit(.35 + domestic + imports) : 0;
        var scale = funding * labour * supply * (.23 + .77 * conversion);
        var output = scale * (.12 + .88 * tech.LandIndustry + .42 * imports * compatibility);
        var quota = old.Target.Scale(1d / 135);
        var made = new WarStocks(quota.Shells * output, quota.SmallArms * scale,
            quota.Aviation * scale * (.3 + .7 * tech.AirIndustry), quota.Spares * output * compatibility,
            quota.Fuel * scale * (.48 + .52 * supply));
        var available = old.Stock.Add(made);
        // A shortage releases finite old rifle kits. New production cannot recreate the reserve.
        var release = Math.Min(old.ReserveKits, (int)Math.Ceiling(Math.Max(0, demand.SmallArms - available.SmallArms) / .012));
        available = available with { SmallArms = available.SmallArms + release * .012 };
        var used = demand.Limit(available);
        var stock = available.Add(used.Scale(-1)).Limit(old.Target);
        static double Coverage(double amount, double need, double target, double remaining) =>
            need > 0 ? Unit(amount / need) : target == 0 ? 1 : Unit(remaining * 15 / target);
        var courses = old.Courses.Where(c => c.Graduates > date).ToImmutableArray();
        var pilots = Unit(old.Pilots + old.Courses.Where(c => c.Graduates <= date).Sum(c => c.Share) -
            .55 * lostPlanes / Math.Max(1, estimate?.CombatAircraft ?? 0));
        var pipeline = courses.Sum(c => c.Share);
        if (date.Day == 1 && pilots + pipeline < 1 && funding > 0 && estimate?.CombatAircraft > 0)
        {
            var intake = Math.Min(1 - pilots - pipeline, (.006 + .009 * tech.AirIndustry) * funding * labour);
            courses = courses.Add(new(date.AddDays(360 + (int)(300 * (1 - tech.AirIndustry))), intake));
            pipeline += intake;
        }
        var training = Unit(old.Training * .9997 + .00025 * supply * funding);
        var lostOfficers = engaged / staff * .0025 + failures * .0005;
        var officers = Unit(old.Officers + training * labour * .00075 * (1 - old.Officers) - lostOfficers);
        return old with
        {
            On = date,
            Stock = stock,
            Used = used,
            Production = made.Limit(stock.Add(used).Add(old.Stock.Scale(-1))),
            ReserveKits = old.ReserveKits - release,
            LegacyReleased = old.LegacyReleased + release,
            Conversion = conversion,
            SkilledLabour = labour,
            Compatibility = compatibility,
            Officers = officers,
            Pilots = pilots,
            Courses = courses,
            PilotPipeline = pipeline,
            Training = training,
            Lessons = Unit(old.Lessons * .999 + .006 * failures + .0003 * Unit(engaged / 5000)),
            TransportLoad = Unit(.92 * old.TransportLoad + .08 * Unit((engaged * 3 + 12 * demand.Fuel) / staff)),
            TankOutput = (estimate?.Tanks ?? 0) * output * .00042,
            ArmourOutput = (estimate?.ArmoredVehicles ?? 0) * output * .00067,
            GunOutput = (estimate?.Artillery ?? 0) * output * .00055,
            ShellCoverage = Coverage(used.Shells, demand.Shells, old.Target.Shells, stock.Shells),
            RifleCoverage = Coverage(used.SmallArms, demand.SmallArms, old.Target.SmallArms, stock.SmallArms),
            FuelCoverage = Coverage(used.Fuel, demand.Fuel, old.Target.Fuel, stock.Fuel),
            PartsCoverage = Coverage(used.Spares, demand.Spares, old.Target.Spares, stock.Spares),
            AirCoverage = Coverage(used.Aviation, demand.Aviation, old.Target.Aviation, stock.Aviation)
        };
    }
}
