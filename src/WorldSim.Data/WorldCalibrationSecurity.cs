using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private SecurityDefinition Security(SecurityDefinition security, CivilTransportDefinition transport)
    {
        // A civilian coast guard can operate patrol boats without a navy.
        // Keep the catalogue observations, but do not mobilize those crews or
        // make the hulls available for battle, convoy escorts or troop lift.
        var equipment = security.EquipmentEstimates?.ToFrozenDictionary(row => row.Key, row =>
        {
            var stock = row.Value;
            if (stock.Fleet is not { Patrol: > 0 } fleet ||
                _opening.Countries.GetValueOrDefault(row.Key)?.Defense?.NoStandingForce != true) return stock;
            return stock with { SurfaceFleet = stock.SurfaceFleet - fleet.Patrol, Fleet = fleet with { Patrol = 0 } };
        }, StringComparer.Ordinal);
        var known = security.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var airfields = (security.FormationNetwork?.Airfields ?? []).ToHashSet(StringComparer.Ordinal);
        var forces = _nations.Select(nation => Force(nation, known.GetValueOrDefault(nation.Id),
            equipment?.GetValueOrDefault(nation.Id), airfields, security.FormationNetwork is not null)).ToImmutableArray();
        var openingRelationships = Relationships(security);
        var disputes = Disputes(security, openingRelationships);
        var fronts = disputes.SelectMany(dispute => dispute.Fronts).Select(front => front.RegionId).Distinct(StringComparer.Ordinal).ToArray();
        var active = forces.ToDictionary(force => force.CountryId, StringComparer.Ordinal);
        return security with
        {
            Defense = forces,
            EquipmentEstimates = equipment,
            PeriodEvidence = [.. (security.PeriodEvidence ?? []), .. _nations.Where(nation =>
                _opening.Countries.GetValueOrDefault(nation.Id)?.Defense is not null).Select(nation =>
            {
                var policy = _opening.Countries[nation.Id].Defense!;
                return new DefenseEvidence(nation.Id, _world.Start,
                    policy.NoStandingForce ? "No standing armed forces" : "Historical service framework",
                    policy.NoStandingForce ? "Police and public security are outside the standing military roster."
                        : "The period service framework informs an estimated reserve policy. Call-up ceilings are scenario assumptions.",
                    policy.Source);
            })],
            Disputes = disputes,
            OpeningRelationships = openingRelationships,
            AutomaticAirRaids = security.FormationNetwork is not null && fronts.Length > 0,
            VitalRates = VitalRates(security),
            CivilianImpacts = Complete(security.CivilianImpacts ?? [], item => item.RegionId, fronts.Concat(_regionById.Keys.Except(fronts)).Select(CivilianRisk)),
            ServiceLosses = Complete(security.ServiceLosses ?? [], item => (item.CountryId, item.RegionId, item.Branch),
                disputes.SelectMany(dispute => dispute.Fronts.SelectMany(front => Participants(dispute, front)
                    .Where(country => active[country].Composition?.Services.Any(service => service.Branch == MilitaryBranch.Land &&
                        service.Personnel > 0) == true)
                    .Select(country => ServiceRisk(country, front.RegionId))))),
            TransportRestrictions = Complete(security.TransportRestrictions ?? [], item => item.Id, TransportRisks(disputes, transport, active)),
            FoodAid = Complete(security.FoodAid ?? [], item => item.Id,
                FoodAidTemplates(disputes, (security.FoodAid ?? []).Select(item => item.ToRegion).ToHashSet(StringComparer.Ordinal)))
        };
    }

    private DefenseDefinition Force(Nation nation, DefenseDefinition? known, EquipmentEstimate? stock,
        HashSet<string> airfields, bool formationNetwork)
    {
        var historical = _opening.Countries.GetValueOrDefault(nation.Id);
        if (historical?.Defense is { NoStandingForce: true } exclusion)
            return new(nation.Id, 0, 0, 0, 0, new([], [], exclusion.Source, EvidenceStatus.Reported));
        known ??= new(nation.Id, null, null, null, 50, EstimateOpeningReadiness: true);
        var active = known.ActivePersonnel ?? Count(nation.Population * (0.0014 + 0.0015 * nation.Prosperity));
        var reserves = known.Reserves ?? (nation.Id == "CHE" ? 320_000 :
            (int)Math.Min(int.MaxValue - active, Math.Round(active * 0.65)));
        var observedBudget = historical?.DefenseSpendingShare;
        var budget = known.BudgetShare ?? observedBudget ?? (active == 0 ? 0 : 0.012 + 0.012 * nation.Prosperity);
        var dollarsPerMember = active > 0 ? 12_000_000 * nation.MonthlyOutput * budget / nation.Currency.UnitsPerDollar / active : 0;
        var readiness = !known.EstimateOpeningReadiness ? known.OpeningReadiness : active == 0 ? 0 :
            Math.Round(40 + 20 * Math.Clamp(Math.Log10(1 + dollarsPerMember / 1000) / 2.5, 0, 1), 1);
        var composition = known.Composition;
        var home = nation.Hub.Id;
        var air = nation.Country.Regions.Where(region => airfields.Contains(region.Id)).MaxBy(region => region.Population)?.Id;
        var navy = nation.Port?.Id;
        if (composition is null || composition.Presence.IsEmpty)
        {
            var crewAir = air is not null ? active / 9 : 0;
            var crewFleet = navy is not null ? active / 12 : 0;
            var stationed = new List<MilitaryPresence>();
            if (active - crewAir - crewFleet > 0) stationed.Add(new(home, MilitaryBranch.Land, active - crewAir - crewFleet));
            if (crewAir > 0) stationed.Add(new(air!, MilitaryBranch.Air, crewAir));
            if (crewFleet > 0) stationed.Add(new(navy!, MilitaryBranch.Navy, crewFleet));
            composition = new([], [.. stationed], "Scenario estimate of staffing and service allocation", EvidenceStatus.Estimated);
        }

        var stationedByBranch = composition.Presence.ToLookup(item => item.Branch);
        var authored = composition.Services.ToDictionary(item => item.Branch);
        var anyAllocation = composition.Services.Any(item => item.BudgetShare > 0);
        var budgetBranches = new[] { MilitaryBranch.Land, MilitaryBranch.Navy, MilitaryBranch.Air, MilitaryBranch.Joint };
        var services = budgetBranches.Concat(authored.Keys).Distinct().Select(branch =>
        {
            var stationed = stationedByBranch[branch].Sum(item => item.Personnel);
            var plan = authored.GetValueOrDefault(branch) ?? new(branch, null, null, 0);
            var personnel = plan.Personnel ?? stationed;
            var estimatedReserves = active > 0 ? (int)((long)reserves * Math.Min(personnel, active) / active) : 0;
            return plan with
            {
                Personnel = personnel,
                PersonnelEvidence = plan.Personnel is null ? EvidenceStatus.Estimated : plan.PersonnelEvidence,
                Reserves = plan.Reserves ?? estimatedReserves,
                BudgetShare = anyAllocation ? plan.BudgetShare : active > 0 ? 0.95 * personnel / active : 0,
                Infantry = branch == MilitaryBranch.Land ? plan.Infantry ?? personnel * 3 / 4 : plan.Infantry,
                Aircraft = branch == MilitaryBranch.Air ? plan.Aircraft ?? (active > 0 ? stock?.Aircraft ?? 0 : 0) : plan.Aircraft,
                SurfaceFleet = branch == MilitaryBranch.Navy ? plan.SurfaceFleet ?? (active > 0 ? stock?.SurfaceFleet ?? 0 : 0) : plan.SurfaceFleet,
                Submarines = branch == MilitaryBranch.Navy ? plan.Submarines ?? (active > 0 ? stock?.Submarines ?? 0 : 0) : plan.Submarines,
                SubmarineEvidence = branch == MilitaryBranch.Navy ? plan.SubmarineEvidence ?? EvidenceStatus.Estimated : plan.SubmarineEvidence
            };
        }).ToArray();
        var mobilization = known.Mobilization;
        if (mobilization is null && historical?.Defense?.ReserveCallups is { } monthly && reserves > 0 && active > 0)
        {
            mobilization = new(monthly, monthly, 0.8, "Historical reserve framework (estimated game ceiling)", 3);
            // Keep a separately identifiable reserve pool for the call-up and release ledger.
            var pool = Math.Min(reserves, monthly * 3);
            LimitEstimatedReserves(services, authored, reserves - pool);
        }
        else if (mobilization is null && reserves > 0 && active > 0 && budget > 0)
        {
            // Preserve reported branch totals. Only inferred reserves can move into the general pool.
            var free = Math.Max(0, reserves - authored.Values.Sum(item => item.Reserves ?? 0));
            var monthlyLimit = nation.Id == "CHE" ? Math.Min(free, 35_000) :
                Math.Max(1, Math.Min(free / 12, active / 40));
            LimitEstimatedReserves(services, authored, reserves - Math.Min(free, monthlyLimit * 6));
            if (free > 0)
                mobilization = new(monthlyLimit, monthlyLimit, 0.85, "Estimated reserve service", 3);
        }
        else LimitEstimatedReserves(services, authored, reserves);
        var hasForce = active > 0 && budget > 0;
        return known with
        {
            ActivePersonnel = active,
            Reserves = reserves,
            BudgetShare = budget,
            OpeningReadiness = readiness,
            Mobilization = mobilization,
            Composition = composition with
            {
                Services = [.. services],
                NationalExpenditure = composition.NationalExpenditure ?? (anyAllocation ? null : historical?.DefenseCosts)
            },
            ReadinessPolicy = known.ReadinessPolicy ?? (hasForce ? new(4) : null),
            Governance = known.Governance ?? new(DefenseApprover.Executive, "Defense staff", AllowTemporaryAdministration: hasForce && !known.ProtectiveGuard,
                MinimumGovernmentSupport: 35, CrisisCivilianControl: 15, RestoredCivilianControl: 45),
            Logistics = known.Logistics ?? (hasForce && !known.ProtectiveGuard && formationNetwork
                ? new(Math.Max(100, active * 0.018), Math.Max(0.00005, nation.Currency.UnitsPerDollar * 0.0004),
                    0.2, 0.5, 14, 14) : null)
        };
    }

    private static void LimitEstimatedReserves(ServiceDefinition[] services, Dictionary<MilitaryBranch, ServiceDefinition> authored, int reserves)
    {
        var available = Math.Max(0, reserves - authored.Values.Sum(item => item.Reserves ?? 0));
        for (var index = 0; index < services.Length; index++)
        {
            var service = services[index];
            if (authored.GetValueOrDefault(service.Branch)?.Reserves is not null) continue;
            var count = Math.Min(available, service.Reserves ?? 0);
            available -= count;
            services[index] = service with { Reserves = count };
        }
    }

    private ImmutableArray<RegionalVitalRate> VitalRates(SecurityDefinition security)
    {
        var rates = (security.VitalRates ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        return [.. _nations.SelectMany(nation =>
        {
            var unresolved = nation.Country.Regions.Where(region => rates.GetValueOrDefault(region.Id)?.Evidence?.Regional != true).ToArray();
            var population = unresolved.Sum(region => region.Population);
            // The urban share saturates in city states. Retain the density
            // differential there without changing either national vital rate.
            var dense = unresolved.Length > 1 && unresolved.All(r => UrbanShare(r) == 1);
            double Exposure(RegionDefinition r) => dense
                ? Math.Log10(1 + r.Population / Math.Max(1, r.AreaKm2)) / 6 : UrbanShare(r);
            var average = population > 0 ? unresolved.Sum(region => Exposure(region) * region.Population) / population : 0;
            return nation.Country.Regions.Select(region =>
            {
                var rate = rates.GetValueOrDefault(region.Id);
                if (rate?.Evidence?.Regional == true) return rate;
                var adjustment = Exposure(region) - average;
                var births = rate?.AnnualBirthRate ?? 0.032 - 0.02 * nation.Prosperity;
                var deaths = rate?.AnnualOrdinaryDeathRate ?? 0.014 - 0.006 * nation.Prosperity;
                return new RegionalVitalRate(region.Id, births * (1 - 0.24 * adjustment), deaths * (1 - 0.12 * adjustment),
                    new(rate?.Evidence?.AreaId ?? nation.Id, rate?.Evidence?.Area ?? nation.Country.Name, _world.Start.Year,
                        rate?.Evidence?.Source ?? PopulationSource, Regional: nation.Country.Regions.Length > 1,
                        Publisher: "Scenario estimate", Coverage: "Local rates scaled from the national baseline."));
            });
        })];

        static double UrbanShare(RegionDefinition region) =>
            Math.Clamp(Math.Log10(1 + region.Population / Math.Max(1, region.AreaKm2)) / 3, 0, 1);
    }

    private ImmutableArray<DisputeDefinition> Disputes(SecurityDefinition security,
        Dictionary<string, ImmutableArray<BilateralRelationship>> relationships)
    {
        var known = security.Disputes.Where(item => item.SideA != item.SideB).Select(item => Ordered(item.SideA, item.SideB)).ToHashSet();
        var boundaries = (security.FormationNetwork?.Links ?? []).Where(link => !link.SeaCrossing &&
            _owners.ContainsKey(link.From) && _owners.ContainsKey(link.To) && _owners[link.From].Id != _owners[link.To].Id)
            .Select(link => (Pair: Ordered(_owners[link.From].Id, _owners[link.To].Id), Region: link.From))
            .GroupBy(item => item.Pair).Select(group => (group.Key, Region: group.OrderByDescending(row => _regionById[row.Region].Population)
                .ThenBy(row => row.Region, StringComparer.Ordinal).First().Region)).ToList();
        // Include disputed islands and non-contiguous interests even at cordial opening relations.
        foreach (var interest in HistoricalInterest.World2000)
            if (_owners.TryGetValue(interest.Region, out var owner) && owner.Id != interest.Actor &&
                relationships.ContainsKey(interest.Actor))
                boundaries.Add((Ordered(interest.Actor, owner.Id), interest.Region));
        foreach (var area in ConflictArea.World2000)
            if (relationships.ContainsKey(area.First) && relationships.ContainsKey(area.Second) &&
                _owners.ContainsKey(area.Region)) boundaries.Add((Ordered(area.First, area.Second), area.Region));
        var covered = boundaries.SelectMany(item => new[] { item.Key.Item1, item.Key.Item2 })
            .Concat(known.SelectMany(item => new[] { item.Item1, item.Item2 })).ToHashSet(StringComparer.Ordinal);
        foreach (var nation in _nations.Where(nation => !covered.Contains(nation.Id)))
        {
            var neighbor = Nearest(nation, _nations, other => other.Hub, 1).FirstOrDefault();
            if (neighbor is not null) boundaries.Add((Ordered(nation.Id, neighbor.Id), nation.Hub.Id));
        }
        // Include strained relations with distant partners, while keeping ordinary diplomacy global.
        foreach (var nation in _nations)
            foreach (var row in relationships[nation.Id].Where(row => Math.Min(row.TowardPartner, row.FromPartner) <= -35))
                boundaries.Add((Ordered(nation.Id, row.PartnerId), nation.Hub.Id));

        var hubs = _nations.ToDictionary(nation => nation.Id, nation => nation.Hub.Id);
        var domestic = _nations.Where(nation => nation.Country.Regions.Length > 1 &&
            !security.Disputes.Any(item => item.SideA == nation.Id && item.DomesticOpposition is not null))
            .Select(nation =>
            {
                var region = nation.Country.Regions.Where(region => region.Id != nation.Hub.Id).MaxBy(region => region.Population)!;
                return new DisputeDefinition("autonomy-" + nation.Id, "Regional autonomy", nation.Id, nation.Id,
                    "Maintain constitutional authority", "Secure regional self-government", 0, 0, null,
                    [new(region.Id, 0.12, 0.12, OpeningIntensity: BattleIntensity.Low),
                        new(nation.Hub.Id, 0.08, 0.08, OpeningIntensity: BattleIntensity.Low)],
                    DomesticOpposition: new("council-" + nation.Id, "Regional autonomy movement", 50, 45,
                        "Hypothetical movement in the simulation"), Modeled: true);
            });
        return [.. security.Disputes, .. boundaries.Where(item => known.Add(item.Key)).Select(item =>
        {
            var (first, second) = item.Key;
            var opening = relationships[first].First(row => row.PartnerId == second);
            var areas = ConflictArea.ByPair[BilateralDiplomacy.Key(first, second)]
                .Where(a => _owners.ContainsKey(a.Region)).ToArray();
            var preferred = areas.FirstOrDefault();
            var region = preferred?.Region ?? item.Region;
            var other = _owners[region].Id == first ? second : first;
            var fronts = areas.Where(a => !a.Maritime).Select(a => a.Region)
                .Append(item.Region).Append(hubs[other]).Distinct().Take(3)
                .Select((r, i) => new FrontDefinition(r, i == 0 ? .18 : .10, i == 0 ? .18 : .10,
                    OpeningIntensity: BattleIntensity.Low, IncludesNavalEquipment: _owners[r].Port?.Id == r,
                    AllowCessionInPeace: areas.Any(a => a.Region == r && a.Share < 1) ? false : null)).ToImmutableArray();
            return new DisputeDefinition("relations-" + first + "-" + second, "Regional relations",
                first, second, "Negotiate a regional settlement", "Preserve regional authority", opening.TowardPartner, opening.FromPartner, null,
                fronts, Modeled: true);
        }), .. domestic];

        static (string, string) Ordered(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
    }

    private ConflictImpactPolicy CivilianRisk(string regionId)
    {
        var region = _regionById[regionId];
        var home = _owners[regionId];
        var shelter = home.Country.Regions.Where(item => item.Id != regionId).MinBy(item => Distance(region, item))
            ?? Nearest(home, _nations, item => item.Hub, 1, region).FirstOrDefault()?.Hub;
        return new(regionId, 0.08, 0.06, Count(region.Population * 0.000025), "Scenario civil protection calibration",
            shelter is null ? null : new(shelter.Id, Count(region.Population * 0.00004),
                Count(region.Population * 0.00006), Count(Math.Min(region.Population, shelter.Population) * 0.025)),
            new(Math.Clamp(region.Population / 1_000_000d, 0.05, 5), Math.Clamp(region.Population / 230_000d, 0.2, 20)), 0.006);
    }

    private ServiceLossPolicy ServiceRisk(string country, string regionId)
    {
        var nation = _nations.Single(item => item.Id == country);
        return new(country, regionId, MilitaryBranch.Land, 1, new(nation.Hub.Id, 0, 60, 0.72,
            Math.Clamp(0.00012 * nation.Currency.UnitsPerDollar, 0.00001, 1), 18, EstimatedFatalShare: 0.2));
    }

    private static IEnumerable<string> Participants(DisputeDefinition dispute, FrontDefinition front) =>
        new[] { dispute.SideA, dispute.SideB }.Concat((front.Coalition ?? []).Select(item => item.CountryId)).Distinct(StringComparer.Ordinal);

    private IEnumerable<ConflictTransportRestriction> TransportRisks(IEnumerable<DisputeDefinition> disputes, CivilTransportDefinition transport,
        Dictionary<string, DefenseDefinition> forces)
    {
        var connected = transport.Connections.SelectMany(link => new[] { link.FromTerminalId, link.ToTerminalId }).ToHashSet(StringComparer.Ordinal);
        var terminals = transport.Terminals.Where(item => connected.Contains(item.Id)).ToLookup(item => item.RegionId, StringComparer.Ordinal);
        var ports = terminals.SelectMany(group => group).Where(item => item.Mode == "port").ToLookup(item => _owners[item.RegionId].Id);
        foreach (var dispute in disputes)
        {
            foreach (var front in dispute.Fronts)
                foreach (var terminal in terminals[front.RegionId])
                    yield return new("risk-" + dispute.Id + "-" + terminal.Id,
                        dispute.Id, terminal.Id, _world.Start, DateOnly.MaxValue, 0.28, ScenarioTemplate: true);
            if (dispute.SideA == dispute.SideB) continue;
            foreach (var side in new[] { (Issuer: dispute.SideA, Target: dispute.SideB), (Issuer: dispute.SideB, Target: dispute.SideA) })
                if (forces[side.Issuer].Composition?.Services.Any(item => item.Branch == MilitaryBranch.Navy && item.Personnel > 0) == true)
                    foreach (var port in ports[side.Target].Take(1))
                        yield return new("blockade-" + dispute.Id + "-" + side.Issuer + "-" + port.Id,
                            dispute.Id, port.Id, _world.Start, DateOnly.MaxValue, 0.35, side.Issuer, ScenarioTemplate: true);
        }
    }

    private IEnumerable<FoodAidOffer> FoodAidTemplates(IEnumerable<DisputeDefinition> disputes, HashSet<string> recipients)
    {
        foreach (var dispute in disputes)
        {
            var destination = dispute.Fronts[0].RegionId;
            if (recipients.Contains(destination)) continue;
            var host = _owners[destination];
            var donor = Nearest(host, _nations.Where(item => item.Id != dispute.SideA && item.Id != dispute.SideB),
                item => item.Hub, 1).FirstOrDefault();
            if (donor is null) continue;
            var amount = Math.Max(0.005, Math.Min(_regionById[destination].Population, donor.Hub.Population) / 400_000d);
            yield return new("estimated-aid-" + dispute.Id, donor.Hub.Id, destination, _world.Start, _world.Start,
                new DateOnly(9998, 12, 1), amount * 6, amount, true, "Scenario emergency food aid", ActiveDisputeId: dispute.Id);
        }
    }
}
