using System.Buffers;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct DefenseAllocation(double Spending, double Payroll, double Personnel,
    double RecoveringWorkers = 0, double VeteranBenefits = 0,
    double Imports = 0, double Exports = 0, double LaborShare = 0, double CapitalShare = 0, double JobShock = 0);

internal sealed partial class SecuritySimulation(Scenario scenario, SecurityDefinition definition,
    Func<DateOnly, CalibrationParameters>? tuning, SecurityMap map)
{
    internal SecuritySimulation(Scenario scenario, SecurityDefinition definition, Func<DateOnly, CalibrationParameters>? tuning = null)
        : this(scenario, definition, tuning, new(scenario, definition)) { }

    private readonly ConflictConnections? _links = map.Links;
    private readonly CampaignViability? _viability = scenario.GlobalCalibration ? new(scenario) : null;
    private readonly WarStrategyCalendar? _strategy = scenario.Id == "world-2000" ? new(scenario) : null;
    private readonly CarrierAviation _carriers = new(scenario, definition);
    private readonly IntelligenceCalendar? _intelligence = scenario.Id == "world-2000" ? new(scenario) : null;
    private readonly StationCalendar? _stations = map.Stations;
    private readonly OverseasCalendar? _overseas = scenario is { Id: "world-2000", GlobalCalibration: true } &&
        definition.FormationNetwork != null ? new(scenario) : null;
    private readonly FieldOperations? _field = scenario.Id == "world-2000" && definition.FormationNetwork is { } grid ? new(scenario, grid, tuning) : null;
    private readonly ConflictEvolution? _evolution = scenario.Id == "world-2000" ? new(scenario, tuning) : null;
    private readonly DefenseIndustryMarket? _industry = scenario is { GlobalCalibration: true, Id: "world-2000" }
        ? new(scenario) : null;
    private readonly MarchBoard.Forecast forecast = new();
    private readonly FormationDeployments? _deployments = definition.FormationNetwork is { } network ? new(scenario, network) : null;
    private readonly CollectiveDefense? _pacts = scenario.GlobalCalibration && scenario.History != null ? new(scenario) : null;
    private readonly GeopoliticalCalendar? _geopolitics = map.ModelsGeopolitics
        ? new(scenario, definition, tuning) : null;
    private readonly ConflictCalendar? _calendar = map.ModelsConflict ? new(scenario, definition) : null;
    private readonly NuclearDiplomacy? _nuclear = map.Nuclear;
    private readonly CrisisDiplomacy _diplomacy = new(scenario.History, definition);
    private readonly ILookup<string, MediationChannel> _mediation = (definition.MediationChannels ?? [])
        .ToLookup(item => item.DisputeId, StringComparer.Ordinal);
    private readonly InternationalVoting _voting = new(definition);
    private readonly TradeCaseCalendar? _trade = definition.TradeCases is { IsEmpty: false } || scenario.GlobalCalibration
        ? new(definition, scenario.GlobalCalibration) : null;
    private readonly TradeImpactAccounting? _tradeImpacts = definition.TradeCases?.Any(item => item.Panel?.RestrictionId is not null) == true
        ? new(scenario, definition) : null;
    private readonly OrganizationMembershipCalendar? _membership = definition.MembershipChanges is { IsEmpty: false }
        ? new(definition) : null;
    private readonly HumanitarianAid? _aid = definition.FoodAid is { IsEmpty: false } ? new(scenario, definition) : null;
    private readonly EnergySanctions? _sanctions = definition.Sanctions is { IsEmpty: false } sanctions ? new(scenario, sanctions) : null;
    private readonly AdministrationCalendar? _administration = definition.AdministrationAgreements is { IsEmpty: false } arrangements
        ? new(scenario, arrangements) : null;
    private readonly ConflictImpacts? _impacts = definition.CivilianImpacts is { IsEmpty: false } impacts
        ? new(scenario, impacts) : null;
    private readonly AirCampaignCalendar? _airCampaign = scenario.Id == "world-2000" && definition.AutomaticAirRaids &&
        definition.FormationNetwork != null ? new(scenario, definition, tuning) : null;
    private readonly AutomaticAirOperations? _airOperations = definition.AutomaticAirRaids ? new(scenario, definition) : null;
    private readonly ConflictTransportCalendar? _transport = scenario.CivilTransport is not null &&
        (definition.TransportRestrictions is { IsEmpty: false } || definition.FormationNetwork is not null)
        ? new(scenario, definition.TransportRestrictions ?? []) : null;
    private readonly StrategicIncidentCalendar? _strategic = definition.StrategicIncidents is { IsEmpty: false }
        ? new(scenario, definition) : null;
    private readonly ConflictRecoveryCalendar? _recovery = definition.ServiceLosses is { IsEmpty: false } ||
        definition.VitalRates is { IsEmpty: false } ? new(scenario, definition, tuning) : null;
    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
    private readonly Dictionary<string, DefenseDefinition> _defense = definition.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
    private readonly Dictionary<string, DisputeDefinition> _disputes = map.Disputes;
    private readonly Dictionary<string, string> _administrators = map.Administrators;
    private TerritorialControl? _territorialControl;
    private readonly ILookup<DateOnly, (string RegionId, RegionalAccessRestriction Restriction, bool Starts)> _accessChanges =
        definition.Disputes.SelectMany(dispute => dispute.Fronts).SelectMany(front =>
                (front.AccessRestrictions ?? []).Select(item => (front.RegionId, Restriction: item)))
            .DistinctBy(item => item.Restriction.Id)
            .SelectMany(item => new[] { (item.Restriction.From, item.RegionId, item.Restriction, Starts: true),
                (item.Restriction.Until, item.RegionId, item.Restriction, Starts: false) })
            .ToLookup(item => item.Item1, item => (item.RegionId, item.Restriction, item.Starts));

    // A collapse of relations opens consultations. It cannot by itself create
    // a territorial dispute, an expeditionary force or public backing for war.
    internal string? EscalationObstacle(CountryState actor, string other, double reciprocal,
        DisputeState? dispute, SecurityState state, DateOnly date)
    {
        var id = actor.Id;
        if (actor.Mandate?.ExternalDefense == true) return "Defence is outside the local administration’s mandate.";
        if (state.DefensePacts?.Any(p => p.Since <= date && (p.Owes(id, other) || p.Owes(other, id))) == true)
            return "A mutual defence commitment is still in force.";
        var force = state.Defense.FirstOrDefault(d => d.CountryId == id);
        if (force?.ActivePersonnel is not > 0 || force.Governance?.CanAuthorize == false)
            return "No active force is available for deployment.";
        if (ConflictCalendar.PoliticalBacking(actor) < ConflictCalendar.MinimumBackingForWar)
            return "The government lacks political support for war.";
        var politics = dispute?.Politics;
        if (politics?.Demand is { } demand && (demand.Status == "Pending" ||
            demand.Status == "Accepted" && date < demand.Deadline.AddMonths(6)))
            return "Negotiations or a recent settlement are still in effect.";
        var sustained = politics is { Pressure: >= 72, Months: >= 3 } or { Acute: true } ||
            state.Geopolitics?.Incidents.Any(i => i.On <= date && i.On >= date.AddDays(-90) && i.Pressure >= 60 &&
                (i.First == id && i.Second == other || i.Second == id && i.First == other)) == true;
        if (!sustained && reciprocal > -60)
            return "The dispute has not escalated beyond unilateral hostility.";
        if (_strategy != null)
        {
            var input = dispute == null ? null : _disputes.GetValueOrDefault(dispute.Id);
            if (_overseas?.CanReach(force, other, state, date, _airCampaign) == false ||
                _strategy.OpeningCase(id, other, input, actor, state, state.Defense.ToDictionary(d => d.CountryId),
                    date, verifiedReach: _overseas != null) < 12)
                return "The armed forces cannot sustain a campaign against this country.";
        }
        return null;
    }

    // Political transitions at the end of a monthly close take effect on that
    // date. Do not run that day's military decisions or monthly settlement twice.
    internal SecurityState GovernmentsSettled(SecurityState state, ImmutableArray<CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (_nuclear == null || !scenario.GlobalCalibration || state.NuclearAffairs is not { } affairs) return state;
        var current = _nuclear.ReviewPolicies(affairs, state, date, countries, events, changeOnly: true);
        if (!ReferenceEquals(current, affairs)) state = state with { NuclearAffairs = current };
        return _nuclear.ReviewWarheadControl(state, countries.ToDictionary(c => c.Id, StringComparer.Ordinal),
            date, events, changeOnly: true);
    }

    public SecurityState Open(ImmutableArray<CountryState> countries)
    {
        var governments = countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var defense = definition.Defense.Select(input =>
        {
            var output = _countries[input.CountryId].Regions.Sum(region => region.MonthlyOutputMillions);
            var budget = input.BudgetShare * output;
            var composition = MilitaryAccounting.Open(input, budget);
            var opened = new DefenseState(input.CountryId, input.ActivePersonnel, input.Reserves, budget,
                input.OpeningReadiness, Composition: composition, ServiceSystem: input.Mobilization?.ServiceSystem,
                CommitmentMonths: input.Mobilization?.CommitmentMonths, StandingPayroll: budget * 0.75 * MilitaryAccounting.PayrollShare(composition));
            opened = MilitaryGovernance.Advance(opened, input, governments[input.CountryId], scenario.Start);
            opened = MilitaryAccounting.Revise(opened, input, governments[input.CountryId], output, scenario.Start);
            return _industry == null ? opened : opened with
            {
                Conventional = MissileLogistics.Open(opened, definition.EquipmentEstimates?.GetValueOrDefault(input.CountryId), scenario.Start)
            };
        }).ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var disputes = definition.Disputes.Select(input =>
        {
            var dispute = OpenDispute(input, scenario.Start);
            return dispute with
            {
                Battles = [.. dispute.Battles.Select((battle, index) =>
                ParticipationCalendar.UpdateRoster(battle, input.Fronts[index], governments, scenario.Start, null, defense, existingAtOpening: true))]
            };
        }).ToImmutableArray();
        var active = disputes.SelectMany(dispute => dispute.Battles.Where(battle => !FinishedOrPaused(battle)).SelectMany(battle =>
                (battle.Coalition ?? []).Select(item => item.CountryId).Append(dispute.SideA).Append(dispute.SideB)))
            .ToHashSet(StringComparer.Ordinal);
        var state = new SecurityState([.. definition.Defense.Select(input =>
        {
            var force = defense[input.CountryId];
            return active.Contains(input.CountryId) && force.Governance?.CanContinue != false
                ? force with { ActiveDaysThisMonth = 1 } : force;
        })], disputes, BilateralBaselinesApplied: definition.OpeningRelationships is not null);
        if (_pacts != null) state = state with { DefensePacts = _pacts.Open() };
        if (_stations != null) state = _stations.Open(state, governments);
        if (_nuclear is not null) state = state with { NuclearAffairs = _nuclear.Open(governments) };
        if (_membership is not null) state = _membership.Open(state, scenario.Start);
        if (_aid is not null) state = _aid.Pledge(state, scenario.Start);
        if (_sanctions is not null) state = _sanctions.Advance(state, scenario.Start, null, null);
        if (_intelligence != null) state = _intelligence.Advance(state, governments, scenario.Start, null);
        if (_geopolitics != null)
            state = state with
            {
                Geopolitics = _geopolitics.Review(state, governments, defense, scenario.Start,
                null, null, ImmutableArray.CreateBuilder<WorldEvent>())
            };
        if (_links != null) state = state with { Network = _links.Review(state, scenario.Start) };
        return _carriers.Update(_transport?.Advance(state, governments, scenario.Start) ?? state, scenario.Start);
    }

    public SecurityState RestoreOpening(SecurityState? saved, ImmutableArray<CountryState> countries)
    {
        if (saved is null) return Open(countries);
        saved = RestoreDefense(saved, countries, scenario.Start);
        var known = saved.Disputes.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        if (definition.Disputes.All(item => known.Contains(item.Id))) return saved;
        var fresh = Open(countries);
        var openingActivity = fresh.Defense.ToDictionary(item => item.CountryId, item => item.ActiveDaysThisMonth, StringComparer.Ordinal);
        return saved with
        {
            Disputes = saved.Disputes.AddRange(fresh.Disputes.Where(item => !known.Contains(item.Id))),
            Defense = [.. saved.Defense.Select(item => item with
            {
                ActiveDaysThisMonth = Math.Max(item.ActiveDaysThisMonth,
                    openingActivity.GetValueOrDefault(item.CountryId))
            })]
        };
    }

    public SecurityState RestoreDefense(SecurityState saved, ImmutableArray<CountryState> countries, DateOnly date)
    {
        if (_stations != null) saved = _stations.RestoreSites(saved, date);
        if (saved.DefensePacts is null && _pacts is not null)
        {
            // Decisions under the old rules could support the aggressor. Keep unrelated relief pledges.
            var pacts = _pacts.Open();
            var names = pacts.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            saved = saved with
            {
                DefensePacts = pacts,
                Disputes = [.. saved.Disputes.Select(d => d.PeaceOn == null && d.Politics is { Responses.Length: > 0 } politics
                    ? d with { Politics = politics with { Responses = [.. politics.Responses.Where(r => !names.Contains(r.Basis))] } }
                    : d)]
            };
        }
        if (_nuclear is not null && _nuclear.Restore(saved.NuclearAffairs, countries) is { } affairs &&
            !ReferenceEquals(affairs, saved.NuclearAffairs)) saved = saved with { NuclearAffairs = affairs };
        if (_nuclear != null) saved = _nuclear.SecureStores(saved, date, null);
        saved = RestoreRelationships(saved, date);
        if (saved.Intelligence == null && _intelligence != null)
            saved = saved with { Intelligence = _intelligence.Open(countries, date) };
        if (_industry != null && saved.Defense.Any(f => f.Conventional == null))
            saved = saved with
            {
                Defense = [.. saved.Defense.Select(f => f.Conventional != null ? f : f with
            {
                Conventional = MissileLogistics.Open(f, definition.EquipmentEstimates?.GetValueOrDefault(f.CountryId), date, migrate: true)
            })]
            };
        var stored = saved.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        bool NeedsDeployment(DefenseDefinition item) =>
            item.Composition?.Presence.Any(row => row.Personnel > 0) == true &&
            stored.GetValueOrDefault(item.CountryId)?.Composition?.Formations is null &&
            stored.GetValueOrDefault(item.CountryId)?.Composition?.Presence.Any(row => row.Personnel > 0) != true;
        bool NeedsEstimates(DefenseState state) => scenario.GlobalCalibration &&
            (state.ApprovedMonthlyBudget is null || state.ActivePersonnel is null || state.Reserves is null ||
                state.Composition is null || state.Composition.Services.Any(item => item.Plan.Reserves is null));
        bool NeedsOpeningPolicy(DefenseDefinition item, DefenseState previous) => date == scenario.Start &&
            (item.ActivePersonnel == 0 && previous.ActivePersonnel is > 0 ||
                item.Mobilization is not null && previous.ServiceSystem is null);
        if (definition.Defense.All(item => stored.TryGetValue(item.CountryId, out var previous) && !NeedsOpeningPolicy(item, previous) && !NeedsDeployment(item) &&
            !NeedsEstimates(previous) && (item.Mobilization is null || previous.ServiceSystem is not null) && (item.Governance is null || previous.Governance is not null)))
            return _carriers.Update(_stations?.AssignInlandPorts(saved, date) ?? saved, date);

        var opening = Open(countries).Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var governments = countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var restored = definition.Defense.Select(item =>
        {
            var fresh = opening[item.CountryId];
            if (!stored.TryGetValue(item.CountryId, out var previous) || NeedsOpeningPolicy(item, previous)) return fresh;
            if (NeedsEstimates(previous))
            {
                var budget = previous.ApprovedMonthlyBudget ?? fresh.ApprovedMonthlyBudget;
                var composition = previous.Composition;
                if (composition is not null && fresh.Composition is { } estimates)
                {
                    var plans = estimates.Services.ToDictionary(row => row.Plan.Branch);
                    composition = composition with
                    {
                        Services = [.. composition.Services.Select(row =>
                        {
                            var plan = plans.GetValueOrDefault(row.Plan.Branch)?.Plan;
                            var share = previous.ApprovedMonthlyBudget is null ? plan?.BudgetShare ?? row.Plan.BudgetShare : row.Plan.BudgetShare;
                            return row with
                            {
                                Approved = budget * share,
                                Plan = row.Plan with
                                {
                                    BudgetShare = share,
                                    Reserves = row.Plan.Reserves ?? plan?.Reserves ?? 0
                                }
                            };
                        })]
                    };
                }
                previous = previous with
                {
                    ApprovedMonthlyBudget = budget,
                    ActivePersonnel = previous.ActivePersonnel ?? fresh.ActivePersonnel,
                    Reserves = previous.Reserves ?? fresh.Reserves,
                    Composition = composition ?? fresh.Composition,
                    StandingPayroll = previous.StandingPayroll ?? fresh.StandingPayroll
                };
            }
            if (item.Mobilization is not null && previous.ServiceSystem is null &&
                previous.Reserves == fresh.Reserves && previous.Composition is { } savedRoster && fresh.Composition is { } updatedRoster)
            {
                var reserves = updatedRoster.Services.ToDictionary(row => row.Plan.Branch, row => row.Plan.Reserves);
                previous = previous with
                {
                    ServiceSystem = fresh.ServiceSystem,
                    CommitmentMonths = fresh.CommitmentMonths,
                    Composition = savedRoster with
                    {
                        Services = [.. savedRoster.Services.Select(row => row with
                    {
                        Plan = row.Plan with { Reserves = reserves.GetValueOrDefault(row.Plan.Branch) }
                    })]
                    }
                };
            }
            if (previous.Governance is null && item.Governance is not null)
                previous = MilitaryGovernance.Advance(previous, item, governments[item.CountryId], date,
                    processAppointments: date == scenario.Start);
            if (!NeedsDeployment(item) || fresh.Composition is not { } roster) return previous;
            var active = previous.ActivePersonnel ?? fresh.ActivePersonnel;
            var stationed = roster.Presence.Sum(row => row.Personnel);
            if (active < stationed) return previous;
            var accounts = previous.Composition?.Services.ToDictionary(row => row.Plan.Branch) ?? [];
            var unassigned = active - stationed;
            return previous with
            {
                ActivePersonnel = active,
                Composition = roster with
                {
                    UnassignedPersonnel = unassigned,
                    Services = [.. roster.Services.Select(row =>
                    {
                        var personnel = row.Plan.Branch == MilitaryBranch.Unallocated ? unassigned : row.Plan.Personnel;
                        var account = accounts.GetValueOrDefault(row.Plan.Branch, row);
                        return account with { Plan = account.Plan with { Personnel = personnel, PersonnelEvidence = row.Plan.PersonnelEvidence } };
                    })]
                }
            };
        }).ToImmutableArray();
        saved = saved with { Defense = restored };
        return _carriers.Update(_stations?.AssignInlandPorts(saved, date) ?? saved, date);
    }

    public (SecurityState State, FoodAidAllocation[]? Regions) DeliverAid(WorldState world, SecurityState security, DateOnly month,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events) =>
        _aid?.Deliver(world, security, month, date, events) ?? (security, null);

    public SecurityState RestrictEnergy(SecurityState security, DateOnly month, double[] energyFlows, out string?[]? routeCauses)
    {
        routeCauses = null;
        return _sanctions?.Settle(security, month, energyFlows, out routeCauses) ?? security;
    }

    public (SecurityState State, Dictionary<string, ConflictPressure>? Pressure) CloseConflictEffects(SecurityState security,
        DateOnly month, DateOnly date, ImmutableArray<WorldEvent>.Builder events) =>
        _impacts?.Close(security, month, date, events) ?? (security, null);

    public SecurityState RestrictStaples(SecurityState security, DateOnly month, out double[]? capacities)
    {
        capacities = null;
        if (_sanctions is null || scenario.FoodMarket is not { } market ||
            definition.Sanctions?.Any(item => item.Instrument == SanctionInstrument.Staples) != true) return security;
        capacities = [.. market.Links.Select(link => link.MonthlyCapacity)];
        return _sanctions.Settle(security, month, capacities, out _, SanctionInstrument.Staples);
    }

    public SecurityState MeasureTradeImpacts(SecurityState security, WorldState opening, DateOnly month, bool harvestShortfallEnabled,
        FoodMarket market, FoodMarketState actual, CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? aid,
        IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments, IReadOnlyDictionary<string, long>? presence = null, int[]? owners = null) =>
        _tradeImpacts?.Close(security, opening, month, harvestShortfallEnabled, market, actual, _sanctions!, terminals, aid, harvestAdjustments, presence, owners) ?? security;

    public WorldState OrderTrade(WorldState state, WorldCommand command) =>
        _trade?.Order(state, command) ?? throw new InvalidOperationException("This world has no trade consultations.");

    public SecurityState SettleVitalBalances(SecurityState security, DateOnly month, MigrationState? migration, IReadOnlyList<CountryState>? countries = null, IReadOnlyDictionary<string, DistrictProfile>? districts = null,
        IReadOnlyList<RegionState>? local = null) =>
        _recovery?.SettleVitalBalances(security, month, migration, countries, districts, local) ?? security;

    public (SecurityState State, Dictionary<string, DefenseAllocation> Regions) Close(SecurityState state, DateOnly month,
        WorldState world, IReadOnlyDictionary<string, RegionDefinition[]>? accountingRegions, Dictionary<string, long> presence,
        ImmutableArray<WorldEvent>.Builder events, IReadOnlyDictionary<string, Shipyard>? yards = null)
    {
        var date = month.AddMonths(1);
        var reviews = new Dictionary<string, DefenseReview>(StringComparer.Ordinal);
        var regional = _industry == null ? null : world.Regions.ToDictionary(r => r.Id);
        var condition = (world.PublicMaintenance ?? []).ToLookup(r => r.CountryId);
        var navalRates = yards == null && _industry == null ? null : world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var allocations = new Dictionary<string, DefenseAllocation>(StringComparer.Ordinal);
        var governments = world.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var affairs = _nuclear?.Close(state, governments, month, events);
        var policies = affairs?.Countries.ToBuilder();
        var outputs = world.Regions.ToDictionary(item => item.Id, item => item.NominalOutput, StringComparer.Ordinal);
        var activeGovernments = world.Countries.Where(country => country.Institutions is not { HasState: false } and not { UsesMoney: false })
            .Select(country => country.Id).ToHashSet(StringComparer.Ordinal);
        var recovering = (state.ServiceRecovery ?? []).GroupBy(item => item.ResidentRegionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(item => (double)item.Personnel), StringComparer.Ordinal);
        var benefits = (state.VeteranBenefits ?? []).Where(item => item.FirstMonth <= month && month < item.Until)
            .ToLookup(item => item.CountryId, StringComparer.Ordinal);
        var rates = accountingRegions is null ? null : world.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        var openingPensions = (scenario.Pensions ?? []).ToDictionary(p => p.CountryId);
        var entering = (state.VitalBalances ?? []).ToDictionary(v => v.RegionId,
            v => v.BirthCohorts?.FirstOrDefault(c => c.Year == month.Year - 18)?.Children);
        var children = (state.VitalBalances ?? []).ToDictionary(v => v.RegionId, v => v.ChildrenBelow(15));
        var controllers = ArmyFormations.Controllers(state);
        var factory = _industry == null ? null : new ArmamentFactory(scenario, world, state, governments, controllers);
        if (_industry != null && state.Occupations is { Length: > 0 } occupations)
        {
            var forces = state.Defense.ToDictionary(f => f.CountryId);
            var revised = occupations.ToBuilder();
            foreach (var (i, zone) in occupations.Index())
            {
                if (!regional!.TryGetValue(zone.RegionId, out var region) ||
                    !forces.TryGetValue(zone.Controller, out var occupier)) continue;
                var area = ScenarioIndex.For(scenario).Regions[zone.RegionId];
                var share = OccupationSecurity.Coverage(occupier, zone, area);
                var occupation = state.Disputes.FirstOrDefault(w => w.Id == zone.DisputeId);
                var policy = WarStrategyCalendar.Mandate(occupation?.Chronicle?.Strategy, zone.Controller)?.Limits?.Directive;
                var services = .5 * (region.HealthCoverage + region.EducationCoverage);
                if (policy?.Recovery == "security") { share = Math.Min(1, share * 1.15); services *= .9; }
                if (policy?.Recovery == "services") { share *= .85; services = Math.Min(1, services * 1.1); }
                var barriers = region.Communities is { } d && d.Authority == zone.Controller ? .2 * d.Exclusion : 0;
                var resistance = CampaignEconomy.Resistance(Math.Min(1, zone.Resistance + .18 * zone.ControlLoss), Math.Max(0, region.Satisfaction - barriers),
                    services, share);
                var cooperation = Math.Clamp(.83 * zone.Cooperation + .17 * share * (1 - resistance), 0, 1);
                var parallel = Math.Clamp(zone.ParallelAuthority + .12 * resistance * (1 - share) - .08 * cooperation, 0, 1);
                var insurgency = resistance > (zone.Insurgency ? .42 : .63) && parallel > (zone.Insurgency ? .14 : .27);
                resistance = Math.Clamp(resistance + .04 * parallel - .03 * cooperation, 0, 1);
                var disruption = resistance > .25 && RandomEventCalendar.Sample(scenario.EventSeed, month,
                    zone.BattleId, "resistance") < (insurgency ? .58 : .22) * resistance;
                revised[i] = zone with
                {
                    Resistance = resistance,
                    Disrupted = disruption,
                    Cooperation = cooperation,
                    ParallelAuthority = parallel,
                    Insurgency = insurgency
                };
                if (disruption)
                    events.Add(new($"{date:yyyyMMdd}/resistance/{zone.RegionId}", "occupation_resistance",
                        date, zone.Controller, zone.RegionId, "Odpor proti okupaci",
                        "Místní odboj narušil výrobu a zvýšil náklady vojenské správy.", null, PartnerCountryId: zone.Sovereign));
            }
            state = state with { Occupations = revised.MoveToImmutable() };
        }
        var administration = (state.Occupations ?? []).ToLookup(o => o.Controller);
        var integration = (state.Administration ?? []).Where(a => a.ResidualResistance > 0)
            .ToLookup(a => a.Administrator, a => CampaignAims.Resistance(a, month));
        static IEnumerable<string> Participants(DisputeState war) => war.Members().Select(p => p.CountryId)
            .Append(war.SideA).Append(war.SideB);
        var campaigns = _field == null ? null : GroundCampaign.Current(state.Disputes, date.AddDays(-1));
        var contested = state.Disputes.Where(w => w.PeaceOn == null).SelectMany(w => w.Battles)
            .Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet(StringComparer.Ordinal);
        var survival = state.Disputes.Where(w => w.PeaceOn == null)
            .SelectMany(w => w.Chronicle?.Strategy?.Members ?? [])
            .Where(m => m.Left == null && m.Primary.Priority >= 96).Select(m => m.Country).ToHashSet(StringComparer.Ordinal);
        var conversion = state.Disputes.Where(w => w.PeaceOn == null && !WarStrategyCalendar.Paused(w))
            .SelectMany(w => w.Chronicle?.Strategy?.Members ?? []).Where(m => m.Left == null)
            .GroupBy(m => m.Country).ToDictionary(g => g.Key, g => g.Max(m => m.WarEconomy));
        var effort = state.Disputes.Where(w => WarEffort.Pressure(w) > 0)
            .SelectMany(w => Participants(w).Select(id => (id, Level: WarEffort.Pressure(w) *
                (id == w.SideA || id == w.SideB || w.Partners?.Any(p => p.CountryId == id && p.JointDeclaration) == true ? 1 : .4))))
            .GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.Max(x => x.Level));
        var activeWars = state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null)
            .SelectMany(w => Participants(w).Select(id => (id, w))).ToLookup(x => x.id, x => x.w);
        var localActions = activeWars.Where(g => g.All(WarEffort.LocalLandAction)).Select(g => g.Key).ToHashSet();
        // Keep the national reserve available for any homeland, internal or
        // land-border conflict. Only exclusively remote aggressors depend on lift.
        var expeditions = activeWars.Where(g => g.All(w => w.Initiator == g.Key && w.DomesticOpposition == null &&
            (w.Campaign != null || WarStrategyCalendar.Target(w, g.Key) != null) &&
            !w.Battles.Any(b => b.ClosedOn == null && (b.Administrator == g.Key ||
                _landAccess.Contains((g.Key, b.RegionId)))) &&
            !_landAccess.Any(pair => pair.Item1 == g.Key &&
                _administrators.GetValueOrDefault(pair.Item2) == (w.SideA == g.Key ? w.SideB : w.SideA))))
            .Select(g => g.Key).ToHashSet();
        var standingDown = state.Disputes.Where(w => w.PeaceOn != null && w.PeaceOn <= date &&
            date.DayNumber - w.PeaceOn.Value.DayNumber < 90).SelectMany(Participants).ToHashSet();
        standingDown.ExceptWith(state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null).SelectMany(Participants));
        var defense = state.Defense.Select(item =>
        {
            var hasAuthority = activeGovernments.Contains(item.CountryId);
            var utilization = tuning?.Invoke(month).DefenseUtilization ?? .75;
            var industry = conversion.GetValueOrDefault(item.CountryId);
            var mobilization = item.ActiveDaysThisMonth > 0 || item.Deployment?.Theatres.Any(t => t.Assigned > 0) == true
                ? effort.GetValueOrDefault(item.CountryId) : item.Assembly != null ? .18 : 0;
            var strategic = StrategicReview.Last(governments[item.CountryId]);
            if (strategic != null)
                utilization += (1 - utilization) * strategic.Alert * (.25 + .45 * strategic.Interests.Defence);
            if (governments[item.CountryId].Politics?.Direction is { } course)
            {
                utilization = Math.Clamp(utilization + .2 * course.Defence, 0, 1);
                if (course.Draft is { } draft)
                    item = item with { ServiceSystem = draft ? "Conscription" : "Volunteer" };
            }
            if (hasAuthority && item.Orders?.ReservePercent is > 0 and { } share && !standingDown.Contains(item.CountryId))
                mobilization = Math.Max(mobilization, share / 100d);
            utilization += (1 - utilization) * mobilization;
            var treasury = governments[item.CountryId].PublicAccounts;
            var ceiling = EquipmentMarket.MonthlyAuthority(item, treasury?.Law);
            var spending = ceiling * (utilization + (1 - utilization) * Math.Max(0, item.ActiveDaysThisMonth - item.ActivityDiscount) / days);
            spending += treasury?.Law.Authorized(month, "Conflict") ?? 0;
            if (!hasAuthority) spending = item.ApprovedMonthlyBudget.HasValue ? 0 : null;
            var country = _countries[item.CountryId];
            IReadOnlyList<RegionDefinition> accountable = accountingRegions is null ? country.Regions : accountingRegions[item.CountryId];
            var pensionShare = (openingPensions.GetValueOrDefault(item.CountryId)?.OpeningBeneficiaries ?? 0) /
                (double)Math.Max(1L, country.Regions.Sum(r => r.Population));
            var eligible = RetirementRules.Eligible(governments[item.CountryId]);
            var workers = accountable.Select(region =>
            {
                var delta = presence.GetValueOrDefault(region.Id);
                var govt = governments[item.CountryId];
                var (working, pension) = WorldEngine.PopulationBases(govt.Development, region.Population, delta,
                    children.GetValueOrDefault(region.Id), world.Migration, region.Id);
                var delayed = Math.Round(pension * pensionShare * (1 - eligible));
                var share = (region.Opening ?? _countries[_administrators[region.Id]].Opening ?? OpeningStatistics.Default).LaborForceShare;
                return Math.Max(0, (region.Population + working + delayed) * share - recovering.GetValueOrDefault(region.Id));
            }).ToArray();
            var totalWorkers = workers.Sum();
            var fiscalQuote = rates?.GetValueOrDefault(country.CurrencyId) ?? 1;
            var localQuotes = accountable.Select(region => rates?.GetValueOrDefault(_countries[_administrators[region.Id]].CurrencyId) ?? 1).ToArray();
            var nominal = accountable.Select((region, index) => region.MonthlyOutputMillions / localQuotes[index]).Sum();
            if (nominal == 0 && spending.HasValue) spending = 0;
            var veteranBenefits = hasAuthority && nominal > 0
                ? benefits[item.CountryId].Sum(entry => entry.Recipients * entry.MonthlyBenefitMillions) : 0;
            var personnel = hasAuthority ? Math.Min(item.ActivePersonnel ?? 0, Math.Max(0, totalWorkers - 1)) : 0;
            var input = _defense[item.CountryId];
            if (_industry != null)
            {
                var people = Math.Max(1, accountable.Sum(r => (double)r.Population));
                double Gap(Func<RegionState, double> read) =>
                    Math.Clamp(1 - accountable.Sum(r => r.Population * read(regional![r.Id])) / people, 0, 1);
                var infrastructure = condition[item.CountryId].Where(r => r.Kind is not (PublicCapacityKind.Education or PublicCapacityKind.Healthcare))
                    .Select(r => 1 - r.Condition).DefaultIfEmpty().Average();
                var review = DefensePolitics.Review(governments[item.CountryId], item, month,
                    Gap(r => r.EducationCoverage), Gap(r => r.HealthCoverage), Math.Clamp(infrastructure, 0, 1),
                    accountable.Select((r, i) => outputs[r.Id] * fiscalQuote / localQuotes[i]).Sum(),
                    navalRates![country.CurrencyId], hasAuthority && nominal > 0 &&
                    input.BudgetRevisions?.Any(r => r.ApprovedOn == month.AddMonths(1)) != true, events, industry);
                reviews.Add(item.CountryId, review);
                spending += review.Vote?.Approved ?? 0;
            }
            var standingPayroll = item.StandingPayroll ?? input.BudgetShare * country.Regions.Sum(region => region.MonthlyOutputMillions)
                * 0.75 * MilitaryAccounting.PayrollShare(MilitaryAccounting.Open(input, null));
            if (scenario.GlobalCalibration && month.Month == 1 && item.Governance?.CanAuthorize == true &&
                input.BranchAssignments is not { Length: > 0 } && item.Composition != null &&
                MilitaryAccounting.StaffReview(item.Composition, month) is { } assignment)
                input = input with { BranchAssignments = [assignment] };
            var existential = survival.Contains(item.CountryId);
            var campaign = item.ActiveDaysThisMonth == 0 ? null : campaigns?.GetValueOrDefault(item.CountryId);
            var campaignDays = campaign?.Days ?? 0;
            var targets = campaign?.Regions ?? Enumerable.Empty<string>();
            var depots = campaignDays == 0 && item.MobilizedPersonnel == 0 && item.Orders?.ReservePercent is not > 0 ? [] : country.Regions
                .Where(r => controllers.GetValueOrDefault(r.Id, country.Id) == country.Id &&
                    !(state.BufferRegions ?? []).Contains(r.Id) && !contested.Contains(r.Id))
                .ToArray();
            var expeditionOnly = expeditions.Contains(item.CountryId) &&
                !state.Occupations.GetValueOrDefault([]).Any(o => o.Sovereign == item.CountryId);
            var hub = expeditionOnly && depots.Length > 0
                ? _overseas?.ReplacementHub(item, depots.Select(r => r.Id).ToHashSet()) : null;
            var depot = hub ?? depots.MaxBy(r => _field?.DepotScore(r, targets) ?? r.Population)?.Id;
            int? equipped = null;
            if (scenario.GlobalCalibration && (campaignDays >= 30 || item.Orders?.ReservePercent > 0) && item.Composition != null)
            {
                static double Ready(EquipmentInventoryEntry e) => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? e.Count ?? 0;
                var ready = EquipmentRoster.DetailedAt(definition, item.CountryId, month, item)
                    .Concat(EquipmentRoster.PurchasesAt(item, month)).Where(e =>
                        e.Category is EquipmentCategory.Artillery or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Tanks)
                    .Sum(Ready);
                // Light infantry can train with basic equipment. Each ready heavy system
                // can support one additional squad in the monthly training rotation.
                equipped = (int)Math.Min(int.MaxValue, ready * CampaignModel.SquadSize + (item.ActivePersonnel ?? 0) * .015);
            }
            var callupLimit = CommandLaw.CallupCeiling(governments[item.CountryId], item, date);
            if (callupLimit > 0 && CommandLaw.Profile(governments[item.CountryId])?.ExecutiveReserveLimit != null &&
                state.Disputes.Any(w => w.Initiator == item.CountryId && w.Involves(item.CountryId) &&
                    w.OpeningConsent is { Permitted: true, Basis: not ConsentBasis.Scenario })) callupLimit = null;
            foreach (var war in state.Disputes)
            {
                if (war.Initiator != item.CountryId || war.WarSince == null || war.PeaceOn != null ||
                    WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, item.CountryId, true)?.Limits?.Directive
                        is not { Callup: < 100 } directive) continue;
                var authorized = (int)Math.Min(int.MaxValue,
                    ((item.Reserves ?? 0) + (double)item.MobilizedPersonnel) * directive.Callup / 100);
                callupLimit = Math.Min(callupLimit ?? int.MaxValue, authorized);
            }
            var drawdown = item.MobilizedPersonnel > 0 ? state.Disputes
                .Where(w => w.Initiator == item.CountryId && w.PeaceOn <= date && w.PeaceOn > date.AddDays(-180))
                .OrderByDescending(w => w.PeaceOn).Select(w => WarStrategyCalendar.Mandate(w.Chronicle?.Strategy, item.CountryId))
                .FirstOrDefault(m => m?.Term == governments[item.CountryId].GovernmentTerm)?.Limits?.Directive?.Withdrawal : null;
            var next = MilitaryAccounting.Settle(item with { StandingPayroll = standingPayroll }, input, month, spending, totalWorkers, hasAuthority,
                _field != null && standingDown.Contains(item.CountryId), existential, campaignDays, mobilization, industry, depot,
                scenario.GlobalCalibration ? (int)Math.Min(int.MaxValue,
                    accountable.Sum(r => entering.GetValueOrDefault(r.Id) ?? r.Population / 65d) / 12) : null, equipped, localActions.Contains(item.CountryId),
                expeditionOnly, callupLimit, drawdown);
            if (_evolution != null && next.LastCallups > 0)
                events.Add(new($"{date:yyyyMMdd}/mobilization/{item.CountryId}", "reserve_callup", date,
                    item.CountryId, null, "Reservists called up", FormattableString.Invariant($"{next.LastCallups} reservists called up."), null));
            if (next.LastReleases > 0 && (standingDown.Contains(item.CountryId) || item.Orders?.ReservePercent != null))
                events.Add(new($"{date:yyyyMMdd}/demobilization/{item.CountryId}", "demobilization", date,
                    item.CountryId, null, "Demobilization", FormattableString.Invariant($"{next.LastReleases} returned to reserve."), null));
            if (scenario.GlobalCalibration && next.Composition?.LastStaffingChange == month)
                events.Add(new($"{date:yyyyMMdd}/staff_review/{item.CountryId}", "staff_review", date, item.CountryId,
                    null, "Staffing review completed", "Unposted staff changed departments within the existing payroll.", null));
            if (yards != null)
                next = MaritimeAccounts.Account(next, month, navalRates![country.CurrencyId],
                    accountable.Where(r => yards.ContainsKey(r.Id)).Select(r => yards[r.Id]), opening: false);
            if (scenario.GlobalCalibration) next = ServiceTechnology.Invest(next, month);
            var stationed = (item.Composition?.Presence ?? []).Concat(item.RegionalStaff ?? []).GroupBy(row => row.RegionId)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.Personnel), StringComparer.Ordinal);
            var localPersonnel = accountable.Select((region, index) =>
                Math.Min(stationed.GetValueOrDefault(region.Id), Math.Max(0, workers[index]))).ToArray();
            var assignedPersonnel = localPersonnel.Sum();
            var stationedScale = assignedPersonnel > 0 ? Math.Min(1, personnel / assignedPersonnel) : 0;
            var drivers = (item.DeploymentSupply?.Regions.Sum(r => r.Warehouse?.Incoming.Tons ?? 0) ?? 0) * .18;
            var remaining = Math.Max(0, Math.Min(totalWorkers, personnel + drivers) - assignedPersonnel * stationedScale);
            var available = totalWorkers - assignedPersonnel * stationedScale;
            for (var index = 0; index < accountable.Count; index++)
            {
                var region = accountable[index];
                var conversionWeight = nominal > 0 ? region.MonthlyOutputMillions / (nominal * fiscalQuote) : 0;
                var publicCost = (spending ?? 0) * conversionWeight;
                var stationedHere = localPersonnel[index] * stationedScale;
                var additionalPersonnel = available > 0 ? remaining * Math.Max(0, workers[index] - stationedHere) / available : 0;
                var localPay = (next.LastPayroll ?? 0) * conversionWeight;
                allocations.Add(region.Id, new(publicCost, localPay, stationedHere + additionalPersonnel,
                    recovering.GetValueOrDefault(region.Id), veteranBenefits * conversionWeight));
            }
            next = DeploymentLogistics.Close(next);
            if (factory != null) next = factory.Route(next);
            next = EquipmentPurchasing.Settle(next, month.AddMonths(1), hasAuthority,
                region => controllers.GetValueOrDefault(region, _administrators[region]) == item.CountryId, events,
                factory == null ? null : order => factory.Reserve(item.CountryId, order));
            var government = governments[item.CountryId];
            var price = scenario.GlobalCalibration ? government.Development?.Observation.PriceIndex ?? 1 : 1;
            var policyCost = 0d;
            if (policies is not null && policies.TryGetValue(item.CountryId, out var position))
            {
                if (factory != null)
                    position = _nuclear!.Programme(position, government, next, state, date, navalRates![country.CurrencyId], events,
                        world.Power?.Countries.GetValueOrDefault(item.CountryId)?.Nuclear);
                policyCost = _nuclear!.Expense(next, position);
                policies[item.CountryId] = position with { PolicySpending = policyCost };
            }
            if (_industry != null)
            {
                var zones = administration[item.CountryId];
                var burden = Math.Min(1, .32 * integration[item.CountryId].Sum() + zones.Sum(o =>
                {
                    var scale = _field?.Capacity(o.RegionId) is { } capacity
                        ? Math.Min(1, capacity / Math.Max(1, .05 * (item.ActivePersonnel ?? 0))) : 1;
                    return scale * (.07 + .24 * o.Resistance + (o.Disrupted ? .14 : 0) +
                        .09 * o.ParallelAuthority + (o.Insurgency ? .12 : 0) - .035 * o.Cooperation);
                }));
                var active = Math.Clamp((item.ActiveDaysThisMonth - item.ActivityDiscount) / days, 0, 1);
                var funding = (spending ?? 0) / Math.Max(.001, item.ApprovedMonthlyBudget ?? 0);
                funding *= 1 - .55 * (treasury?.Delay(BudgetChapter.Defence) ?? 0);
                var stores = CampaignEconomy.Stores(item, Math.Max(active, mobilization * .8), funding, government.Development?.InputCoverage ?? 1,
                    burden, zones.Select(o => o.Resistance).Concat(integration[item.CountryId]).DefaultIfEmpty().Max(),
                    NationalPlanning.Weight(government.Progress?.Course, "Security"));
                // Earmark operating funds within the already posted appropriation.
                var administrationCost = Math.Max(0, (spending ?? 0) - (next.LastPayroll ?? 0) - policyCost) * .35 * burden;
                policyCost += administrationCost;
                next = next with { Stores = stores with { AdministrationSpending = administrationCost } };
                if (stores.Availability < .8 && item.Stores?.Availability is not < .8)
                    events.Add(new($"{date:yyyyMMdd}/stores/{item.CountryId}", "military_shortage", date,
                        item.CountryId, null, "Nedostatek vojenských zásob", "Zásobování omezuje bojeschopnost armády.", null));
            }
            var supplied = 0d;
            var donated = 0d;
            foreach (var war in state.Disputes)
            {
                if (war.PeaceOn != null || war.WarSince == null || war.Politics?.Backing is not { } backing) continue;
                if (backing.Sponsor == item.CountryId) donated += backing.Effort;
                if (backing.Recipient == item.CountryId) supplied += backing.Effort;
            }
            policyCost += Math.Min(.1, donated) * Math.Max(0, (spending ?? 0) - (next.LastPayroll ?? 0) - policyCost);
            next = DefenseReadiness.Settle(next, input, month, spending,
                country.Regions.Sum(region => region.MonthlyOutputMillions) * price, policyCost);
            if (supplied > 0 && hasAuthority)
                next = next with { Readiness = next.Readiness + (100 - next.Readiness) * Math.Min(.025, supplied) };
            if (scenario.GlobalCalibration)
            {
                var output = accountable.Select((r, i) => outputs[r.Id] * fiscalQuote / localQuotes[i]).Sum();
                next = ServiceCalendar.Close(next, input, government, state, country, totalWorkers, output,
                    spending ?? 0, veteranBenefits, month, hasAuthority, events, reviews.GetValueOrDefault(item.CountryId));
            }
            return next with
            {
                ActiveDaysThisMonth = 0,
                ActivityDiscount = 0,
                LastMonthlySpending = spending,
                SettledMonth = month,
                LastVeteranBenefits = veteranBenefits
            };
        }).ToImmutableArray();
        if (_industry is not null)
            defense = _industry.Close(world, state, month, defense, allocations, accountingRegions, reviews, events);
        if (factory != null) defense = factory.Close(defense, date);
        if (_industry != null)
            foreach (var force in defense)
            {
                var scars = force.Sustainment?.Capacity?.LabourScar ?? 0;
                var plantConversion = Math.Max(force.Stores?.Conversion ?? 0, (force.Sustainment?.Conversion ?? 0) * .7);
                if (plantConversion <= .001 && scars <= .001) continue;
                var labourGap = Math.Clamp(force.MobilizedPersonnel / Math.Max(1d, force.ActivePersonnel ?? 0), 0, 1);
                // Additional shifts use spare civilian plant and labour, after defence firms.
                IReadOnlyList<RegionDefinition> districts = accountingRegions == null ?
                    _countries[force.CountryId].Regions : accountingRegions[force.CountryId];
                foreach (var district in districts)
                {
                    if (!allocations.TryGetValue(district.Id, out var entry)) continue;
                    allocations[district.Id] = entry with
                    {
                        CapitalShare = entry.CapitalShare + (1 - entry.CapitalShare) * .055 * plantConversion,
                        LaborShare = entry.LaborShare + (1 - entry.LaborShare) * ((.036 + .024 * labourGap) * plantConversion + .014 * scars +
                            .013 * labourGap * Math.Clamp(district.IndustrialShare, 0, 1))
                    };
                }
            }
        foreach (var (region, workers) in recovering)
            allocations.TryAdd(region, new(0, 0, 0, RecoveringWorkers: workers));
        if (_stations != null)
        {
            state = _stations.Update(state with { Defense = defense }, governments, month.AddMonths(1),
                rates: world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar));
            defense = state.Defense;
        }
        return (state with
        {
            Defense = defense,
            NuclearAffairs = affairs is null ? null : affairs with { Countries = policies!.ToImmutable() },
            VeteranBenefits = state.VeteranBenefits?.RemoveAll(item =>
            item.Until.DayNumber - month.DayNumber <= days)
        }, allocations);
    }

    public WorldState OrderArmy(WorldState world, WorldCommand command) => _deployments is not null &&
        command.Kind is "army-split" or "army-merge" && command.Army is { DestinationRegionId: null }
        ? ArmyFormationOperations.Order(world, command)
        : throw new InvalidOperationException("Only local formation reorganization is supported.");

    public SecurityState Advance(SecurityState state, ImmutableArray<CountryState> countries, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, MigrationState? migration = null, IReadOnlyList<RegionState>? regions = null, CivilTransportState? civil = null,
        ImmutableArray<CurrencyState> currencies = default, ConstitutionalState? constitution = null)
    {
        var clock = new SettlementTimer(military: true);
        var detail = SettlementTimer.Detailed();
        var existing = state.Disputes.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (region, restriction, starts) in _accessChanges[date])
        {
            const string type = "regional_access_restriction";
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{restriction.Id}");
            var cause = starts ? null : FormattableString.Invariant($"{restriction.From:yyyy-MM-dd}-{type}-{restriction.Id}");
            events.Add(new(id, type, date, _administrators[region], region,
                starts ? "Regional accessibility is restricted" : "Regional accessibility restriction expires",
                restriction.Reason, cause));
        }
        var governments = countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        // Keep the opening base register and the initial formations in sync.
        // Post border detachments on the first operational day, before movement.
        if (_field != null && date.DayNumber == scenario.Start.DayNumber + 1)
            state = _field.OpeningContact(state, date);
        state = ConflictRecoveryCalendar.AdvanceServiceRecovery(state, governments, date, events);
        var disputes = state.Disputes.AddRange(definition.Disputes.Where(item => !existing.Contains(item.Id))
            .Select(item => OpenDispute(item, date)));
        var forces = state.Defense.Select(item =>
        {
            var input = _defense[item.CountryId];
            if (scenario.GlobalCalibration && date.Day == 1 && item.ActivePersonnel > 0 &&
                item.Governance is { PendingAppointment: null } staff && input.Governance is { } governance &&
                governance.Appointments is not { Length: > 0 } && MilitaryGovernance.ReviewDue(item.CountryId,
                    scenario.Start, staff.CommanderSince, date))
            {
                var proposal = new CommanderAppointment($"office-{item.CountryId}-{date.Year}", date, date.AddDays(30),
                    $"Defense staff · {item.CountryId} · {date.Year}");
                input = input with { Governance = governance with { Appointments = [proposal] } };
            }
            item = MilitaryGovernance.Advance(item, input, governments[item.CountryId], date, events);
            if (input.BudgetRevisions is { IsEmpty: false } || item.PendingBudget is not null)
                item = MilitaryAccounting.Revise(item, input, governments[item.CountryId],
                    _countries[item.CountryId].Regions.Sum(region => region.MonthlyOutputMillions), date, events);
            var composition = input.Composition;
            var opening = item.Composition ?? MilitaryAccounting.Open(input, item.ApprovedMonthlyBudget);
            var presence = MilitaryAccounting.Move(opening, composition, date);
            if (presence == opening) return presence == item.Composition ? item : item with { Composition = presence };
            const string type = "military_presence_changed";
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{item.CountryId}"), type, date,
                item.CountryId, null, "Regional military presence changed", "An aggregate reassignment took effect.", null));
            return item with { Composition = presence };
        }).ToImmutableArray();
        if (_membership is not null) state = _membership.Advance(state, date, events);
        if (_trade is not null) state = _trade.Advance(state, date, events, countries);
        (disputes, var decisions) = _voting.Advance(disputes, state.InternationalDecisions, state.Memberships, governments, date, events);
        state = state with { InternationalDecisions = decisions };
        if (scenario.Id == "world-2000")
        {
            state = WarProduction.Open(scenario, state with { Defense = forces, Disputes = disputes }, date, events, _links, governments);
            forces = state.Defense;
            disputes = state.Disputes;
        }
        if (_aid is not null) state = _aid.Pledge(state, date, events);
        if (_sanctions is not null) state = _sanctions.Advance(state, date, governments, events);
        var defense = forces.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        if (_pacts != null)
        {
            state = _pacts.Review(state with { Disputes = disputes }, governments, defense, date, events, constitution);
            disputes = state.Disputes;
        }
        if (date.Day == 1 && _geopolitics != null)
            state = state with
            {
                Geopolitics = _geopolitics.Review(state with { Disputes = disputes },
                governments, defense, date, constitution, regions, events)
            };
        var review = (date.DayNumber - scenario.Start.DayNumber) % 7 == 0;
        if (_links != null && (state.Network == null || date.Day == 1 && state.Network.Reviewed < date))
        {
            state = state with { Disputes = disputes };
            state = state with { Network = _links.Review(state, date, events) };
        }
        var bilateralIssues = scenario.GlobalCalibration && (date.Day == 1 || review) ? new BilateralIssues(definition, state, date) : null;
        if (_calendar is not null && date.Day == 1)
        {
            var observations = regions?.ToDictionary(r => r.Id, StringComparer.Ordinal);
            disputes = [.. disputes.Select(dispute => _calendar.Review(dispute, state, governments, defense, bilateralIssues!, date, events, observations))];
        }
        clock.Next("diplomacy");
        detail.Next("other");
        if (_viability != null && _strategy != null)
            disputes = _viability.Advance(disputes, state, governments, defense, date, events);
        if (_strategy != null && date.Day == 1)
            disputes = [.. disputes.Select(d => _strategy.Review(d, state, governments, defense, date, events))];
        if (scenario.Id == "world-2000" && disputes.Any(d => d.WarSince != null && d.PeaceOn == null))
            disputes = [.. disputes.Select(d => CoalitionSettlement.Review(d, governments, defense, date, events, scenario.EventSeed))];
        var coalitions = scenario.Id == "world-2000" && (review || date.Day == 1 || disputes.Any(d => CoalitionDiplomacy.Due(d, date)))
            ? new CoalitionDiplomacy(scenario, state with { Disputes = disputes }, constitution, governments, defense, date, events)
            : null;
        disputes = [.. disputes.Select(dispute =>
        {
            if (coalitions != null && CoalitionDiplomacy.Due(dispute, date))
                return coalitions.Negotiate(dispute, opening: false);
            if (dispute.PeaceOn != null && coalitions?.Opposed(dispute.SideA, dispute.SideB) == true) return dispute;
            var renewed = ReviewRenewal(dispute, _disputes[dispute.Id], state.Administration,
                governments, defense, date, events, state.NuclearAffairs);
            return renewed.WarSince == date && renewed.PeaceOn == null && dispute.PeaceOn != null && coalitions != null
                ? coalitions.Negotiate(renewed, opening: true) : renewed;
        })];
        if (state.Network is { } talks &&
            (date.Day == 1 && (!talks.Agendas.IsEmpty || !talks.Conferences.IsEmpty) || talks.Conferences.Any(c => c.Active)))
            state = RegionalConferences.Advance(state with { Disputes = disputes }, date, review, governments, _disputes, events);
        (disputes, var ceasefireOffers) = CeasefireNegotiations.Advance(disputes, state.CeasefireOffers, governments, date, events);
        state = state with { CeasefireOffers = ceasefireOffers };
        if (_overseas != null)
        {
            disputes = _overseas.Link(disputes, state, date, events);
            disputes = _overseas.Theatres(disputes, state, defense, date, events);
        }
        disputes = RegionalConflicts(disputes, governments, defense, date, events, state, civil);
        var islandReview = review && (state.Occupations ?? []).Any(o =>
            PopulationScope.Separate(o.Sovereign, o.RegionId) && o.CessionOn == null && o.WithdrawalOn == null);
        if (_field != null && disputes.Any(d => d.PeaceOn == null && d.WarSince != null &&
            (islandReview || date.Day == 1 || FieldOperations.NeedsApproach(d, date) ||
             review && FieldOperations.ReviewAfterBattle(d, date))))
        {
            var currentFronts = state with { Disputes = disputes, Defense = forces };
            var rear = new MovementDay(scenario, currentFronts, governments, date, civil, _transport?.RegionalLosses(state));
            var busy = disputes.Where(d => d.PeaceOn == null).SelectMany(d => d.Battles)
                .Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet();
            disputes = [.. disputes.Select(d =>
            {
                if (!_disputes[d.Id].Modeled || CeasefireNegotiations.General(d, ceasefireOffers, date)) return d;
                if (FieldOperations.NeedsApproach(d, date)) return _field.Approach(d, state, date, events, rear);
                if (islandReview || date.Day == 1)
                {
                    var relief = _field.IslandRelief(d, state, rear, events);
                    if (!ReferenceEquals(relief, d)) return relief;
                }
                if (review || date.Day == 1)
                {
                    var next = _field.FollowUp(d, currentFronts, rear, events, busy);
                    if (!ReferenceEquals(next, d)) return next;
                }
                if (date.Day != 1) return d;
                var redirected = _field.Redirect(d, state, rear, events);
                return ReferenceEquals(redirected, d) ? _field.Expand(d, state, date, events, rear) : redirected;
            })];
        }
        if (_field != null && review)
            disputes = [.. disputes.Select(d => _field.ReviewCommand(d, state, constitution, governments, defense, date, events))];
        var plans = disputes.Select(dispute =>
        {
            var input = _disputes[dispute.Id];
            var trustA = review ? _aid?.RecipientTrust(state, date, dispute.SideA, dispute.SideB) ?? 0 : 0;
            var trustB = review ? _aid?.RecipientTrust(state, date, dispute.SideB, dispute.SideA) ?? 0 : 0;
            return PlanDispute(input, dispute, governments, defense, trustA, trustB, review, date, events, bilateralIssues, state, coalitions);
        }).ToArray();
        // Sharing a convoy does not give a different government a veto over peace.
        foreach (var group in plans.Index().Where(x => x.Item.State is { Campaign: not null, PeaceOn: null } w &&
            w.Members().Any(m => m.JointPeace))
            .GroupBy(x => x.Item.State.Campaign!.Id))
            if (group.Any(x => !x.Item.Peace))
                foreach (var (index, plan) in group.Where(x => !x.Item.Lapsed && x.Item.State.Surrender?.SignedOn == null)) plans[index] = plan with { Peace = false };
        var assignments = plans.Where(p => !p.Peace && p.State is { Campaign: not null, PeaceOn: null })
            .Select(p => p.State).GroupBy(d => d.Campaign!.Id).Select(OverseasCalendar.Command)
            .SelectMany(war =>
            {
                var c = war.Campaign!;
                return c.Initiators.Concat(c.Allies).Append(c.Defender).Distinct()
                    .Where(id => !CampaignViability.GroundClosed(war, id)).SelectMany(id =>
                    c.Operations(id).Select(op => (id, campaign: op.Theatre != null && op.LandingBattle != null && !war.Involves(id)
                        ? op with { LandingBattle = null } : op)));
            })
            .ToLookup(x => x.id, x => x.campaign);
        IEnumerable<ParticipationRequest> Requests(DisputeState war, BattleState battle, FrontDefinition front)
        {
            var members = ParticipationCalendar.Requests(war, battle, front, date)
                .Where(p => !CampaignViability.GroundClosed(war, p.CountryId) || _administrators[battle.RegionId] == p.CountryId)
                .Where(p => _defense.GetValueOrDefault(p.CountryId)?.ProtectiveGuard != true ||
                    _administrators[battle.RegionId] == p.CountryId);
            if (_field?.Limited(war, battle) == true) return _field.Limit(battle, members, defense);
            if (WarEffort.LocalObjective(war))
                return members.Select(p => p with { Commitment = p.Commitment * .3 });
            var effort = WarEffort.Pressure(war);
            if (effort > 0)
                members = members.Select(p => p with
                {
                    Commitment = Math.Min(1, p.Commitment *
                    (1 + (WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, p.CountryId)?.WarEconomy ?? 0) * 1.5 +
                        effort * Math.Min(1.5, (battle.ActiveDays + 7) / 42d) +
                        (WarStrategyCalendar.OperationalTarget(war, p.CountryId) == battle.RegionId ? .3 * effort : 0)))
                });
            if (war.Chronicle?.Strategy == null || war.Battles.Length < 2) return members;
            return members.Select(p => p.CountryId != war.Initiator ? p : p with
            {
                Commitment = WarStrategyCalendar.Commitment(war, battle, _disputes[war.Id], p.CountryId, p.Commitment, defense.GetValueOrDefault(p.CountryId), date)
            });
        }
        clock.Next("strategy");
        detail.Next("other");
        MovementDay? traffic = null;
        IEnumerable<ParticipationRequest> combatRequests;
        if (_deployments is not null)
        {
            var controllers = ArmyFormations.Controllers(state);
            var jobs = plans.SelectMany(plan => plan.Battles.Where(item => item.Active ||
                item.Battle is { Suspended: true, ClosedOn: null, CeasefireUntil: null } &&
                governments[plan.State.SideA].Institutions?.HasState != false &&
                defense.GetValueOrDefault(plan.State.SideA)?.Governance?.CanContinue != false &&
                (plan.State.DomesticOpposition is not null || governments[plan.State.SideB].Institutions?.HasState != false &&
                    defense.GetValueOrDefault(plan.State.SideB)?.Governance?.CanContinue != false)).Select(item => (plan, item))).ToArray();
            var requests = new ArraySegment<FormationFront>[jobs.Length];
            var regionalRosters = new ParticipationRequest[jobs.Length][];
            void Prepare(int index)
            {
                var (plan, item) = jobs[index];
                var control = controllers.GetValueOrDefault(item.Battle.RegionId, _administrators[item.Battle.RegionId]);
                var participants = Requests(plan.State, item.Battle, item.Front).ToArray();
                var report = WarEffort.PlanningReport(item.Battle, date);
                // A regional operation awaiting political approval cannot send
                // a new invasion force across the border. The existing guard
                // stays at home. An approved front waiting only for contact
                // still has an active plan, even if yesterday was quiet.
                var pendingMandate = !item.Active && item.Battle is { LocalParties: not null, ActiveDays: 0 };
                var waiting = AwaitingThreat(plan.State, item.Battle, control, participants, defense, date);
                // Control and the first opponent depend on the complete
                // roster, including participants filtered out of dispatch.
                var firstA = participants.FirstOrDefault(p => p.Side == ConflictSide.A).CountryId;
                var firstB = participants.FirstOrDefault(p => p.Side == ConflictSide.B).CountryId;
                var controlsA = false;
                var controlsB = false;
                foreach (var p in participants)
                {
                    if (p.CountryId != control) continue;
                    if (p.Side == ConflictSide.A) controlsA = true;
                    else controlsB = true;
                }
                var interstate = plan.State.DomesticOpposition == null &&
                    (plan.State.Initiator != null || WarEffort.InheritedFront(plan.State));
                var limited = _field?.Limited(plan.State, item.Battle) == true;
                // Only unrestricted local rosters are independent of changes to
                // the forces during movement. Keep the full diplomatic request,
                // before selecting which allies can actually send columns.
                if (item.Active && item.Battle.LocalParties != null && !limited)
                    regionalRosters[index] = participants;
                var reinforce = _field != null && interstate && item.Battle.CeasefireUntil == null &&
                    !WarStrategyCalendar.Paused(plan.State);
                // A regional operation can have a funded march long before its first
                // field report. Only its local belligerents may complete that march.
                var assembling = item.Active && !limited && item.Battle is { LocalParties: not null, ActiveDays: 0 };
                var naval = item.Front.IncludesNavalEquipment || _field != null && _coastal.Contains(item.Battle.RegionId);
                var effort = WarEffort.Pressure(plan.State);
                double momentum = 0;
                var entries = requests[index].AsSpan();
                var count = 0;
                foreach (var p in participants)
                {
                    if (defense.GetValueOrDefault(p.CountryId)?.Governance?.CanContinue == false ||
                        p.CountryId != control && (pendingMandate || waiting && !plan.State.Opposes(p.CountryId, control, date))) continue;
                    if (count == 0) momentum = report?.Sectors.Average(s => s.Momentum) ?? 0;
                    var left = p.Side == ConflictSide.A;
                    var principal = p.CountryId == (left
                        ? item.Battle.LocalParties?.SideA ?? plan.State.SideA
                        : item.Battle.LocalParties?.SideB ?? plan.State.SideB);
                    entries[count++] = new(item.Battle.Id, item.Battle.RegionId, p.CountryId, p.Commitment, naval,
                        control == p.CountryId || (left ? controlsB : controlsA), report?.Side(p.Side),
                        reinforce && (report != null || assembling && principal),
                        Limited: limited,
                        Objective: WarStrategyCalendar.OperationalTarget(plan.State, p.CountryId) == item.Battle.RegionId ||
                            item.Battle.LocalParties == null && plan.State.Initiator == p.CountryId &&
                                plan.State.Campaign?.PortBattle == item.Battle.Id,
                        ActiveDays: item.Battle.ActiveDays, Effort: effort,
                        Opponent: interstate ? left ? firstB : firstA : null,
                        Contact: report?.Side(left ? ConflictSide.B : ConflictSide.A).Engaged ?? 0,
                        Flank: p.Side, Principal: principal,
                        Retreat: (left ? -1 : 1) * momentum);
                }
                requests[index] = requests[index][..count];
            }
            var regionalLosses = _transport?.RegionalLosses(state);
            var planned = state with { Disputes = [.. plans.Select(plan => plan.State)], Defense = forces };
            Dictionary<string, FormationFront[]> fronts;
            // Each worker owns a disjoint slice. Consume the rows in battle order
            // and keep only the national plans after returning the scratch space.
            var room = jobs.Sum(job => ParticipationCalendar.RequestCapacity(job.item.Front));
            var buffer = ArrayPool<FormationFront>.Shared.Rent(room);
            try
            {
                var offset = 0;
                for (var i = 0; i < jobs.Length; i++)
                {
                    var size = ParticipationCalendar.RequestCapacity(jobs[i].item.Front);
                    requests[i] = new(buffer, offset, size);
                    offset += size;
                }
                var requestWorkers = PlanningWorkers(jobs.Length, plans.Length, Environment.ProcessorCount);
                if (requestWorkers > 1)
                    Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = requestWorkers }, Prepare);
                else for (int i = 0; i < jobs.Length; i++) Prepare(i);
                traffic = new(scenario, planned, governments, date, civil, regionalLosses)
                { EvacuationDemand = DepotTransport.CivilDemand(scenario, planned, date) };
                _field?.ConcentrateSupport(requests, row =>
                {
                    var (plan, item) = jobs[row];
                    var standing = item.Battle.LocalParties == null
                        ? _disputes[plan.State.Id].Fronts.FirstOrDefault(f => f.RegionId == item.Battle.RegionId)?.Coalition
                        : null;
                    return (plan.State, item.Battle, standing);
                }, defense, traffic, _overseas);
                fronts = ReliefPlanning.Request(requests, defense, state, date);
            }
            finally
            {
                ArrayPool<FormationFront>.Shared.Return(buffer, clearArray: true);
            }
            traffic.Fronts = fronts.Values.SelectMany(g => g).ToLookup(f => f.BattleId,
                f => (f.CountryId, f.Flank, f.AidRequested));
            var staging = Preparations(planned, traffic);
            var activeWars = plans.Where(p => !p.Peace && p.State is { WarSince: not null, PeaceOn: null, DomesticOpposition: null })
                .Select(p => p.State).ToArray();
            // Only independent, read-only national plans run concurrently. Commit
            // in roster order before reserving any shared transport or route.
            var warsByCountry = activeWars.SelectMany(w => w.Members().Select(m => m.CountryId)
                .Append(w.SideA).Append(w.SideB).Concat(w.Campaign?.Initiators ?? [])
                .Concat(w.Campaign?.Allies ?? []).Distinct().Select(id => (id, w))).ToLookup(x => x.id, x => x.w);
            var proposed = new ForceBudget?[forces.Length];
            var reviewIndex = scenario.Id == "world-2000" && activeWars.Length > 0
                ? new ForcePlanning.ReviewIndex(activeWars, defense) : null;
            var layouts = new RegionalOperations.Layouts();
            void Propose(int i)
            {
                var force = forces[i];
                var id = force.CountryId;
                var wars = scenario.Id == "world-2000" ? warsByCountry[id].ToArray() : [];
                if (ForcePlanning.Review(force, wars, fronts.GetValueOrDefault(id) ?? [], defense, date,
                    regionalOperations, layouts, reviewIndex) is not { } plan) return;
                if (_defense[id].Logistics is { } transport)
                    plan = plan with { MovementCapacity = DeploymentLogistics.MovementLimit(force with { Deployment = plan }, transport, date) };
                proposed[i] = plan;
            }
            var proposalWorkers = PlanningWorkers(warsByCountry.Count, jobs.Length, Environment.ProcessorCount);
            if (proposalWorkers > 1)
                Parallel.For(0, forces.Length, new ParallelOptions { MaxDegreeOfParallelism = proposalWorkers }, Propose);
            else for (var i = 0; i < forces.Length; i++) Propose(i);
            var allocations = new Dictionary<string, ForceBudget>();
            for (var i = 0; i < proposed.Length; i++)
                if (proposed[i] is { } plan) allocations[forces[i].CountryId] = plan;
            clock.Next("allocation");
            detail.Next("other");
            if (allocations.Count > 0) regionalOperations.Coordinate(allocations, activeWars, traffic);
            detail.Next("coordinate");
            if (allocations.Count > 1)
                RegionalOperations.ShareTransport(allocations, activeWars, defense, traffic,
                    id => _defense[id].Logistics is { } policy && defense[id].Composition != null ?
                        (int)Math.Min(int.MaxValue, DeploymentLogistics.FundedCapacity(defense[id], policy, date, double.PositiveInfinity)) : 0);
            detail.Next("share");
            if (_overseas != null) traffic.Joint.Allocate(_overseas, traffic, activeWars, defense);
            detail.Next("jointAllocation");
            traffic.IndexSectors(allocations.Values);
            if (_field != null && (fronts.Count > 0 || staging.Count > 0)) traffic.BeginMarches(regions, forecast);
            detail.Next("begin");
            // Planning reads a frozen map. Shared transport, political effects
            // and event ordering remain in the serial roster pass below.
            var workers = PlanningWorkers(fronts.Count, jobs.Length, Environment.ProcessorCount);
            var closed = workers > 1 ? traffic.ClosedForPlanning() : null;
            var movementPlans = new (DefenseState Force, FormationFront[] Fronts)[forces.Length];
            void PrepareMovement(int index)
            {
                var force = forces[index];
                var id = force.CountryId;
                // Proposals have finished reading the national arrays. The
                // per-battle lookup already holds the original commitments.
                var sectors = fronts.GetValueOrDefault(id) ?? [];
                var allocation = allocations.GetValueOrDefault(id);
                if (allocation != null || force.Deployment != null) force = force with { Deployment = allocation };
                if (allocation != null)
                    for (int i = 0; i < sectors.Length; i++)
                    {
                        var f = sectors[i];
                        sectors[i] = f with { Commitment = ForcePlanning.Share(force, f.BattleId, f.Commitment, traffic) };
                    }
                movementPlans[index] = (_field?.Plan(force, sectors, state, traffic, closed) ?? force, sectors);
            }
            if (workers > 1)
                Parallel.For(0, forces.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, PrepareMovement);
            else for (int i = 0; i < forces.Length; i++) PrepareMovement(i);
            detail.Next("plan");
            var deployedForces = ImmutableArray.CreateBuilder<DefenseState>(forces.Length);
            foreach (var (commanded, sectors) in movementPlans)
            {
                var force = commanded;
                var id = force.CountryId;
                var deployed = _deployments.Advance(commanded, state, sectors,
                    governments[force.CountryId].Institutions?.HasState != false && force.Governance?.CanContinue != false,
                    date, events, traffic, _defense[force.CountryId].Logistics, staging.GetValueOrDefault(force.CountryId),
                    assignments[force.CountryId]);
                detail.Next("deployments");
                if (_overseas != null)
                {
                    var guards = assignments[id].Any(c => c.Defender == id) ?
                        _overseas.IslandAlerts(deployed, activeWars, traffic).ToArray() : [];
                    detail.Next("islands");
                    deployed = _overseas.Move(deployed, assignments[force.CountryId], traffic, _defense[force.CountryId].Logistics,
                        governments[force.CountryId].Institutions?.HasState != false && force.Governance?.CanContinue != false,
                        date, events, guards.Length == 0 ? sectors : [.. guards, .. sectors]);
                    detail.Next("overseas");
                }
                var dispatched = _defense[force.CountryId].Logistics is { } policy
                    ? DeploymentLogistics.Advance(deployed, policy, regionalLosses, date, events, sectors, traffic) : deployed;
                detail.Next("logistics");
                deployedForces.Add(dispatched);
            }
            forces = deployedForces.MoveToImmutable();
            detail.Next("last");
            forces = traffic.Joint.Settle(forces);
            clock.Next("movement");
            detail.Next("other");
            defense = forces.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
            IEnumerable<ParticipationRequest> AfterMovement()
            {
                for (var index = 0; index < jobs.Length; index++)
                {
                    var (plan, item) = jobs[index];
                    if (!item.Active) continue;
                    var roster = regionalRosters[index] ?? Requests(plan.State, item.Battle, item.Front);
                    foreach (var member in roster) yield return member;
                }
            }
            combatRequests = AfterMovement();
        }
        else combatRequests = plans.SelectMany(plan => plan.Battles.Where(item => item.Active)
            .SelectMany(item => Requests(plan.State, item.Battle, item.Front)));
        var allocated = ParticipationCalendar.Allocate(combatRequests.Select(p =>
                defense.GetValueOrDefault(p.CountryId) is { Deployment: not null } f ?
                    p with { Commitment = ForcePlanning.Share(f, p.BattleId, p.Commitment, traffic) } : p), defense, landOnly: _field != null);
        var inventory = new Dictionary<string, EquipmentInventoryEntry[]>(StringComparer.Ordinal);
        if (_field != null && traffic != null)
        {
            FieldOperations.PlanFreight(definition, allocated, defense, traffic, inventory);
            _field.PlanSupply(plans.SelectMany(plan => plan.Battles.Where(item => item.Active && item.Reason != null)
                .Select(item => (plan.State, item.Battle))), allocated, defense, traffic, regions);
        }
        detail.Next("combat.supply");
        // Freeze ordnance and participants before any front draws on shared supplies.
        // Workers write to their own slots. Effects are always applied in plan order.
        var engagements = plans.SelectMany(p => p.Battles).Where(b => b.Active && b.Reason != null).ToArray();
        var prepared = new PreparedBattle[engagements.Length];
        int contestedBattles = 0, participantsInCombat = 0;
        for (var index = 0; index < engagements.Length; index++)
        {
            ImmutableArray<BattleParticipation> members = [.. allocated[engagements[index].Battle.Id]];
            prepared[index] = new(members, null);
            if (members.Any(m => m.Side == ConflictSide.A) && members.Any(m => m.Side == ConflictSide.B))
            {
                contestedBattles++;
                participantsInCombat += members.Length;
            }
        }
        var equipmentCountries = prepared.SelectMany(item => item.Members).Select(m => m.CountryId)
            .Distinct().Where(id => !inventory.ContainsKey(id)).ToArray();
        var gearRows = new EquipmentInventoryEntry[equipmentCountries.Length][];
        void Equip(int i)
        {
            var country = equipmentCountries[i];
            var force = defense.GetValueOrDefault(country);
            gearRows[i] = FieldOperations.WithPurchases(EquipmentRoster.DetailedAt(definition, country, date, force), force, date);
        }
        int inventoryWorkers = PlanningWorkers(equipmentCountries.Length, participantsInCombat, Environment.ProcessorCount);
        if (inventoryWorkers > 1)
            Parallel.For(0, equipmentCountries.Length, new ParallelOptions { MaxDegreeOfParallelism = inventoryWorkers }, Equip);
        else for (int i = 0; i < equipmentCountries.Length; i++) Equip(i);
        for (int i = 0; i < equipmentCountries.Length; i++) inventory.Add(equipmentCountries[i], gearRows[i]);
        if (traffic != null) traffic.Inventory = inventory;
        void Evaluate(int index)
        {
            var members = prepared[index].Members;
            if (!members.Any(m => m.Side == ConflictSide.A) || !members.Any(m => m.Side == ConflictSide.B)) return;
            var order = engagements[index];
            prepared[index] = new(members, Calculate(order.Battle, order.Front, members, defense, date, inventory, traffic));
        }
        detail.Next("combat.equipment");
        var battleWorkers = PlanningWorkers(contestedBattles, participantsInCombat, Environment.ProcessorCount);
        if (battleWorkers > 1)
            Parallel.For(0, engagements.Length, new ParallelOptions { MaxDegreeOfParallelism = battleWorkers }, Evaluate);
        else
            for (var index = 0; index < engagements.Length; index++) Evaluate(index);
        detail.Next("combat.evaluate");
        var calculations = new Dictionary<BattlePlan, PreparedBattle>(prepared.Length, ReferenceEqualityComparer.Instance);
        for (var index = 0; index < prepared.Length; index++) calculations.Add(engagements[index], prepared[index]);
        var updates = ImmutableArray.CreateBuilder<BattleDay>();
        var updatedDisputes = plans.Select(plan => ResolveDispute(plan, calculations, defense, review, date, events, updates, traffic, state)).ToImmutableArray();
        if (traffic?.OpeningStores is { } stocks) forces = FieldOperations.SettleOpening(forces, stocks, updates);
        if (traffic?.AntiTankIssues is { Count: > 0 } antiTank)
            forces = [.. forces.Select(f => antiTank.TryGetValue(f.CountryId, out var issue)
                ? f with { Conventional = issue.Conventional, Depots = issue.Depots } : f)];
        detail.Next("combat.resolve");
        var active = updates.Where(item => item.Calculation is not null).SelectMany(item => item.Participation ?? [])
            .Select(item => item.CountryId).ToHashSet(StringComparer.Ordinal);
        if (_overseas != null) updatedDisputes = _overseas.Contact(updatedDisputes, defense, date, active, events, ceasefireOffers, traffic);
        var results = state with
        {
            Disputes = updatedDisputes,
            BattleUpdates = updates.DrainToImmutable(),
            FieldLogistics = traffic == null ? state.FieldLogistics : traffic.Logistics
        };
        clock.Next("combat");
        detail.Next("other");
        return FinishDay(results with { Defense = forces });

        SecurityState FinishDay(SecurityState current)
        {
            if (_administration is not null) current = _administration.Advance(current, date, governments, events);
            current = (_territorialControl ??= new(_administrators, _disputes, scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id))).Advance(current, date, events, governments, constitution);
            if (_field != null) current = TerritorialControl.WithdrawnLines(current, date);
            if (_strategy != null && current.Disputes.Any(w => w.PeaceOn == null && w.WarSince != null))
                current = current with { Disputes = [.. current.Disputes.Select(w => WarStrategyCalendar.RefreshControl(w, current, date))] };
            if (_strategic is not null) current = _strategic.Advance(current, date, _diplomacy, events);
            var threats = DepotSecurity.Assess(scenario, current, date, traffic);
            var depotReports = ImmutableArray.CreateBuilder<DepotReport>();
            if (_nuclear != null)
            {
                current = _nuclear.EvacuateStores(current, threats, date, depotReports, traffic);
                current = _nuclear.SecureStores(current, date, events);
                current = _nuclear.ReviewWarheadControl(current, governments, date, events, traffic);
            }
            detail.Next("control");
            if (_airOperations is not null) current = _airOperations.Advance(current, date, events);
            detail.Next("airOps");
            if (_airCampaign != null) current = _airCampaign.Advance(current, date, events);
            // Confirmed losses must reduce the available inventory before today's decisions.
            if (_nuclear != null) current = _nuclear.ReviewCustody(current, date, events);
            detail.Next("airCampaign");
            var activity = ConflictCharges.Activity(current, _evolution != null ? date : null);
            current = current with
            {
                Defense = [.. current.Defense.Select(item => active.Contains(item.CountryId) || activity.ContainsKey(item.CountryId)
                    ? item with
                    {
                        ActiveDaysThisMonth = item.ActiveDaysThisMonth + 1,
                        ActivityDiscount = item.ActivityDiscount + (1 - activity.GetValueOrDefault(item.CountryId, 1))
                    } : item)]
            };
            if (_field != null && !current.BattleUpdates.IsDefault) current = _field.Inventory(current, date);
            detail.Next("inventory");
            if (_nuclear is not null)
                current = _nuclear.Advance(current, governments, date, _diplomacy, events);
            if (_intelligence != null) current = _intelligence.Advance(current, governments, date, events, currencies);
            detail.Next("intelligence");
            if (_field != null) current = FieldOperations.ClearMines(current, date);
            detail.Next("mines");
            if (_impacts is not null) current = _impacts.Accumulate(current, date, migration, events, state, governments);
            clock.Next("air-and-recovery");
            detail.Next("other");
            var changes = new List<ServiceChange>();
            if (_recovery is not null) current = _recovery.CountServiceLosses(current, date, events, migration, changes, state, regions, civil?.Maritime);
            detail.Next("losses");
            // Count survivors in tomorrow's deployment balance. The battle
            // reports and transport already consumed still belong to today.
            if (current.Defense.Any(f => f.Deployment != null))
            {
                var accounts = new ForcePlanning.Accounts(results, date, traffic);
                current = current with
                {
                    Defense = [.. current.Defense.Select(f => accounts.Close(f, _defense[f.CountryId].Logistics,
                        defense[f.CountryId].Composition))]
                };
            }
            detail.Next("combat.account");
            if (_evolution != null) current = _evolution.Record(state, current, date, events, currencies, changes);
            detail.Next("evolution");
            if (scenario.Id == "world-2000") current = WarProduction.Close(scenario, current, date, events, governments);
            // Close today's combat issues and air losses before dividing the remaining stock.
            current = AmmunitionLedger.Retire(scenario, current, date, depotReports);
            current = AmmunitionLedger.EvacuateStores(scenario, current, threats, date, depotReports, traffic);
            current = AmmunitionLedger.Inspect(scenario, current, date, depotReports);
            current = DepotTransport.Advance(scenario, current, traffic, date, depotReports);
            current = DepotSecurity.Record(current, date, depotReports, events);
            detail.Next("production");
            if (_stations != null) current = _stations.Reconcile(current, date);
            detail.Next("stations");
            var finished = _carriers.Update(_transport?.Advance(current, governments, date, events, traffic) ?? current, date, advance: true);
            if (_links != null && (review || finished.Disputes.Any(w => w.WarSince == date || w.PeaceOn == date) ||
                    finished.Network?.Conferences.Any(c => c.Changed == date) == true))
            {
                finished = map.RefreshConnections(finished, date, events);
                finished = RegionalConferences.Resolve(finished, date, events);
            }
            clock.Next("accounts");
            detail.Next("other");
            return StaffReports.Close(ForwardSupply.Close(finished, date), date, governments);
        }
    }

    internal static int Stabilization(DisputeState dispute) =>
        21 + Math.Min(28, 2 * dispute.Members().Count() +
            3 * dispute.Battles.Count(b => b.ClosedOn == null && b.ActiveDays > 0) +
            (dispute.Chronicle?.Strategy?.Disagreement >= 20 ? 7 : 0));

    private sealed record BattlePlan(BattleState Battle, FrontDefinition Front, bool Active, string? Reason);
    internal const string ExpiredMandate = "War mandate expired after prolonged inactivity";

    private sealed record DisputePlan(DisputeState State, ImmutableArray<BattlePlan> Battles, bool Peace = false,
        bool Ceasefire = false, bool Lapsed = false);

    private DisputePlan PlanDispute(DisputeDefinition input, DisputeState dispute, Dictionary<string, CountryState> countries,
        Dictionary<string, DefenseState> defense, double trustA, double trustB, bool review, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, BilateralIssues? bilateralIssues, SecurityState security, CoalitionDiplomacy? coalitions)
    {
        var affairs = security.NuclearAffairs;
        if (dispute.PeaceOn is not null) return new(dispute, []);
        var issueA = input.Modeled ? bilateralIssues?.Pressure(dispute.SideA, dispute.SideB) ?? 0 : 0;
        var issueB = input.Modeled ? bilateralIssues?.Pressure(dispute.SideB, dispute.SideA) ?? 0 : 0;
        if (input.Modeled && date.Day == 1 && dispute.WarSince is null)
            dispute = ReviewRegionalRelations(dispute, input, issueA, issueB, trustA, trustB, date, events);
        if (dispute.Escalation is null || date.Day == 1 || dispute.MediationOfferedOn == date || _diplomacy.IsGuaranteeBoundary(date))
            dispute = _diplomacy.Review(dispute, date, affairs: affairs);
        var assessment = dispute.Escalation is { IsEmpty: false } reviews ? reviews[^1] : null;
        var channels = _mediation[dispute.Id];
        foreach (var channel in channels.Where(item => item.From == date))
        {
            const string type = "mediation_channel_opened";
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{channel.Id}"), type, date, dispute.SideA, null,
                "Mediation channel opens", $"{channel.Mediator} opened a channel for talks in {dispute.Name}.", null));
        }
        var votedMediation = dispute.MediationOfferedOn is { } offered && date.DayNumber - offered.DayNumber < 45 ? 10 : 0;
        var directMediation = channels.Where(item => item.IsAvailable(date)).Select(item => item.PoliticalSupport).DefaultIfEmpty().Max();
        var mediation = Math.Max(votedMediation, directMediation) +
            Math.Min(15, dispute.Politics?.Responses.Sum(response => response.Mediation) ?? 0);
        var (restraintA, restraintB) = NuclearDiplomacy.Restraint(affairs, dispute, assessment);
        var costA = (assessment?.ViewedByA.PoliticalCost ?? 0) + mediation + restraintA;
        var costB = (assessment?.ViewedByB.PoliticalCost ?? 0) + mediation + restraintB;
        if (_evolution != null && (date.Day == 1 || review && dispute.Chronicle is
            { FirstContact: null, Operation.Talks: not null, Strategy.Accepted: true }))
            dispute = _evolution.Negotiate(dispute, date, countries[dispute.SideA], countries[dispute.SideB]);
        var sideA = countries[dispute.SideA];
        var sideB = dispute.DomesticOpposition is { } opposition ? sideA with { GovernmentSupport = opposition.PublicSupport } : countries[dispute.SideB];
        var forceA = defense.GetValueOrDefault(dispute.SideA);
        var forceB = dispute.DomesticOpposition is null ? defense.GetValueOrDefault(dispute.SideB) : null;
        var readinessA = forceA?.Readiness ?? 50;
        var readinessB = dispute.DomesticOpposition?.Readiness ?? forceB?.Readiness ?? 50;
        var canAuthorize = forceA?.Governance?.CanAuthorize != false && forceB?.Governance?.CanAuthorize != false;
        var stateAuthority = sideA.Institutions?.HasState != false && sideB.Institutions?.HasState != false;
        if (dispute.WarSince is null)
        {
            if (!review) return new(dispute, []);
            DisputePlan Block(string reason) => new(RecordBlock(dispute, date, reason), []);
            if (!stateAuthority) return Block("No state authority");
            if (dispute.Politics?.Demand is { } demand &&
                (demand.Status == "Pending" || demand.Status == "Accepted" && demand.Deadline.AddMonths(6) > date))
                return Block(demand.Status == "Pending" ? "Ultimatum pending" : "Concessions accepted");
            if ((costA >= 20 || costB >= 20) && Math.Min(dispute.AttitudeA, dispute.AttitudeB) <= -40 &&
                (dispute.LastConsultation is not { } last || date.DayNumber - last.DayNumber >=
                    (dispute.Politics?.Demand is { Status: "Refused" } ? 90 : 30)))
            {
                var reason = FormattableString.Invariant($"Consultations offered after reviewing the political cost of escalation ({costA:N0} / {costB:N0})");
                Publish(events, dispute, date, "crisis_consultations", "Governments open crisis consultations", reason);
                return new(_diplomacy.Review(RecordBlock(dispute, date, "Consultations") with
                {
                    LastConsultation = date,
                    Decision = reason,
                    AttitudeA = Math.Min(100, dispute.AttitudeA + 2),
                    AttitudeB = Math.Min(100, dispute.AttitudeB + 2)
                }, date, affairs: affairs), []);
            }
            var (initiator, reasonBlocked) = ConflictCalendar.Decision(dispute, countries, defense, affairs);
            if (initiator is null && input.Modeled)
            {
                // Incident pressure must pass the full crisis review, including deterrence and talks.
                if (bilateralIssues?.Incident(dispute.SideA, dispute.SideB) != null || dispute.DomesticOpposition != null)
                    return Block(reasonBlocked);
                var mandateA = Escalates(issueA, dispute.AttitudeA + trustA, costA, sideA, forceA);
                var mandateB = Escalates(issueB, dispute.AttitudeB + trustB, costB, sideB, forceB);
                if (!mandateA && !mandateB) return Block(reasonBlocked);
                initiator = mandateA && (!mandateB || dispute.AttitudeA + trustA <= dispute.AttitudeB + trustB) ? dispute.SideA : dispute.SideB;
            }
            else if (initiator is null && (dispute.AttitudeA + trustA > -60 - costA / 2 || dispute.AttitudeB + trustB > -60 - costB / 2 ||
                ConflictCalendar.PoliticalBacking(sideA) < 50 || ConflictCalendar.PoliticalBacking(sideB) < 50 || !canAuthorize))
                return Block(reasonBlocked);
            if (dispute.DomesticOpposition == null && initiator != null &&
                CampaignAims.Restricted(countries[initiator], initiator == dispute.SideA ? dispute.SideB : dispute.SideA))
                return Block("Postwar settlement");
            if (initiator != null && dispute.DomesticOpposition == null)
            {
                var other = initiator == dispute.SideA ? dispute.SideB : dispute.SideA;
                if (CommandLaw.DefensiveOnly(countries[initiator])) return Block("Constitutional defence mandate");
                if (security.Preparations?.Any(p => p.Country == initiator && p.Opponent == other) == true)
                    return Block("Assembly and supplies");
                if (PreparatoryReadiness.Deterred(security, initiator, other, date, 1.55))
                    return Block("Attack deterred");
            }
            if (coalitions?.Opposed(dispute.SideA, dispute.SideB) == true) return Block("Already opposing coalitions");
            if (initiator != null && dispute.DomesticOpposition == null &&
                defense.GetValueOrDefault(initiator) is { } preparing &&
                preparing.AssemblyFor(initiator == dispute.SideA ? dispute.SideB : dispute.SideA) is { } muster &&
                date.DayNumber - muster.Since.DayNumber < 90 &&
                (preparing.Readiness < 55 || muster.Ammunition < preparing.ActivePersonnel * .004))
                return new(RecordBlock(dispute, date, "Assembly and supplies") with { Decision = "Waiting for assembly and supplies" }, []);
            if (_strategy != null && initiator != null && dispute.DomesticOpposition == null &&
                _strategy.OpeningCase(initiator, initiator == dispute.SideA ? dispute.SideB : dispute.SideA,
                    input, countries[initiator], security, defense, date) < 12)
                return new(RecordBlock(dispute, date, "Military feasibility") with { Decision = "Military objectives out of reach", LastConsultation = date }, []);
            if (dispute.DomesticOpposition == null && _strategy != null)
            {
                DeploymentConsent? Approve(string country) => DeploymentAuthorization.Opening(countries[country],
                    _countries[country].Charter, date, crisis: (country == dispute.SideA ? dispute.AttitudeA : dispute.AttitudeB) <= -95);
                var consent = Approve(initiator ?? dispute.SideA);
                if (initiator == null && consent is not { Permitted: false }) consent = Approve(dispute.SideB);
                dispute = dispute with { OpeningConsent = consent };
                if (consent is { Permitted: false }) return Block("Deployment authorization denied");
            }
            var decision = dispute.DomesticOpposition is not null ? "Domestic political negotiations broke down"
                : initiator is null ? "Both governments authorized armed participation"
                : $"{_countries[initiator].Name} authorized escalation of a sustained bilateral dispute";
            dispute = dispute with
            {
                WarSince = date,
                Responsibility = null,
                Initiator = dispute.DomesticOpposition == null ? initiator : null,
                Battles = map.OpenFronts(input, date, actor: initiator, focus: bilateralIssues?.Focus(dispute.SideA, dispute.SideB)),
                Decision = decision,
                Politics = dispute.Politics is { } crisis ? ConflictCalendar.Mark(crisis, date, decision) : null
            };
            if (coalitions != null) dispute = coalitions.Negotiate(dispute, opening: true);
            if (_evolution != null)
                Publish(events, dispute, date, "mandate_opened", "Political mandate issued", decision);
            else if (initiator is null) Publish(events, dispute, date, "war_opened", "War begins", decision);
            else events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-war_opened-{dispute.Id}"),
                "war_opened", date, initiator, null, "War begins", decision, null,
                PartnerCountryId: dispute.DomesticOpposition != null ? null :
                    initiator == dispute.SideA ? dispute.SideB : dispute.SideA));
        }

        if (_strategy != null)
            dispute = _strategy.Review(dispute, security, countries, defense, date, events);
        var deploying = dispute.Initiator is { } lead && FieldOperations.EnRoute(dispute, defense.GetValueOrDefault(lead));
        var canExtend = input.Modeled && date.Day == 1 && !WarStrategyCalendar.Paused(dispute) &&
            !CeasefireNegotiations.General(dispute, security.CeasefireOffers, date) &&
            !CeasefireNegotiations.Between(dispute, dispute.SideA, dispute.SideB);
        if (canExtend && dispute.Initiator != null && dispute.DomesticOpposition == null && !deploying &&
            !DeploymentAuthorization.Restricted(dispute, dispute.Initiator) &&
            dispute.Chronicle is { QuietDays: >= 35, FirstContact: null } &&
            dispute.Battles.Any(b => b.LocalParties == null && b.Suspended && b.ClosedOn == null && b.CeasefireUntil == null))
        {
            var nextSite = map.OpenFronts(input, date, dispute.ActiveWarId, expand: true)
                .FirstOrDefault(b => b.Administrator != dispute.Initiator &&
                    !dispute.Battles.Any(old => old.RegionId == b.RegionId) &&
                    (_landAccess.Contains((dispute.Initiator, b.RegionId)) || _coastal.Contains(b.RegionId)));
            if (nextSite != null)
            {
                dispute = dispute with
                {
                    Battles = [.. dispute.Battles.Select(b => b.LocalParties == null && b.ClosedOn == null && b.Suspended && b.ActiveDays == 0
                    ? b with { ClosedOn = date, Outcome = "Deployment redirected" } : b), nextSite],
                    Campaign = null
                };
                Publish(events, dispute, date, "front_redirected", "Deployment redirected",
                    "The original front remained inaccessible.", nextSite);
            }
        }
        if (_calendar is not null && canExtend &&
            !WarStrategyCalendar.Secured(dispute) && dispute.Battles.Count(b => b.LocalParties == null) < input.Fronts.Length &&
            date.DayNumber - dispute.WarSince!.Value.DayNumber >= 45 && dispute.Battles.Any(battle =>
                battle.LocalParties == null && battle.ActiveDays >= 21 && !FinishedOrPaused(battle)) && dispute.Politics is { } politics &&
            politics.GoalA != "Seek a settlement" && politics.GoalB != "Seek a settlement" && politics.Pressure >= 72 &&
            (dispute.Initiator == null || !GeneralStaff.Holding(defense.GetValueOrDefault(dispute.Initiator)?.Council, date)) &&
            CampaignCommand.CanExpand(dispute, dispute.Initiator == null ? null : defense.GetValueOrDefault(dispute.Initiator)))
        {
            var target = dispute.Initiator is { } actor ? WarStrategyCalendar.Target(dispute, actor) : null;
            var next = map.OpenFronts(input, date, dispute.ActiveWarId, expand: true)
                .OrderByDescending(b => b.RegionId == target).FirstOrDefault(b =>
                !dispute.Battles.Any(old => old.RegionId == b.RegionId && (old.LocalParties == null || old.ClosedOn == null)) &&
                (_field == null || input.DomesticOpposition != null ||
                 _landAccess.Contains((b.Administrator == dispute.SideA ? dispute.SideB : dispute.SideA, b.RegionId))));
            if (next != null)
            {
                const string expanded = "Unresolved crisis spreads to a second region";
                dispute = dispute with
                {
                    Battles = dispute.Battles.Add(next),
                    Decision = expanded,
                    Politics = ConflictCalendar.Mark(politics, date, expanded)
                };
                Publish(events, dispute, date, "crisis_spreads", expanded, politics.Cause, next);
            }
        }
        var seekA = dispute.Politics?.GoalA == "Seek a settlement";
        var seekB = dispute.Politics?.GoalB == "Seek a settlement";
        var wantsPeace = review && stateAuthority && (input.OpeningPeaceReviewOn is not { } earliest || date >= earliest ||
                dispute.EarlierWars is { IsEmpty: false }) &&
            dispute.AllQuietSince is { } quiet && date.DayNumber - quiet.DayNumber >= (_calendar is not null && input.Modeled ? 90 : 30) &&
            (seekA || WantsTalks(sideA, dispute.Battles.Select(front => Math.Max(front.PeakExhaustionA, front.ExhaustionA)).DefaultIfEmpty().Max(), costA) || dispute.AttitudeA >= -20) &&
            (seekB || WantsTalks(sideB, dispute.Battles.Select(front => Math.Max(front.PeakExhaustionB, front.ExhaustionB)).DefaultIfEmpty().Max(), costB) || dispute.AttitudeB >= -20);
        var process = dispute.Chronicle;
        var dynamic = _evolution != null && process != null;
        if (dynamic)
        {
            var cleared = ConflictEvolution.Approved(process!) && CoalitionSettlement.Approved(dispute);
            var historic = input.OpeningPeaceReviewOn is not { } gate || date >= gate || dispute.EarlierWars is { IsEmpty: false };
            // Ratification needs a quiet interval and a check of unresolved withdrawals.
            var bloodless = process is { FirstContact: null, ServiceDeaths: 0, CivilDeaths: 0, Operation: not null } &&
                !input.OngoingAtOpening && input.WarSince == null && !dispute.Battles.Any(b => b.ActiveDays > 0) &&
                !(security.Occupations ?? []).Any(o => dispute.Opposes(o.Controller, o.Sovereign));
            var stabilization = bloodless ? 7 : Stabilization(dispute);
            if (process!.Operation is { } current)
            {
                var barrier = !stateAuthority ? "No state authority" : !historic ? "Existing commitments" :
                    !CoalitionSettlement.Approved(dispute) ? "Coalition consent" :
                    process.Strategy?.Accepted != true ? "Settlement terms" : process.Rounds < 2 ? "Second reading" :
                    process.ConsentA < 55 ? dispute.SideA : process.ConsentB < 55 ? dispute.SideB :
                    !cleared ? "Faction consent" : process.QuietDays < stabilization ||
                    process.Strategy.AcceptedOn > date.AddDays(-stabilization) ? "Ceasefire monitoring" : "Ratification";
                dispute = dispute with
                {
                    Chronicle = process with
                    {
                        Operation = current with
                        {
                            SettlementBarrier = current.Talks != null || process.Strategy?.Accepted == true ||
                        process.Strategy?.FrozenSince != null ? barrier : null
                        }
                    }
                };
            }
            wantsPeace = review && stateAuthority && historic && cleared &&
                (process!.Strategy?.AcceptedOn is { } signed ? process.QuietDays >= stabilization && date.DayNumber - signed.DayNumber >= stabilization :
                dispute.Battles.IsEmpty || dispute.Campaign != null && dispute.Battles.All(FinishedOrPaused) ? process!.QuietDays >= (dispute.Campaign?.Theatre != null ? 21 : 2) :
                    process!.QuietDays >= (input.Modeled ? ConflictEvolution.QuietPeriod : 30) &&
                    (wantsPeace || process.QuietDays >= 150));
            if (stateAuthority && historic && cleared && process.QuietDays >= stabilization &&
                (process.Strategy?.AcceptedOn is not { } assent || date.DayNumber - assent.DayNumber >= stabilization) &&
                RegionalConferences.Ratified(security, dispute))
                wantsPeace = true;
        }
        // An unsuccessful mandate can lapse independently of another signatory.
        // Never time out an inherited war, an occupation or a progressing convoy.
        var lapse = !wantsPeace && input.Modeled && !input.OngoingAtOpening && input.WarSince == null && process != null &&
            !(dispute.Initiator is { } author && WarStrategyCalendar.Mandate(process.Strategy, author, active: true)
                is { PeaceMode: "manual" or "objective", OpenToPeace: false }) &&
            (process.FirstContact == null && process.Operation is { } op ? CampaignViability.Expired(op, date) :
                review && process.Strategy == null && process.QuietDays >= 365 && !deploying);
        var capitulation = dispute.Surrender?.SignedOn == date ? dispute.Surrender.Kind : null;
        if (capitulation != null) lapse = false;
        wantsPeace = capitulation != null || lapse || wantsPeace && CoalitionSettlement.Approved(dispute);
        var battles = ImmutableArray.CreateBuilder<BattlePlan>(dispute.Battles.Length);
        var agreed = false;
        var allies = CollectiveDefense.Mandates(dispute);
        for (var index = 0; index < dispute.Battles.Length; index++)
        {
            var battle = dispute.Battles[index];
            var local = battle.LocalParties;
            var front = local == null ? CollectiveDefense.IncludeAllies(allies, FieldOperations.Front(input, battle))
                : new FrontDefinition(battle.RegionId, .12, .12, AllowCessionInPeace: false);
            var effort = WarEffort.Pressure(dispute);
            if (local != null && effort >= .6 && !(_field?.Limited(dispute, battle) ?? false))
            {
                front = front with
                {
                    Coalition = [.. (allies ?? []).Where(p =>
                    p.CountryId != local.SideA && p.CountryId != local.SideB)]
                };
            }
            if (local != null && battle.ClosedOn == null && !dispute.Opposes(local.SideA, local.SideB))
            {
                battles.Add(new(battle with
                {
                    ClosedOn = date,
                    Outcome = "Separate armistice",
                    CeasefireUntil = null,
                    Suspended = false
                }, front, false, "Local participation ended"));
                continue;
            }
            if (battle.ClosedOn is not null)
            {
                battles.Add(new(battle, front, false, null));
                continue;
            }
            // The leader reinforcing an ally must enter the same local roster
            // as other supporting countries before any personnel are allocated.
            if (_field != null && local != null && dispute.Campaign is { } campaign &&
                local.SideA != campaign.Defender && local.SideB != campaign.Defender &&
                campaign.Allies.Contains(battle.Administrator) &&
                dispute.Members().Any(m => m.CountryId == battle.Administrator && m.Ally == campaign.Defender) &&
                (local.SideA == battle.Administrator || local.SideB == battle.Administrator) &&
                !_field.Limited(dispute, battle) && !(front.Coalition ?? []).Any(m => m.CountryId == campaign.Defender))
            {
                var side = local.SideA == battle.Administrator ? ConflictSide.A : ConflictSide.B;
                var share = side == ConflictSide.A ? front.ParticipationA : front.ParticipationB;
                front = front with
                {
                    Coalition = (front.Coalition ?? []).Add(new(campaign.Defender,
                    side, battle.OpenedOn, null, share * .5, "Collective defense"))
                };
            }
            battle = ParticipationCalendar.UpdateRoster(battle, front, countries, date, events, defense);
            var govA = local == null ? sideA : countries[local.SideA];
            var govB = local == null ? sideB : countries[local.SideB];
            var mandateA = local == null ? forceA : defense.GetValueOrDefault(local.SideA);
            var mandateB = local == null ? forceB : defense.GetValueOrDefault(local.SideB);
            var authority = govA.Institutions?.HasState != false && govB.Institutions?.HasState != false;
            var home = _administrators.GetValueOrDefault(battle.RegionId);
            var consent = DeploymentAuthorization.MayResume(dispute, battle, home);
            var authorized = consent && mandateA?.Governance?.CanAuthorize != false && mandateB?.Governance?.CanAuthorize != false;
            var continuing = mandateA?.Governance?.CanContinue != false && mandateB?.Governance?.CanContinue != false;
            if (!authorized && consent && authority && continuing && home == battle.Administrator)
                authorized = WarEffort.HomeDefence(dispute, battle, mandateA, mandateB);
            var offerA = local == null && seekA || WantsTalks(govA, battle.ExhaustionA, costA);
            var offerB = local == null && seekB || WantsTalks(govB, battle.ExhaustionB, costB);
            var strategicPause = WarStrategyCalendar.Paused(dispute);
            var defence = !authorized && consent && dynamic && review && authority && continuing &&
                home == battle.Administrator &&
                WarEffort.DefensiveRenewal(dispute, battle, mandateA, mandateB, date);
            if (review && !wantsPeace && !strategicPause && VacatedLanding(dispute, battle, home, defense, security, date))
            {
                const string reason = "Landing withdrawn";
                battles.Add(new(battle with { ClosedOn = date, Outcome = reason, Suspended = false }, front, false, reason));
                continue;
            }
            // Do not reserve a coalition crossing indefinitely for a deployment
            // that never arrived and can no longer be authorized.
            if (!wantsPeace && local != null && review && !authorized && !strategicPause &&
                battle is { ActiveDays: 0, Suspended: true, CeasefireUntil: null } &&
                date.DayNumber - battle.OpenedOn.DayNumber >= 60 &&
                !(mandateA?.Composition?.Formations ?? []).Concat(mandateB?.Composition?.Formations ?? []).Any(g =>
                    g.Branch == MilitaryBranch.Land && (g.Mission?.Lift?.LandingBattle ?? g.Mission?.BattleId) == battle.Id &&
                    (DeploymentLogistics.Approaching(g.Movement, battle.RegionId) ||
                        g.Mission?.Lift is { Returning: false, Arrived: false })))
            {
                battles.Add(new(battle with { ClosedOn = date, Outcome = ExpiredMandate, Suspended = false },
                    front, false, ExpiredMandate));
                continue;
            }
            var resume = !strategicPause && consent && dynamic && review && battle.CeasefireUntil is { } until && date >= until && authority &&
                (authorized || defence || continuing && local == null && battle.ActiveDays > 0 &&
                    WarEffort.Renewed(dispute, mandateA, date) && WarEffort.Renewed(dispute, mandateB, date)) &&
                RandomEventCalendar.Sample(scenario.EventSeed, date, battle.Id, "talks fail") <
                WarEffort.ResumeChance(dispute, until, date, effort, ConflictEvolution.Approved(process!));
            if (wantsPeace)
            {
                battles.Add(new(battle with
                {
                    ClosedOn = date,
                    Outcome = capitulation ?? (lapse ? ExpiredMandate : "Peace agreement"),
                    CeasefireUntil = null,
                    Suspended = false
                }, front, false,
                    capitulation ?? (lapse ? ExpiredMandate : "Both governments ratified the peace agreement")));
            }
            else if (strategicPause && battle.CeasefireUntil == null)
            {
                battles.Add(new(battle with { CeasefireUntil = PlusDays(date, 30) }, front, false, "Negotiated ceasefire"));
                agreed = true;
            }
            else if (!resume && battle.CeasefireUntil is { } expiry && (strategicPause || date < expiry || !review || !authority || !authorized || (_calendar is null ? offerA || offerB : offerA && offerB)))
            {
                battles.Add(new(battle, front, false, date < expiry ? "Regional ceasefire in effect" : "Awaiting both mandates to resume"));
            }
            else if (!authority || !continuing || battle.Suspended &&
                !(dynamic && dispute.Initiator != null && dispute.DomesticOpposition == null && WarEffort.Regrouping(battle)) &&
                (!authorized || !review &&
                !(input.Modeled && dispute.Initiator != null && dispute.DomesticOpposition == null && battle.ActiveDays == 0)))
            {
                battles.Add(new(battle with { Suspended = true, RecentScores = [], CandidateSide = 0, LeadingStreak = 0 },
                    front, false, "Awaiting both government mandates"));
            }
            else if (!resume && review && battle.ActiveDays >= (_calendar is null ? 7 : 35 + (int)(95 * effort)) &&
                (offerA && offerB && (!dynamic || RandomEventCalendar.Sample(scenario.EventSeed, date, battle.Id, "pause") < WarEffort.PauseChance(dispute, battle, effort, ConflictEvolution.Approved(process!))) ||
                dynamic && process!.Days > 70 && ConflictEvolution.Approved(process) && RandomEventCalendar.Sample(scenario.EventSeed, date, battle.Id, "settle") < .22))
            {
                const string reason = "Both parties accepted a regional ceasefire";
                battles.Add(new(battle with
                {
                    CeasefireUntil = PlusDays(date, 30),
                    RecentScores = [],
                    CandidateSide = 0,
                    LeadingStreak = 0,
                    Suspended = false
                }, front, false, reason));
                agreed = true;
                Publish(events, dispute, date, "ceasefire_signed", "Regional ceasefire agreed", reason, battle);
            }
            else
            {
                var activeBattle = review ? ReviewMandate(battle, govA, govB, mandateA?.Readiness ?? readinessA, mandateB?.Readiness ?? readinessB, authorized) : battle;
                if (dynamic && review)
                {
                    var pulse = RandomEventCalendar.Sample(scenario.EventSeed, date, battle.Id, "phase");
                    var change = pulse < .20 ? -1 : pulse > .78 && authorized ? 1 : 0;
                    activeBattle = activeBattle with { MandatedIntensity = (BattleIntensity)Math.Clamp((int)activeBattle.MandatedIntensity + change, 1, 3) };
                }
                if (resume && defence)
                {
                    activeBattle = activeBattle with { MandatedIntensity = BattleIntensity.Low };
                    Publish(events, dispute, date, "defence_renewed", "Defensive mandate maintained",
                        "The existing defence mandate covers renewed fighting at home after the ceasefire expired.", battle);
                }
                if (_evolution != null) activeBattle = activeBattle with { Dynamic = true };
                battles.Add(new(activeBattle, front, true, "Both mandates permit participation"));
            }
        }
        return new(dispute, battles.MoveToImmutable(), wantsPeace, agreed, lapse);
    }

    private static DisputeState RecordBlock(DisputeState dispute, DateOnly date, string reason) =>
        dispute.Politics is { Pressure: > 0 } politics
            ? dispute with { Politics = politics with { LastBlock = new(date, reason) } }
            : dispute;

    private static bool Escalates(double issue, double attitude, double cost, CountryState side, DefenseState? force) =>
        issue >= 48 && attitude <= -60 - cost * 0.5 && ConflictCalendar.PoliticalBacking(side) >= 50 &&
        force is { ActivePersonnel: > 0, Readiness: >= 45 } && force.Governance?.CanAuthorize != false;

    private static DisputeState ReviewRegionalRelations(DisputeState dispute, DisputeDefinition definition, double issueA, double issueB,
        double trustA, double trustB, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var result = dispute with
        {
            AttitudeA = Economy.Adjust(dispute.AttitudeA, Math.Clamp(definition.AttitudeA - issueA + trustA, -100, 100), 0.22),
            AttitudeB = Economy.Adjust(dispute.AttitudeB, Math.Clamp(definition.AttitudeB - issueB + trustB, -100, 100), 0.22)
        };
        if (Math.Min(dispute.AttitudeA, dispute.AttitudeB) > -40 && Math.Min(result.AttitudeA, result.AttitudeB) <= -40)
            Publish(events, result, date, "regional_relations_deteriorate", "Regional relations deteriorate",
                "Unresolved restrictions or disputes strained relations between the governments.", null);
        return result;
    }

    private readonly record struct PreparedBattle(ImmutableArray<BattleParticipation> Members, BattleCalculation? Result);

    private DisputeState ResolveDispute(DisputePlan plan, IReadOnlyDictionary<BattlePlan, PreparedBattle> calculations,
        IReadOnlyDictionary<string, DefenseState> forces, bool review, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, ImmutableArray<BattleDay>.Builder updates, MovementDay? traffic, SecurityState state)
    {
        var dispute = plan.State;
        // The diplomatic decision belongs to the episode, even without a regional front.
        if (plan.Battles.IsEmpty && !plan.Peace) return dispute;
        var resumed = false;
        var results = plan.Battles.Select(item =>
        {
            var battle = item.Battle;
            if (item.Reason is not { } reason) return battle;
            var result = battle;
            BattleCalculation? calculation = null;
            ImmutableArray<BattleParticipation> participants = [];
            if (item.Active)
            {
                var prepared = calculations[item];
                participants = prepared.Members;
                var opposed = prepared.Result != null;
                var field = traffic == null ? null : _field;
                FieldFront? line = null;
                if (opposed || field != null && FieldOperations.CanEnter(dispute, battle, participants, forces))
                {
                    calculation = prepared.Result ??
                        new(battle.Score, 0, 0, 0, 0, 0, item.Front.Availability, 0);
                    if (field != null)
                    {
                        var advance = field.Advance(dispute, battle, participants, forces, traffic!, state, date, calculation);
                        line = advance.Line;
                        calculation = FieldOperations.HasAction(dispute, battle, line) ? advance.Calculation : null;
                    }
                }
                // Posting a unit is not contact. Do not start a combat day or
                // report a resumption when all personnel are still forming up.
                if (calculation != null)
                {
                    if (battle.CeasefireUntil is not null || battle.Suspended)
                    {
                        resumed = true;
                        reason = "Regional operations resumed";
                        Publish(events, dispute, date, "battle_resumed", "Regional contest resumes", reason, battle);
                    }
                    if (line != null)
                    {
                        if (line.Unopposed) reason = line.Phase == "Consolidation"
                            ? "Securing control without resistance" : "Unopposed ground advance";
                        battle = battle with
                        {
                            Line = line,
                            Track = [.. (battle.Track ?? []).Where(x => x.On >= date.AddDays(-90)), line.Sample()]
                        };
                    }
                    result = Contest(dispute, battle, calculation, date, events);
                }
                else
                {
                    result = battle with { Suspended = true, CeasefireUntil = null, RecentScores = [], CandidateSide = 0, LeadingStreak = 0 };
                    reason = WarEffort.AwaitingForces;
                    participants = [];
                }
            }
            result = result with
            {
                PauseReason = result.ClosedOn is null && (result.Suspended || result.CeasefireUntil is not null) ? reason : null,
                PeakExhaustionA = Math.Max(result.PeakExhaustionA, result.ExhaustionA),
                PeakExhaustionB = Math.Max(result.PeakExhaustionB, result.ExhaustionB),
                ExhaustionA = calculation is null && result.ClosedOn is null ? Math.Max(0, result.ExhaustionA - 1) : result.ExhaustionA,
                ExhaustionB = calculation is null && result.ClosedOn is null ? Math.Max(0, result.ExhaustionB - 1) : result.ExhaustionB
            };
            updates.Add(new(result.Id, date, result.Status, result.Score, Math.Round(result.Score - battle.Score, 2),
                result.ActiveDays, result.Outcome, reason, result.CeasefireUntil, calculation,
                calculation is null ? BattleIntensity.Quiet : result.MandatedIntensity, participants, result.RegionId)
            { Line = result.Line });
            return result;
        }).ToImmutableArray();
        var quietSince = results.All(FinishedOrPaused)
            ? dispute.AllQuietSince ?? date : (DateOnly?)null;
        if (plan.Peace && dispute.Surrender?.SignedOn == null) dispute = dispute with { Surrender = null };
        if (plan.Lapsed)
            Publish(events, dispute, date, "war_mandate_expired", ExpiredMandate, "Hostilities ended without a peace treaty");
        else if (plan.Peace && dispute.Surrender?.SignedOn == null)
            Publish(events, dispute, date, "peace_agreement", "Peace agreement takes effect", "Both parties accepted an end to the war; the dispute remains on record");
        return dispute with
        {
            Battles = results,
            AllQuietSince = quietSince,
            PeaceOn = plan.Peace ? date : null,
            Politics = dispute.Politics is { } politics && (plan.Peace || plan.Ceasefire || resumed)
                ? ConflictCalendar.Mark(plan.Peace ? politics with { Pressure = 0, Months = 0 } : politics, date,
                    plan.Lapsed ? ExpiredMandate : plan.Peace ? dispute.Surrender?.Kind ?? "Peace agreement" : plan.Ceasefire ? "Regional ceasefire" : "Participation resumed")
                : dispute.Politics,
            AttitudeA = Attitude(dispute, dispute.AttitudeA, review, quietSince is not null, plan.Peace),
            AttitudeB = Attitude(dispute, dispute.AttitudeB, review, quietSince is not null, plan.Peace),
            Decision = plan.Lapsed ? ExpiredMandate : plan.Peace ? dispute.Surrender?.Kind ?? "Mutual peace agreement" : plan.Ceasefire ? "Regional ceasefire accepted" :
                resumed ? "Both parties confirmed renewed participation" : dispute.Decision
        };
    }

    private DisputeState ReviewRenewal(DisputeState dispute, DisputeDefinition input, ImmutableArray<RegionalAdministration>? administrations,
        Dictionary<string, CountryState> countries, IReadOnlyDictionary<string, DefenseState> defense,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, NuclearAffairs? affairs)
    {
        if (dispute.PeaceOn is not { } peace || peace >= date || dispute.WarSince is not { } opened) return dispute;
        var trigger = input.Renewals?.FirstOrDefault(item => item.ReviewOn == date);
        var dynamicReview = trigger is null;
        string? initiator = null;
        if (trigger is null)
        {
            if (_calendar is null || date.Day != 1 || date.DayNumber - peace.DayNumber < 365) return dispute;
            var decision = ConflictCalendar.Decision(dispute, countries, defense, affairs);
            initiator = decision.Actor;
            if (initiator == null) return RecordBlock(dispute, date, decision.Reason);
            trigger = new($"review-{date.DayNumber}", date, dispute.Politics!.Cause, 35);
        }
        var updated = _diplomacy.Review(dispute with
        {
            AttitudeA = Math.Max(-100, dispute.AttitudeA - trigger.RelationshipShock),
            AttitudeB = Math.Max(-100, dispute.AttitudeB - trigger.RelationshipShock)
        }, date, affairs: affairs);
        var assessment = updated.Escalation!.Value[^1];
        if (!dynamicReview && (!Eligible(dispute.SideA, countries[dispute.SideA].GovernmentSupport, updated.AttitudeA, assessment.ViewedByA.PoliticalCost) ||
            !Eligible(dispute.SideB, dispute.DomesticOpposition?.PublicSupport ?? countries[dispute.SideB].GovernmentSupport,
                updated.AttitudeB, assessment.ViewedByB.PoliticalCost)))
        {
            Publish(events, updated, date, "war_renewal_declined", "Peace holds after a new crisis", trigger.Reason);
            return updated with { Decision = "Renewed participation was declined" };
        }

        DeploymentConsent? consent = null;
        if (_strategy != null && dispute.DomesticOpposition == null)
        {
            DeploymentConsent? Renewal(string actor) => DeploymentAuthorization.Opening(countries[actor],
                _countries[actor].Charter, date, crisis: (actor == updated.SideA ? updated.AttitudeA : updated.AttitudeB) <= -95);
            consent = Renewal(initiator ?? updated.SideA);
            if (initiator == null && consent is not { Permitted: false }) consent = Renewal(updated.SideB);
            if (consent is { Permitted: false })
                return RecordBlock(updated with { OpeningConsent = consent }, date, "Deployment authorization denied");
        }
        var id = $"{dispute.Id}-{trigger.Id}";
        var prior = new PreviousConflictEpisode(dispute.ActiveWarId ?? dispute.Id, opened, dispute.WarStartKnown,
            peace, dynamicReview ? "Mutual peace agreement" : dispute.Decision, dispute.Battles, dispute.Chronicle,
            dispute.Initiator, dispute.Councils, dispute.Campaign, dispute.Partners, dispute.Terms, dispute.Refusals);
        var battles = map.OpenFronts(input, date, id, actor: initiator).Select(battle =>
        {
            var predecessor = dispute.Battles.FirstOrDefault(item => item.RegionId == battle.RegionId);
            var elapsed = date.DayNumber - peace.DayNumber;
            return battle with
            {
                PreviousBattleId = predecessor?.Id,
                ExhaustionA = Math.Max(0, (predecessor?.ExhaustionA ?? 0) - elapsed),
                ExhaustionB = Math.Max(0, (predecessor?.ExhaustionB ?? 0) - elapsed),
                Administrator = administrations?.FirstOrDefault(item => item.RegionId == battle.RegionId)?.Administrator ?? battle.Administrator
            };
        }).ToImmutableArray();
        if (_evolution != null)
            Publish(events, updated, date, "mandate_opened", "Political mandate renewed", trigger.Reason);
        else
            Publish(events, updated, date, "war_renewed", "The dispute enters a new armed episode", trigger.Reason);
        return updated with
        {
            ActiveWarId = id,
            OpeningConsent = consent,
            Initiator = dispute.DomesticOpposition == null ? initiator : null,
            Councils = null,
            Partners = null,
            Refusals = null,
            Campaign = null,
            Chronicle = null,
            Terms = null,
            Surrender = null,
            Politics = updated.Politics is { } politics ? ConflictCalendar.Mark(politics with
            { Responses = [], GoalA = input.ObjectiveA, GoalB = input.ObjectiveB }, date, "Conflict renewed") : null,
            EarlierWars = (dispute.EarlierWars ?? []).Add(prior),
            WarSince = date,
            Responsibility = null,
            WarStartKnown = true,
            PeaceOn = null,
            AllQuietSince = null,
            Battles = battles,
            Decision = trigger.Reason
        };

        bool Eligible(string id, double support, double attitude, double deterrence) => countries[id].Institutions?.HasState != false &&
            (dispute.DomesticOpposition is not null && id == dispute.SideB || defense.GetValueOrDefault(id)?.Governance?.CanAuthorize != false) &&
            support >= trigger.MinimumGovernmentSupport && attitude <= -60 - deterrence / 2;
    }

    // Scale with actual independent work, including coalition width.
    // The result only controls scheduling, never the number of evaluations.
    internal static int PlanningWorkers(int jobs, int members, int cores)
    {
        if (cores < 2 || jobs < 4) return 1;
        var work = 2L * jobs + members;
        return (int)Math.Min(Math.Min(cores, 4), 1 + work / 32);
    }

    private BattleCalculation Calculate(BattleState battle, FrontDefinition front, ImmutableArray<BattleParticipation> participants,
        IReadOnlyDictionary<string, DefenseState> forces, DateOnly date, IReadOnlyDictionary<string, EquipmentInventoryEntry[]> inventory, MovementDay? day)
    {
        var a = participants.Where(item => item.Side == ConflictSide.A).ToArray();
        var b = participants.Where(item => item.Side == ConflictSide.B).ToArray();
        var comparableHeadcounts = participants.All(item => item.DeployedPersonnel is > 0);
        // Vectorize products, then reduce each column in participant order.
        (double Share, double Readiness, double Morale) Totals(BattleParticipation[] side)
        {
            double share = 0, ready = 0, morale = 0;
            var width = side.Length >= 8 ? Math.Min(64, side.Length) : 0;
            Span<double> weights = stackalloc double[width];
            Span<double> readiness = stackalloc double[width];
            Span<double> spirit = stackalloc double[width];
            int n = 0;
            foreach (var item in side)
            {
                double weight = comparableHeadcounts ? item.DeployedPersonnel!.Value : item.AllocatedShare;
                share += weight;
                if (width == 0)
                {
                    ready += item.Readiness * weight;
                    morale += item.Morale * weight;
                    continue;
                }
                weights[n] = weight;
                readiness[n] = item.Readiness;
                spirit[n++] = item.Morale;
                if (n != width) continue;
                NumericBatch.Product(readiness, weights, readiness);
                NumericBatch.Product(spirit, weights, spirit);
                for (int i = 0; i < n; i++)
                {
                    ready += readiness[i];
                    morale += spirit[i];
                }
                n = 0;
            }
            for (int i = 0; i < n; i++)
            {
                ready += readiness[i] * weights[i];
                morale += spirit[i] * weights[i];
            }
            return (share, ready / share, morale / share);
        }
        var left = Totals(a);
        var right = Totals(b);
        var participation = 40 * ((left.Share - right.Share) / (left.Share + right.Share));
        var readiness = 0.3 * (left.Readiness - right.Readiness);
        var morale = 0.2 * (left.Morale - right.Morale);
        var exhaustion = 0.1 * (battle.ExhaustionB - battle.ExhaustionA);
        var noise = Noise(battle.Id, date);
        var limits = (front.AccessRestrictions ?? []).Where(item => item.From <= date && item.Until > date).ToArray();
        var pace = _calendar is null ? 1 : battle.MandatedIntensity switch
        {
            BattleIntensity.Low => 0.10,
            BattleIntensity.High => 0.30,
            _ => 0.18
        };
        var availability = limits.Aggregate(front.Availability, (current, item) => current * item.Factor);
        var equipment = EquipmentContest.Compare(a, b, definition, forces, front.IncludesNavalEquipment, date, inventory, day);
        var calculation = new BattleCalculation(battle.Score, participation, readiness, morale, exhaustion, noise, availability,
            BaseChange: 0, front.Availability, limits, equipment);
        if (battle.Dynamic)
        {
            var week = date.AddDays(-(date.DayNumber % 7));
            var trend = 16 * (RandomEventCalendar.Sample(scenario.EventSeed, week, battle.Id, "weekly shift") - .5);
            var delta = Math.Clamp((calculation.Difference + noise + trend) * .25, -10, 10);
            return calculation with { Noise = noise + trend, BaseChange = delta * pace };
        }
        return calculation with { BaseChange = RegionalContest.BaseChange(calculation.Difference + noise) * pace };
    }

    private static BattleState ReviewMandate(BattleState battle, CountryState sideA, CountryState sideB, double readinessA,
        double readinessB, bool canAuthorize)
    {
        var restrictA = battle.ExhaustionA >= 55 || sideA.GovernmentSupport < 50;
        var restrictB = battle.ExhaustionB >= 55 || sideB.GovernmentSupport < 50;
        var relieved = battle.Line is { LimitedTheatre: false, Unopposed: false } line &&
            (line.Left.Rotated > 0 || line.Right.Rotated > 0) && Math.Max(readinessA, readinessB) >= 55;
        var expand = canAuthorize && !restrictA && !restrictB && (relieved || readinessA >= 80 && sideA.GovernmentSupport >= 70 ||
            readinessB >= 80 && sideB.GovernmentSupport >= 70);
        var intensity = Math.Clamp((int)(battle.MandatedIntensity == BattleIntensity.Quiet ? BattleIntensity.Medium : battle.MandatedIntensity)
            + (restrictA && restrictB ? -1 : expand ? 1 : 0), (int)BattleIntensity.Low, (int)BattleIntensity.High);
        return battle with
        {
            MandatedIntensity = (BattleIntensity)intensity,
            MoraleA = battle.MoraleA is { } moraleA ? Economy.Adjust(moraleA, (readinessA + 100) / 2, 0.1) : null,
            MoraleB = battle.MoraleB is { } moraleB ? Economy.Adjust(moraleB, (readinessB + 100) / 2, 0.1) : null,
        };
    }

    private static BattleState Contest(DisputeState dispute, BattleState battle, BattleCalculation calculation,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var score = RegionalContest.ApplyChange(battle.Score, calculation.BaseChange, calculation.Availability);
        var (leading, candidate, streak, reversal) = RegionalContest.TrackLead(score, battle.LeadingSide, battle.CandidateSide, battle.LeadingStreak);
        var close = Math.Abs(score) == 100;
        var exhaustion = battle.MandatedIntensity switch { BattleIntensity.Low => 0.5, BattleIntensity.High => 2, _ => 1 };
        double Exhaustion(double prior, ConflictSide side, double balance) =>
            battle.Line is { LimitedTheatre: false } line && WarEffort.Level(dispute) > 0
                ? WarEffort.FrontExhaustion(prior, line.Side(side), line.Intensity, balance)
                : Math.Min(100, prior + exhaustion * balance);
        var scores = battle.RecentScores.Length >= (battle.Dynamic ? 22 : 8) ? battle.RecentScores.RemoveAt(0) : battle.RecentScores;
        if (scores.IsEmpty) scores = [battle.Score];
        var result = battle with
        {
            Score = score,
            ActiveDays = battle.ActiveDays + 1,
            CeasefireUntil = null,
            Suspended = false,
            RecentScores = scores.Add(score),
            LeadingSide = leading,
            CandidateSide = candidate,
            LeadingStreak = streak,
            ExhaustionA = Exhaustion(battle.ExhaustionA, ConflictSide.A, 1 - 0.25 * score / 100),
            ExhaustionB = Exhaustion(battle.ExhaustionB, ConflictSide.B, 1 + 0.25 * score / 100),
            ClosedOn = close ? date : null,
            Outcome = close ? (score > 0 ? "Side A prevails" : "Side B prevails") : null
        };
        if (close) Publish(events, dispute, date, "battle_closed", "Regional contest ends", result.Outcome!, battle);
        else if (reversal) Publish(events, dispute, date, "battle_reversal", "Regional balance changes", "The other side sustained the lead for two active days", battle);
        else if (result.IsStalemate && !battle.IsStalemate) Publish(events, dispute, date, "battle_stalemate", "Regional stalemate", battle.Dynamic ? "The balance remained within 1.5 points over 21 active days" : "The balance changed by at most four points over seven active days", battle);
        return result;
    }

    private readonly HashSet<string> _coastal = map.Coastal;
    private readonly HashSet<(string, string)> _landAccess = map.LandAccess;

    private SecurityState RestoreRelationships(SecurityState saved, DateOnly date)
    {
        if (saved.BilateralBaselinesApplied || definition.OpeningRelationships is null) return saved;
        const double legacyBaseline = -8;
        return saved with
        {
            BilateralBaselinesApplied = true,
            Disputes = [.. saved.Disputes.Select(dispute =>
            {
                if (_disputes.GetValueOrDefault(dispute.Id) is not { Modeled: true } input ||
                    dispute.WarSince is not null || dispute.PeaceOn is not null || !dispute.Battles.IsEmpty) return dispute;
                var restored = dispute with
                {
                    AttitudeA = Math.Clamp(input.AttitudeA + (dispute.AttitudeA - legacyBaseline), -100, 100),
                    AttitudeB = Math.Clamp(input.AttitudeB + (dispute.AttitudeB - legacyBaseline), -100, 100),
                    Decision = dispute.Decision == "Diplomatic dispute" ? "Bilateral relations" : dispute.Decision
                };
                return date == scenario.Start ? _diplomacy.Review(restored with { Escalation = null }, date) : restored;
            })]
        };
    }

    private DisputeState OpenDispute(DisputeDefinition input, DateOnly opened)
    {
        var ongoing = input.WarSince is not null || input.OngoingAtOpening;
        return _diplomacy.Review(new(input.Id, input.Name, input.SideA, input.SideB, input.ObjectiveA, input.ObjectiveB,
            input.AttitudeA, input.AttitudeB, ongoing ? input.WarSince ?? scenario.Start : null, null, null,
            ongoing ? "War underway at opening" : input.Modeled ? "Bilateral relations" : "Diplomatic dispute",
            ongoing ? map.OpenFronts(input, opened) : [],
            WarStartKnown: !ongoing || input.WarSince is not null, DomesticOpposition: input.DomesticOpposition), opened);
    }

    private static bool FinishedOrPaused(BattleState battle) => battle.ClosedOn is not null || battle.CeasefireUntil is not null || battle.Suspended;
    private static bool WantsTalks(CountryState country, double exhaustion, double diplomaticCost) =>
        exhaustion + diplomaticCost * 0.4 >= 60 || country.GovernmentSupport < 45;
    private static double Attitude(DisputeState war, double current, bool review, bool quiet, bool peace)
    {
        if (war.Responsibility != null)
        {
            // A ceasefire stops deterioration. Weekly reviews are not repeated acts of reconciliation.
            var change = peace ? 4 : review && !quiet ? -.25 : 0;
            return Math.Clamp(current + change, -100, 100);
        }
        return Math.Clamp(current + (peace ? 15 : review ? (quiet ? 2 : -1) : 0), -100, 100);
    }

    private double Noise(string id, DateOnly day)
    {
        if (definition.DisableContestNoise) return 0;
        var key = _calendar is null ? id : FormattableString.Invariant($"{scenario.EventSeed}:{id}");
        var draw = SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{key}:{day.DayNumber}")))[0];
        return draw < 51 ? -2 : draw >= 205 ? 2 : 0;
    }

    private static DateOnly PlusDays(DateOnly date, int days) => date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));

    private static void Publish(ImmutableArray<WorldEvent>.Builder events, DisputeState dispute, DateOnly date, string kind,
        string title, string decision, BattleState? battle = null) =>
        events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-{kind}-{battle?.Id ?? dispute.Id}"), kind, date,
            dispute.SideA, battle?.RegionId, title, $"{dispute.Name}: {decision}.", null,
            PartnerCountryId: (kind is "peace_agreement" or "war_opened") && dispute.DomesticOpposition == null ? dispute.SideB : null));
}
