using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class WarProduction
{
    internal static double Unit(double value) => Math.Clamp(value, 0, 1);
    internal static IEnumerable<string> Participants(DisputeState war) =>
        war.Members().Select(m => m.CountryId).Append(war.SideA).Append(war.SideB).Distinct();

    private static Dictionary<string, long> RecordedDeaths(SecurityState state)
    {
        var totals = new Dictionary<string, long>(state.Defense.Length, StringComparer.Ordinal);
        foreach (var loss in state.ServiceLosses ?? [])
            if (loss.Deaths is { } deaths && deaths != 0)
                totals[loss.CountryId] = checked(totals.GetValueOrDefault(loss.CountryId) + deaths);
        return totals;
    }

    private static Dictionary<string, List<StrategicIncidentRecord>> DailyRaids(SecurityState state, DateOnly date)
    {
        var reports = new Dictionary<string, List<StrategicIncidentRecord>>(StringComparer.Ordinal);
        void Add(string id, StrategicIncidentRecord raid)
        {
            if (!reports.TryGetValue(id, out var list)) reports.Add(id, list = []);
            list.Add(raid);
        }

        // Control is clamped after each raid, so both sides need the original
        // chronological order even if they alternated attacks and interceptions.
        foreach (var raid in StrategicIncidentCalendar.On(state.StrategicHistory, date))
        {
            if (raid.Mission is not { } mission) continue;
            Add(raid.Incident.CountryId, raid);
            if (mission.Contact.Enemy != raid.Incident.CountryId) Add(mission.Contact.Enemy, raid);
        }
        return reports;
    }

    internal static WarReadiness Start(DefenseState force, SecurityDefinition rules, DateOnly date)
    {
        var stock = rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId);
        var people = Math.Max(0, force.ActivePersonnel ?? 0);
        var readiness = Unit(force.Readiness / 100);
        var daily = new WarStocks(CampaignCapacityModel.Requirements(stock).Total, people * .0016,
            (stock?.CombatAircraft ?? 0) * .35, people * .00085,
            people * .002 + (stock?.ArmoredVehicles ?? 0) * .17 + (stock?.CombatAircraft ?? 0) * .8);
        var days = 24 + 42 * readiness;
        var target = daily.Scale(days);
        return new(date.AddDays(-1), target, target.Scale(.58 + .42 * readiness), default, default,
            0, 1, 1, .6 + .4 * readiness, 1, 0, 0, 0, 0, 0, 0, 0,
            (int)(people * (.06 + .08 * readiness)))
        {
            Training = readiness * CampaignCommand.StandingQuality(force),
            Capacity = new()
            {
                Magazine = CampaignCapacityModel.Requirements(stock).Scale(days * (.58 + .42 * readiness))
            }
        };
    }

    internal static SecurityState Open(Scenario scenario, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, ConflictConnections? topology = null,
        IReadOnlyDictionary<string, CountryState>? governments = null)
    {
        var wars = state.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null && w.Surrender?.SignedOn == null).ToArray();
        if (wars.Length == 0 && state.WarRelations == null && !state.Defense.Any(f => f.Sustainment != null || f.Orders?.Alert > 0)) return state;
        var roles = wars.SelectMany(w => Participants(w).Select(id => (id, w))).ToLookup(p => p.id, p => p.w);
        Dictionary<string, long>? deaths = null;
        ImmutableArray<DefenseState>.Builder? updated = null;
        foreach (var (i, force) in state.Defense.Index())
        {
            var id = force.CountryId;
            var active = roles.Contains(id);
            if (!active && force.Sustainment == null && force.Orders?.Alert is not > 0) continue;
            var book = force.Sustainment ?? Start(force, scenario.Security!, date) with
            {
                RecordedDeaths = (deaths ??= RecordedDeaths(state)).GetValueOrDefault(id)
            };
            var prior = book.Alert;
            var doctrine = state.NuclearAffairs?.Countries.GetValueOrDefault(id)?.Doctrine;
            if (doctrine != null || date.Day == 1 || force.Sustainment == null || prior > 0 || force.Orders?.Alert > 0)
            {
                var nuclear = doctrine?.Available > 0 || doctrine == null && (scenario.History?.NuclearPolicies.GetValueOrDefault(id)?.Warheads?.Count > 0 ||
                    scenario.Security?.NuclearReserves?.Any(r => r.CountryId == id && r.GameUnits > 0) == true);
                var target = 0;
                if (nuclear && force.Governance?.CanAuthorize != false)
                    foreach (var war in roles[id])
                    {
                        if (war.DomesticOpposition != null || NuclearDiplomacy.Paused(state, war, date)) continue;
                        var mandate = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id);
                        var danger = (state.Occupations ?? []).Any(o => o.Sovereign == id &&
                            o.Since >= war.WarSince && o.Since <= date && o.CessionOn == null && o.WithdrawalOn == null &&
                            war.Id == o.DisputeId && (war.ActiveWarId ?? war.Id) == o.WarId && war.Opposes(id, o.Controller)) ||
                            state.NuclearAffairs?.Councils?.Any(c => c.Country == id && c.DisputeId == war.Id &&
                                c.WarSince == war.WarSince && (c.Level == 3 || c.AnswerTo != null) && !c.Decided) == true;
                        target = Math.Max(target, danger || mandate?.Threat > .8 ? 3 :
                            WarEffort.Pressure(war) > .58 || mandate?.Threat > .45 ? 2 : 1);
                        if (target == 3) break;
                    }
                // A standing instruction also applies in peacetime. When all
                // active wars are paused, the stand-down still takes precedence.
                if (nuclear && force.Governance?.CanAuthorize != false && (!active || target > 0) &&
                    force.Orders?.Alert is { } alert) target = alert;
                if (target != prior) book = book with { Alert = prior + Math.Sign(target - prior) };
                if (prior != book.Alert)
                    events.Add(new($"{date:yyyyMMdd}/alert/{id}", "nuclear_alert", date, id, null,
                        "Nuclear readiness changed", $"Alert level {book.Alert}", null));
            }
            var supply = force.DeploymentSupply;
            if (supply is { Regions.Length: > 0 })
                supply = AmmunitionLedger.Restore(supply, AmmunitionLedger.National(book,
                    CampaignCapacityModel.Requirements(scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id))));
            if (ReferenceEquals(book, force.Sustainment) && ReferenceEquals(supply, force.DeploymentSupply) &&
                (active || force.Command == null)) continue;
            updated ??= state.Defense.ToBuilder();
            updated[i] = force with { Sustainment = book, DeploymentSupply = supply, Command = active ? force.Command : null };
        }
        if (updated != null) state = state with { Defense = updated.MoveToImmutable() };
        return WartimeDiplomacy.Advance(scenario, state, wars, date, events, topology, governments);
    }

    internal static SecurityState Close(Scenario scenario, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, IReadOnlyDictionary<string, CountryState>? governments = null)
    {
        var fights = state.BattleUpdates.Where(u => u.Calculation != null && u.Line != null)
            .SelectMany(u => (u.Participation ?? []).Where(p => p.ActorName == null)
                .Select(p => (p.CountryId, Member: p, Line: u.Line!, u.BattleId, u.RegionId))).ToLookup(x => x.CountryId);
        var reports = DailyRaids(state, date);
        var forces = state.Defense.ToBuilder();
        // All members see the same roster and pressure on this day. In a
        // large coalition, rebuilding that roster for every member is costly.
        var roles = state.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null)
            .Select(w => (War: w, Countries: Participants(w).ToArray(), Pressure: WarEffort.Pressure(w)))
            .SelectMany(role => role.Countries.Select(id => (id, role))).ToLookup(p => p.id, p => p.role);
        Dictionary<string, long>? deaths = null;
        Dictionary<string, AmmunitionLoad>? expenditure = null;
        var rivals = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (i, f) in state.Defense.Index())
        {
            var id = f.CountryId;
            if (f.Sustainment is not { } old || old.On >= date) continue;
            double committed = 0, contact = 0;
            var rounds = new HeavyRounds();
            double engaged = 0, armour = 0, failed = 0, sorties = 0;
            expenditure?.Clear();
            foreach (var (_, member, line, battle, region) in fights[id])
            {
                var side = line.Side(member.Side);
                var share = Unit((member.DeployedPersonnel ?? side.Committed * member.AllocatedShare) / Math.Max(1d, side.Committed));
                var tempo = share * line.Intensity;
                engaged += side.Engaged * tempo;
                var deployed = side.Contributions.FirstOrDefault(c => c.Country == id);
                committed += share * side.Committed;
                contact += share * side.Engaged;
                var before = rounds;
                foreach (var lot in side.Report?.Lots ?? [])
                {
                    if (lot.Country != id || lot.Ready == 0) continue;
                    var loads = line.Intensity * lot.Ready;
                    rounds = rounds.Add(lot.Role switch
                    {
                        "MainBattleTanks" or "LightTanks" => new(.36 * loads, 0, 0),
                        "InfantryFightingVehicles" => new(.08 * loads, 0, 0),
                        "RocketArtillery" => new(0, 0, 2.6 * loads),
                        "SelfPropelledArtillery" or "TowedArtillery" => new(0, 1.25 * loads, 0),
                        _ => default
                    });
                }
                if (before == rounds && side.Report == null)
                    rounds = rounds.Add(new(0, deployed.Guns * 1.25 * line.Intensity, 0));
                armour += deployed.Vehicles * line.Intensity;
                var support = side.Sorties * deployed.Aircraft / Math.Max(1d, side.Contributions.Sum(c => c.Aircraft));
                sorties += support;
                if (region != null && f.DeploymentSupply?.IssuedOn == date)
                {
                    expenditure ??= new(StringComparer.Ordinal);
                    var spent = rounds.Add(before.Scale(-1));
                    var load = new AmmunitionLoad(side.Engaged * tempo * .005, spent.Tank, spent.Tube, spent.Rocket, support * 1.4);
                    expenditure[region] = expenditure.GetValueOrDefault(region).Add(load);
                }
                if (side.Isolation > 0 || side.Delivery < .35 || side.Stress > .6) failed += tempo;
                if (side.Mutiny)
                    events.Add(new($"{date:yyyyMMdd}/mutiny/{id}/{member.Side}/{battle}", "unit_mutiny",
                        date, id, null, "Units refused orders", "Operations disrupted by a collapse in morale", null));
            }
            var raids = CollectionsMarshal.AsSpan(reports.GetValueOrDefault(id));
            var districts = AirBalance.Review(f, raids, date);
            var flights = 0;
            var destroyed = default(AmmunitionLoad);
            StrategicIncidentRecord? firstLoss = null;
            foreach (var raid in raids)
            {
                if (raid.Mission is { Hits: > 0, Supplies.Rounds.Tons: > 0 } mission && mission.Contact.Enemy == id)
                {
                    firstLoss ??= raid;
                    destroyed = destroyed.Add(mission.Supplies.Rounds);
                }
                flights = checked(flights + (raid.Incident.CountryId == id
                    ? (raid.AirRaid?.Committed ?? 0) + raid.Mission!.Escort
                    : AirBalance.InterceptorSorties(raid.AirRaid ?? raid.MissileFlight)));
            }
            if (destroyed.Tons > 0 || old.LostToday != default)
                old = AmmunitionLedger.Debit(old, destroyed,
                    CampaignCapacityModel.Requirements(scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id)));
            if (firstLoss != null && old.LostToday.Tons > 0)
                events.Add(new(FormattableString.Invariant($"{date:yyyyMMdd}/ammunition_loss/{id}"), "ammunition_loss",
                    date, id, null, "Ammunition losses confirmed", "Destroyed supplies were deducted from the national balance.",
                    firstLoss.EventId, PartnerCountryId: firstLoss.Incident.CountryId));
            sorties += flights;
            var demand = new WarStocks(rounds.Total, engaged * .005, sorties * 1.4,
                armour * .037 + sorties * .22 + engaged * .0006, armour * .21 + sorties * 3.8 + engaged * .002);
            var embarked = (f.Composition?.Formations ?? []).Where(g => g.Mission?.Lift is
            { Mode: "port", Loaded: > 0, LandingBattle: null }).Sum(g => (double)g.Personnel);
            demand = demand.Add(new WarStocks(0, 0, 0, embarked * .0006, embarked * .006));
            var losses = (f.AircraftLosses ?? []).Where(l => l.On == date).Sum(l => l.Count);
            var fatalities = (deaths ??= RecordedDeaths(state)).GetValueOrDefault(id);
            var newDeaths = Math.Max(0, fatalities - old.RecordedDeaths);
            old = old with { RecordedDeaths = fatalities, Officers = Unit(old.Officers - 1.4 * newDeaths / Math.Max(1d, f.ActivePersonnel ?? 0)) };
            var interdiction = f.Approaches?.Interdiction ?? 0;
            rivals.Clear();
            double pressure = 0, dissent = 0;
            foreach (var (war, countries, intensity) in roles[id])
            {
                pressure = Math.Max(pressure, intensity);
                if (WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id) is { } m)
                    dissent = Math.Max(dissent, Unit((m.Primary.Priority - m.Support) / 100) *
                        Unit(m.MilitaryStrain / 100 + .35));
                // Opponents shared by several wars count once. Pressure and
                // dissent still need all mandates after risk reaches its cap.
                if (rivals.Count / 5d + interdiction >= 1) continue;
                foreach (var other in countries)
                    if (war.Opposes(id, other) && rivals.Add(other) && rivals.Count / 5d + interdiction >= 1) break;
            }
            var risk = pressure * Unit(rivals.Count / 5d + interdiction);
            // Replacements are ordered as soon as equipment is used. Even a
            // limited engagement can consume stocks before the next council.
            var replacement = ReplacementPressure(f.ActivePersonnel ?? 0, engaged, sorties);
            var supply = AmmunitionLedger.Settle(f.DeploymentSupply, date, expenditure);
            var government = governments?.GetValueOrDefault(id);
            var book = Produce(f, scenario.Security!, date, old, demand, Math.Max(pressure, replacement),
                losses, engaged, failed, risk, rounds, government?.EconomyReport?.Links, supply,
                government?.Development?.Stocks?.Pressure ?? 0, MaterialMarket.MilitarySupply(government));
            book = CampaignCapacityModel.Close(f, book, pressure, newDeaths, failed, committed, contact, dissent);
            forces[i] = f with { DeploymentSupply = supply, Sustainment = book, AirDistricts = districts };
        }
        return state with { Defense = forces.MoveToImmutable() };
    }

    internal static double ReplacementPressure(int active, double engaged, double sorties) =>
        active > 0 ? Math.Clamp((engaged + 12 * sorties) / active, 0, .12) : 0;

    internal static WarReadiness Produce(DefenseState f, SecurityDefinition rules, DateOnly date, WarReadiness old,
        WarStocks demand, double intensity, int lostPlanes, double engaged, double failures, double risk = 0,
        HeavyRounds? requested = null, EconomicLinks? economy = null, DeploymentSupply? settled = null,
        double inputPressure = 0, double materialSupply = 1)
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
        var materials = 1 - .32 * risk * Unit(foreign + imports);
        if (economy != null)
            foreach (var plant in economy.Producers)
                if (plant.Name is "Metals" or "Electronics" or "Energy" && plant.Orders > 0)
                    materials *= 1 - .21 * Unit(plant.Backlog / plant.Orders - plant.Priority);
        // Use the tighter of the sector backlog and the national parts
        // constraint. The same unsupplied components must not count twice.
        materials = Math.Min(materials, 1 - .55 * Unit(inputPressure) * (.35 + .65 * Unit(foreign + imports)));
        materials = Math.Min(materials, .24 + .76 * materialSupply);
        var scale = materials * funding * labour * supply * (.23 + .77 * conversion);
        var output = scale * (.7 + .3 * old.PartsCoverage) * (.12 + .88 * tech.LandIndustry + .42 * imports * compatibility);
        var quota = old.Target.Scale(1d / 135);
        var made = new WarStocks(quota.Shells * output, quota.SmallArms * scale,
            quota.Aviation * scale * (.3 + .7 * tech.AirIndustry), quota.Spares * output * compatibility,
            quota.Fuel * scale * (.48 + .52 * supply));
        var available = old.Stock.Add(made);
        // Regional issues are already included in today's battle demand.
        // Only the balance still at depots and in transit remains reserved.
        var held = AmmunitionLedger.Reserved(settled ?? f.DeploymentSupply);
        var free = available with
        {
            SmallArms = Math.Max(0, available.SmallArms - held.SmallArms),
            Aviation = Math.Max(0, available.Aviation - held.Aviation)
        };
        // A shortage releases finite old rifle kits. New production cannot recreate the reserve.
        var release = Math.Min(old.ReserveKits, (int)Math.Ceiling(Math.Max(0, demand.SmallArms - free.SmallArms) / .012));
        available = available with { SmallArms = available.SmallArms + release * .012 };
        var used = demand.Limit(free with { SmallArms = free.SmallArms + release * .012 });
        var stock = available.Add(used.Scale(-1)).Limit(old.Target);
        var plan = CampaignCapacityModel.Requirements(estimate);
        var mix = plan.Total > 0 ? plan.Scale(1 / plan.Total) : new HeavyRounds(0, 1, 0);
        var capacity = CampaignCapacityModel.Issue(old.Capacity ?? new(), plan, old.Stock.Shells, made.Shells,
            old.Target.Shells, requested ?? mix.Scale(demand.Shells), held.Heavy);
        stock = stock with { Shells = capacity.Magazine.Total };
        used = used with { Shells = capacity.Expended.Total };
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
            Capacity = capacity,
            Stock = stock,
            Used = used,
            Production = made.Limit(stock.Add(used).Add(old.Stock.Scale(-1))) with { Shells = capacity.Produced.Total },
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
            TransportLoad = Unit(.92 * old.TransportLoad + .08 * Unit((engaged * 3 + 12 * demand.Fuel + 20 * demand.Spares) / staff)),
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
