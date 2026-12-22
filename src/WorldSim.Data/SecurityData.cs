using System.Collections.Immutable;
using WorldSim.Core;
using System.Text.Json;

namespace WorldSim.Data;

internal static class SecurityData
{
    public static Scenario Apply(Scenario scenario, string scenarioPath)
    {
        var security = scenario.Security;
        if (scenario.SecurityCatalog is { } catalog)
        {
            if (catalog != Path.GetFileName(catalog) || string.IsNullOrWhiteSpace(catalog) || security is not null)
                throw new InvalidDataException("The scenario requires a single security definition or a catalog filename.");
            var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs", catalog);
            using var stream = File.OpenRead(path);
            security = JsonSerializer.Deserialize<SecurityDefinition>(stream, ScenarioLoader.JsonOptions)
                ?? throw new InvalidDataException("A security definition is required.");
        }
        if (security?.FormationNetworkCatalog is { } network)
        {
            if (security.FormationNetwork is not null)
                throw new InvalidDataException("A scenario requires a single formation network.");
            using var stream = File.OpenRead(CatalogPath(network));
            var grid = JsonSerializer.Deserialize<FormationNetwork>(stream, ScenarioLoader.JsonOptions)
                ?? throw new InvalidDataException("A formation network is required.");
            if (network == "formation-network-2000.json")
            {
                using var shores = File.OpenRead(CatalogPath("landing-coasts-2000.json"));
                grid = grid with
                {
                    LandingCoasts = JsonSerializer.Deserialize<ImmutableDictionary<string, LandingCoast>>(shores, ScenarioLoader.JsonOptions)
                        ?? throw new InvalidDataException("Missing coastal geography.")
                };
            }
            security = security with { FormationNetwork = grid };
        }
        if (security?.PersonnelCatalog is { } personnel)
        {
            if (personnel != Path.GetFileName(personnel) || string.IsNullOrWhiteSpace(personnel))
                throw new InvalidDataException("A defense personnel catalog must be a filename.");
            var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs", personnel);
            security = MilitaryDeployment.Apply(scenario, security, path);
        }
        if (security?.RegionalVitalRatesCatalog is { } regionalVitalRates)
            security = HistoricalVitalRates.ApplyRegional(scenario, security, CatalogPath(regionalVitalRates));
        if (security?.VitalRatesCatalog is { } vitalRates)
            security = HistoricalVitalRates.Apply(scenario, security, CatalogPath(vitalRates));
        if (security?.EquipmentEstimatesCatalog is { } equipment)
            security = EquipmentEstimates.Apply(scenario, security, CatalogPath(equipment));
        if (security?.VotingBodies is not { } bodies) return scenario with { Security = security };
        security = security with
        {
            VotingBodies = [.. bodies.Select(body =>
        {
            if (!body.UseHistoricalMembership) return body;
            var opening = scenario.History?.Organizations.FirstOrDefault(item => item.Id == body.Id)
                ?? throw new InvalidDataException($"Missing historical membership for {body.Id}.");
            return body with { Seats = [.. opening.Members.Select(id => new OrganizationSeat(id,
                From: opening.MemberSince?.TryGetValue(id, out var since) == true ? since : opening.EffectiveSince)),
                .. (body.Seats.IsDefault ? [] : body.Seats)] };
        })]
        };
        return scenario with { Security = security };

        string CatalogPath(string filename)
        {
            if (filename != Path.GetFileName(filename) || string.IsNullOrWhiteSpace(filename))
                throw new InvalidDataException("A security catalog must be a filename.");
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs", filename);
        }
    }

    public static void Validate(Scenario scenario)
    {
        if (scenario.Security is not { } security) return;
        var governments = scenario.Countries.Select(country => country.Id).ToHashSet(StringComparer.Ordinal);
        var regions = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id)))
            .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);
        if (security.FormationNetwork is { } network)
        {
            var seas = new HashSet<string>(StringComparer.Ordinal);
            var ports = (network.Ports ?? []).ToHashSet(StringComparer.Ordinal);
            var links = new HashSet<(string From, string To, bool FleetOnly)>();
            if ((network.SeaRegions ?? []).Any(sea => !sea.Id.StartsWith("sea-", StringComparison.Ordinal) ||
                    regions.ContainsKey(sea.Id) || !seas.Add(sea.Id) ||
                    !Between(sea.West, -180, 180) || !Between(sea.East, -180, 180) || sea.West >= sea.East ||
                    !Between(sea.South, -90, 90) || !Between(sea.North, -90, 90) || sea.South >= sea.North ||
                    !Between(sea.Longitude, sea.West, sea.East) || !Between(sea.Latitude, sea.South, sea.North) ||
                    sea.Outline is { } ring && (string.IsNullOrWhiteSpace(sea.Basin) || ring.Length < 4 ||
                        ring.Any(p => p is not { Length: 2 } || !Between(p[0], sea.West, sea.East) || !Between(p[1], sea.South, sea.North)) ||
                        !ring[0].SequenceEqual(ring[^1]) || sea.AreaKm2 <= 0)) ||
                (network.InlandPorts ?? []).Any(id => !ports.Contains(id) || network.CoastalCells?.ContainsKey(id) != true) ||
                !double.IsFinite(network.DistanceScale) || network.DistanceScale <= 0 || network.Links.IsDefault ||
                (network.Airfields ?? []).Concat(network.Ports ?? []).Any(item => !regions.ContainsKey(item)) ||
                network.LandingCoasts?.Any(item => !regions.ContainsKey(item.Key) || item.Value is not { Km: > 0 } shore ||
                    !double.IsFinite(shore.Km) || !Between(shore.Steep, 0, 1) || !Between(shore.Shoal, 0, 1) ||
                    !Between(shore.Exposure, 0, 1)) == true ||
                network.CoastalCells?.Any(item => !ports.Contains(item.Key) ||
                    !Between(item.Value.Longitude, -180, 180) || !Between(item.Value.Latitude, -90, 90)) == true ||
                network.Links.Any(item => item.From == item.To ||
                    (item.SeaCrossing ? !WaterEndpoint(item.From) || !WaterEndpoint(item.To) ||
                        (!item.FleetOnly && (seas.Contains(item.From) || seas.Contains(item.To)))
                        : !regions.ContainsKey(item.From) || !regions.ContainsKey(item.To)) ||
                    !item.SeaCrossing && (item.FleetOnly || item.SeaDistanceKm is not null) || item.SeaDistanceKm is <= 0 ||
                    item.BorderKm is { } km && (item.SeaCrossing || !double.IsFinite(km) || km <= 0) ||
                    !links.Add(string.CompareOrdinal(item.From, item.To) < 0 ? (item.From, item.To, item.FleetOnly) :
                        (item.To, item.From, item.FleetOnly))))
                throw new InvalidDataException("Invalid formation network.");

            bool WaterEndpoint(string id) => seas.Contains(id) || ports.Contains(id);
        }
        foreach (var permit in security.BasingPermits ?? [])
        {
            if (string.IsNullOrWhiteSpace(permit.RegionId) || !regions.TryGetValue(permit.RegionId, out var host) ||
                !governments.Contains(permit.CountryId) || host == permit.CountryId || permit.From >= permit.Until ||
                string.IsNullOrWhiteSpace(permit.Basis))
                throw new InvalidDataException("Invalid regional basing agreement.");
        }
        if (security.Defense.IsDefault || security.Disputes.IsDefault ||
            security.Defense.Select(item => item.CountryId).Distinct(StringComparer.Ordinal).Count() != security.Defense.Length ||
            security.Defense.Any(item => !governments.Contains(item.CountryId) || item.ActivePersonnel < 0 || item.Reserves < 0 ||
                item.BudgetShare is { } share && !Between(share, 0, 1) || !Between(item.OpeningReadiness, 0, 100)))
            throw new InvalidDataException("Invalid opening defense records.");

        var equipmentPairs = new HashSet<(EquipmentCategory, EquipmentCategory)>();
        foreach (var item in security.EquipmentMatches ?? [])
        {
            if (!Enum.IsDefined(item.First) || !Enum.IsDefined(item.Second) ||
                item.First == item.Second || !equipmentPairs.Add(item.First < item.Second
                    ? (item.First, item.Second) : (item.Second, item.First)))
                throw new InvalidDataException("Invalid equipment pairing.");
        }

        var inventoryDates = new HashSet<(string Country, DateOnly On)>();
        foreach (var item in security.NavalInventories ?? [])
        {
            if (!governments.Contains(item.CountryId) || !security.Defense.Any(force => force.CountryId == item.CountryId) ||
                !inventoryDates.Add((item.CountryId, item.EffectiveOn)) || item.EffectiveOn < scenario.Start ||
                item.EffectiveOn.Year >= 9999 || item.ObservedOn > item.EffectiveOn ||
                item.SurfaceFleet is < 0 || item.Submarines is < 0 || item.AircraftCarriers is < 0 ||
                item.AircraftCarriers > item.SurfaceFleet ||
                item is { SurfaceFleet: null, Submarines: null, AircraftCarriers: null } ||
                item.Evidence is not (EvidenceStatus.Reported or EvidenceStatus.Estimated) ||
                string.IsNullOrWhiteSpace(item.Source) ||
                scenario.Map != "fiction" && (!Uri.TryCreate(item.Source, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Invalid naval inventory for {item.CountryId}.");
        }

        var equipmentDates = new HashSet<(string Country, EquipmentCategory Category, DateOnly On)>();
        foreach (var item in security.EquipmentInventories ?? [])
        {
            if (!security.Defense.Any(force => force.CountryId == item.CountryId) || !Enum.IsDefined(item.Category) ||
                (EquipmentRoster.UsesFleetRegister(item.Category) ? item.Count is not null || item.Level is null : item.Count is null) ||
                !equipmentDates.Add((item.CountryId, item.Category, item.EffectiveOn)) ||
                item.EffectiveOn < scenario.Start || item.ObservedOn > item.EffectiveOn || item.Count < 0 ||
                item.Level is < 0 or > 100 || item.Evidence is not (EvidenceStatus.Reported or EvidenceStatus.Estimated) ||
                !Uri.TryCreate(item.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException($"Invalid equipment observation for {item.CountryId}.");
        }

        var modelDates = new HashSet<(string Country, EquipmentCategory Category, string Model, DateOnly On)>();
        foreach (var item in security.EquipmentModelInventories ?? [])
        {
            if (!security.Defense.Any(force => force.CountryId == item.CountryId) || !Enum.IsDefined(item.Category) ||
                item.Type is { } type && EquipmentRoster.CategoryOf(type) != item.Category ||
                string.IsNullOrWhiteSpace(item.Model) || item.Model != item.Model.Trim() ||
                !modelDates.Add((item.CountryId, item.Category, item.Model.ToUpperInvariant(), item.EffectiveOn)) ||
                item.EffectiveOn < scenario.Start || item.ObservedOn > item.EffectiveOn ||
                item.Count < 0 || item.Level is < 0 or > 100 ||
                item.Evidence is not (EvidenceStatus.Reported or EvidenceStatus.Estimated) ||
                string.IsNullOrWhiteSpace(item.Source) || scenario.Map != "fiction" &&
                    (!Https(item.Source) || item.LevelSource is { } basis && !Https(basis)))
                throw new InvalidDataException($"Invalid equipment model observation for {item.CountryId}.");
        }

        static bool Https(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

        foreach (var defense in security.Defense)
        {
            if (defense.Mobilization is { } policy && (defense.ActivePersonnel is not > 0 || defense.Reserves is null ||
                policy.MonthlyCallups <= 0 || policy.MonthlyReleases <= 0 || !Between(policy.MinimumCivilianWorkforceShare, 0, 1) ||
                policy.CommitmentMonths is <= 0 || string.IsNullOrWhiteSpace(policy.ServiceSystem)))
                throw new InvalidDataException($"Invalid mobilization policy for {defense.CountryId}.");
            if (defense.Composition is { } composition) ValidateComposition(defense, composition, regions, scenario);
            if (defense.ReadinessPolicy is { } readiness && (defense.Composition is null || defense.BudgetShare is not > 0 ||
                defense.ActivePersonnel is not > 0 || readiness.InvestmentLeadMonths is < 1 or > 120 ||
                !Between(readiness.TrainingShare, 0, 1) || readiness.TrainingShare is 0 or 1 ||
                !Between(readiness.MonthlyWear, 0, 1) || readiness.MonthlyWear == 0 ||
                !Between(readiness.MonthlyAdaptation, 0, 1) || readiness.MonthlyAdaptation == 0))
                throw new InvalidDataException($"Invalid defense readiness policy for {defense.CountryId}.");
            if (defense.Governance is { } governance) ValidateMilitaryGovernance(defense, governance, scenario.Start);
            if (defense.Logistics is { } logistics && (security.FormationNetwork is null || defense.Composition is null ||
                defense.BudgetShare is not > 0 || !double.IsFinite(logistics.DailyTransportCapacity) || logistics.DailyTransportCapacity <= 0 ||
                !double.IsFinite(logistics.DailyCostMillionsPerThousand) || logistics.DailyCostMillionsPerThousand <= 0 ||
                !Between(logistics.OperationsBudgetShare, 0, 1) || logistics.OperationsBudgetShare == 0 ||
                !Between(logistics.MinimumCoverage, 0, 1) || logistics.MinimumCoverage == 0 ||
                logistics.ShortfallDays is < 1 or > 365 || logistics.ReviewDays is < 1 or > 365))
                throw new InvalidDataException($"Invalid deployment logistics policy for {defense.CountryId}.");
            if (defense.BranchAssignments?.Any(item => item.Month.Day != 1 || item.Month < scenario.Start || item.From == item.To ||
                item.Personnel <= 0 || !KnownBranch(item.From) || !KnownBranch(item.To)) == true)
                throw new InvalidDataException($"Invalid service branch assignment for {defense.CountryId}.");
            if (defense.Equipment is { } equipment && (scenario.Map != "fiction" || equipment.IsDefaultOrEmpty ||
                equipment.Select(item => item.Category).Distinct().Count() != equipment.Length ||
                equipment.Any(item => !Enum.IsDefined(item.Category) || item.Level is < 0 or > 100 || item.Count is < 0 ||
                    (item.Count is null) != EquipmentRoster.UsesFleetRegister(item.Category) ||
                    item.Count is null && !inventoryDates.Any(entry => entry.Country == defense.CountryId))))
                throw new InvalidDataException($"Invalid fictional equipment roster for {defense.CountryId}.");
            ValidateDefenseRevisions(defense, scenario.Start);

            bool KnownBranch(MilitaryBranch branch) => defense.Composition is { } services &&
                (branch == MilitaryBranch.Unallocated || services.Services.Any(item => item.Branch == branch && item.Personnel is not null));
        }
        foreach (var item in security.Guarantees ?? [])
        {
            if (item.Provider == item.Recipient || !governments.Contains(item.Provider) || !governments.Contains(item.Recipient) ||
                item.Until <= item.Since || !Between(item.Credibility, 0, 1) ||
                string.IsNullOrWhiteSpace(item.Title) || string.IsNullOrWhiteSpace(item.Source))
                throw new InvalidDataException("Invalid explicit deterrence guarantee.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var accessRestrictions = new Dictionary<string, RegionalAccessRestriction>(StringComparer.Ordinal);
        foreach (var dispute in security.Disputes)
        {
            if (string.IsNullOrWhiteSpace(dispute.Id) || !ids.Add(dispute.Id) || string.IsNullOrWhiteSpace(dispute.Name) ||
                !governments.Contains(dispute.SideA) || !governments.Contains(dispute.SideB) ||
                (dispute.SideA == dispute.SideB) != (dispute.DomesticOpposition is not null) ||
                string.IsNullOrWhiteSpace(dispute.ObjectiveA) || string.IsNullOrWhiteSpace(dispute.ObjectiveB) ||
                dispute.ObjectiveA == dispute.ObjectiveB || !Between(dispute.AttitudeA, -100, 100) ||
                !Between(dispute.AttitudeB, -100, 100) || dispute.WarSince > scenario.Start ||
                dispute.OpeningPeaceReviewOn < scenario.Start || dispute.Fronts.IsDefaultOrEmpty ||
                dispute.Fronts.Select(front => front.RegionId).Distinct(StringComparer.Ordinal).Count() != dispute.Fronts.Length)
                throw new InvalidDataException("Invalid opening dispute records.");

            if (dispute.DomesticOpposition is { } actor && (string.IsNullOrWhiteSpace(actor.Id) || governments.Contains(actor.Id) ||
                string.IsNullOrWhiteSpace(actor.Name) || string.IsNullOrWhiteSpace(actor.Source) ||
                !Between(actor.PublicSupport, 0, 100) || !Between(actor.Readiness, 0, 100)))
                throw new InvalidDataException($"Invalid domestic conflict party for {dispute.Id}.");

            foreach (var front in dispute.Fronts)
            {
                if (!ids.Add($"{dispute.Id}-{front.RegionId}") || !regions.TryGetValue(front.RegionId, out var owner) ||
                    owner != dispute.SideA && owner != dispute.SideB || front.ParticipationA <= 0 || front.ParticipationB <= 0 ||
                    !Between(front.ParticipationA, 0, 1) || !Between(front.ParticipationB, 0, 1) || !Between(front.Availability, 0, 1) ||
                    !Between(front.ExhaustionA, 0, 100) || !Between(front.ExhaustionB, 0, 100) ||
                    front.MoraleA is { } moraleA && !Between(moraleA, 0, 100) || front.MoraleB is { } moraleB && !Between(moraleB, 0, 100) ||
                    !Enum.IsDefined(front.OpeningIntensity) || front.OpeningIntensity == BattleIntensity.Quiet ||
                    front.Ceasefire is { } agreement && (dispute.WarSince is null && !dispute.OngoingAtOpening ||
                        agreement.SignedOn > scenario.Start || agreement.ReviewOn <= scenario.Start ||
                        string.IsNullOrWhiteSpace(agreement.Name) || string.IsNullOrWhiteSpace(agreement.Source)))
                    throw new InvalidDataException("Invalid regional contest records.");
                ValidateCoalition(front, dispute, governments);
                var restrictionsInRegion = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in front.AccessRestrictions ?? [])
                {
                    if (string.IsNullOrWhiteSpace(item.Id) || !restrictionsInRegion.Add(item.Id) || item.Until <= item.From ||
                        !Between(item.Factor, 0, 1) || string.IsNullOrWhiteSpace(item.Reason) ||
                        accessRestrictions.TryGetValue(item.Id, out var previous) && previous != item)
                        throw new InvalidDataException($"Invalid regional accessibility restriction for {front.RegionId}.");
                    accessRestrictions.TryAdd(item.Id, item);
                }
            }
            var renewalDates = new HashSet<DateOnly>();
            foreach (var renewal in dispute.Renewals ?? [])
            {
                var warId = $"{dispute.Id}-{renewal.Id}";
                if (string.IsNullOrWhiteSpace(renewal.Id) || !ids.Add(warId) || !renewalDates.Add(renewal.ReviewOn) ||
                    renewal.ReviewOn <= scenario.Start || string.IsNullOrWhiteSpace(renewal.Reason) ||
                    !Between(renewal.RelationshipShock, 0, 100) || !Between(renewal.MinimumGovernmentSupport, 0, 100) ||
                    dispute.Fronts.Any(front => !ids.Add($"{warId}-{front.RegionId}")))
                    throw new InvalidDataException($"Invalid conflict renewal for {dispute.Id}.");
            }
        }
        ValidateMediation(security);
        ValidateVoting(security, scenario.Start, governments);
        ValidateMembership(security, scenario.Start, governments);
        ValidateTradeCases(security, governments, scenario.FoodMarket, regions);
        ValidateTradeArchive(security.TradeArchive ?? [], governments);
        ValidateAid(security, scenario.Start, regions);
        ValidateSanctions(security, scenario.Start, governments);
        ValidateAdministration(security, scenario, regions);
        var impactRegions = security.Disputes.SelectMany(item => item.Fronts).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        var impactIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in security.CivilianImpacts ?? [])
        {
            if (!(scenario.GlobalCalibration ? regions.ContainsKey(item.RegionId) : impactRegions.Contains(item.RegionId)) ||
                !impactIds.Add(item.RegionId) || string.IsNullOrWhiteSpace(item.Source) ||
                !Between(item.ProductionCapacityLoss, 0, 1) || !Between(item.TreatmentCapacityLoss, 0, 1) ||
                !Between(item.CapitalDamageSharePerMonth, 0, 1) || item.AdditionalCareDemand < 0 ||
                item.Displacement is { } policy && (!regions.ContainsKey(policy.HostRegionId) || item.RegionId == policy.HostRegionId ||
                    policy.DailyArrivalsAtHighIntensity <= 0 || policy.DailyReturnCapacity < 0 || policy.ShelterCapacity <= 0 ||
                    policy.MinimumQuietDays <= 0) || item.Casualties is { } casualties &&
                    (!Between(casualties.DeathsPerHighIntensityDay, 0, int.MaxValue) ||
                    !Between(casualties.InjuriesPerHighIntensityDay, 0, int.MaxValue)))
                throw new InvalidDataException($"Invalid civilian conflict effects for {item.RegionId}.");
        }
        ValidateStrategicIncidents(scenario, security, regions, impactIds);
        ValidateRecoveryData(scenario, security, regions, governments, impactRegions);
        ValidateTransportRestrictions(scenario, security, regions);
    }

    private static void ValidateTransportRestrictions(Scenario scenario, SecurityDefinition security,
        Dictionary<string, string> owners)
    {
        if (security.TransportRestrictions is not { IsEmpty: false } rules) return;
        if (scenario.CivilTransport is not { } transport)
            throw new InvalidDataException("Conflict restrictions require configured civil terminals.");
        var terminals = transport.Terminals.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var disputes = security.Disputes.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Id) || !ids.Add(rule.Id) ||
                string.IsNullOrWhiteSpace(rule.DisputeId) || !disputes.TryGetValue(rule.DisputeId, out var dispute) ||
                string.IsNullOrWhiteSpace(rule.TerminalId) || !terminals.TryGetValue(rule.TerminalId, out var terminal) ||
                !transport.Connections.Any(item => item.FromTerminalId == rule.TerminalId || item.ToTerminalId == rule.TerminalId) ||
                rule.From < scenario.Start || rule.Until <= rule.From || !Between(rule.LostShare, 0, 1) || rule.LostShare == 0)
                throw new InvalidDataException($"Invalid civil transport restriction {rule.Id}.");

            if (rule.IssuerCountryId is { } issuer)
            {
                var target = owners[terminal.RegionId];
                var opposingSides = (issuer == dispute.SideA && target == dispute.SideB ||
                    issuer == dispute.SideB && target == dispute.SideA) && issuer != target;
                var hasNavy = security.Defense.FirstOrDefault(item => item.CountryId == issuer)?.Composition?.Services
                    .Any(item => item.Branch == MilitaryBranch.Navy && item.Personnel > 0) == true;
                if (terminal.Mode != "port" || !opposingSides || dispute.DomesticOpposition is not null || !hasNavy)
                    throw new InvalidDataException($"Invalid naval blockade {rule.Id}.");
            }
            else if (!dispute.Fronts.Any(front => front.RegionId == terminal.RegionId))
                throw new InvalidDataException($"Transport restriction {rule.Id} requires a conflict front in the terminal region.");
        }
    }

    private static void ValidateMediation(SecurityDefinition security)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var channel in security.MediationChannels ?? [])
            if (string.IsNullOrWhiteSpace(channel.Id) || !ids.Add(channel.Id) ||
                !security.Disputes.Any(item => item.Id == channel.DisputeId && item.SideA != item.SideB) ||
                string.IsNullOrWhiteSpace(channel.Mediator) || string.IsNullOrWhiteSpace(channel.Title) ||
                channel.Until <= channel.From || !Between(channel.PoliticalSupport, 1, 25) ||
                !Uri.TryCreate(channel.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("Invalid diplomatic mediation channel.");
    }

    private static void ValidateMilitaryGovernance(DefenseDefinition defense, MilitaryGovernancePolicy policy, DateOnly start)
    {
        var appointments = (policy.Appointments ?? []).OrderBy(item => item.ProposedOn).ToArray();
        if (!Enum.IsDefined(policy.Approver) || string.IsNullOrWhiteSpace(policy.OpeningCommander) ||
            !Between(policy.MinimumGovernmentSupport, 0, 100) || !Between(policy.CrisisCivilianControl, 0, 100) ||
            !Between(policy.RestoredCivilianControl, policy.CrisisCivilianControl, 100) ||
            policy.CrisisCivilianControl == policy.RestoredCivilianControl || policy.TransitionDays is < 1 or > 365 ||
            appointments.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != appointments.Length ||
            appointments.Any(item => string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Commander) ||
                item.ProposedOn < start || item.ProposedOn >= item.EffectiveOn) ||
            appointments.Zip(appointments.Skip(1)).Any(pair => pair.First.EffectiveOn > pair.Second.ProposedOn))
            throw new InvalidDataException($"Invalid military governance policy for {defense.CountryId}.");
    }

    private static void ValidateRecoveryData(Scenario scenario, SecurityDefinition security, Dictionary<string, string> regions,
        HashSet<string> governments, HashSet<string> contested)
    {
        var losses = new HashSet<(string, string, MilitaryBranch)>();
        foreach (var loss in security.ServiceLosses ?? [])
        {
            if (scenario.Map != "fiction" && !scenario.GlobalCalibration || !governments.Contains(loss.CountryId) || !contested.Contains(loss.RegionId) ||
                loss.PersonnelPerActiveDay <= 0 || !losses.Add((loss.CountryId, loss.RegionId, loss.Branch)) ||
                security.Defense.FirstOrDefault(item => item.CountryId == loss.CountryId)?.Composition is not { } composition ||
                !composition.Services.Any(item => item.Branch == loss.Branch && item.Personnel > 0))
                throw new InvalidDataException("Invalid fictional service loss policy.");
            if (loss.Recovery is { } recovery &&
                (string.IsNullOrWhiteSpace(recovery.ResidentRegionId) ||
                 regions.GetValueOrDefault(recovery.ResidentRegionId) != loss.CountryId ||
                 recovery.DeathsPerActiveDay < 0 || recovery.DeathsPerActiveDay > loss.PersonnelPerActiveDay ||
                 recovery.EstimatedFatalShare is { } share && (recovery.DeathsPerActiveDay != 0 || !Between(share, 0, 1)) ||
                 recovery.RecoveryDays is < 1 or > 3_650 || !Between(recovery.ReturnToServiceShare, 0, 1) ||
                 !Between(recovery.MonthlyVeteranBenefitMillions, 0, 1) || recovery.VeteranBenefitMonths is < 0 or > 120 ||
                 (recovery.MonthlyVeteranBenefitMillions > 0) != (recovery.VeteranBenefitMonths > 0)))
                throw new InvalidDataException("Invalid fictional service recovery policy.");
        }
        var vitalRegions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rate in security.VitalRates ?? [])
            if (string.IsNullOrWhiteSpace(rate.RegionId) || !regions.ContainsKey(rate.RegionId) || !vitalRegions.Add(rate.RegionId) ||
                !Between(rate.AnnualBirthRate, 0, 1) || !Between(rate.AnnualOrdinaryDeathRate, 0, 1))
                throw new InvalidDataException("Invalid regional vital rates.");
        var grantIds = new HashSet<string>(StringComparer.Ordinal);
        var grantRegions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in security.ReconstructionGrants ?? [])
            if (string.IsNullOrWhiteSpace(grant.Id) || !grantIds.Add(grant.Id) || !contested.Contains(grant.RegionId) ||
                !grantRegions.Add(grant.RegionId) || grant.AuthorizedOn > grant.FirstMonth || grant.FirstMonth.Day != 1 ||
                !double.IsFinite(grant.PledgedMillionsUsd) || grant.PledgedMillionsUsd <= 0 ||
                !double.IsFinite(grant.MonthlyLimitMillionsUsd) || grant.MonthlyLimitMillionsUsd <= 0 || string.IsNullOrWhiteSpace(grant.Source))
                throw new InvalidDataException("Invalid reconstruction grant.");
        foreach (var item in security.PeriodEvidence ?? [])
            if (!governments.Contains(item.CountryId) || string.IsNullOrWhiteSpace(item.Kind) || string.IsNullOrWhiteSpace(item.Title) ||
                !Uri.TryCreate(item.Source, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("Invalid defense evidence.");
        if (scenario.FoodMarket is null && security.Sanctions?.Any(item => item.Instrument == SanctionInstrument.Staples) == true)
            throw new InvalidDataException("A commercial staple restriction requires a staple market.");
    }

    private static void ValidateStrategicIncidents(Scenario scenario, SecurityDefinition security,
        Dictionary<string, string> owners, HashSet<string> affected)
    {
        if (security.StrategicIncidents is not { IsEmpty: false } && security.NuclearReserves is not { IsEmpty: false } &&
            security.AirDefenses is not { IsEmpty: false } && !security.AutomaticAirRaids) return;
        if (scenario.Map != "fiction" &&
            ((security.StrategicIncidents ?? []).Any(item => item.Kind == StrategicIncidentKind.NuclearUse || item.Flight is null) ||
                security.NuclearReserves is { IsEmpty: false }))
            throw new InvalidDataException("Nuclear reserves and strategic incidents without a conventional flight require a fictional scenario.");
        if (security.AutomaticAirRaids && (security.FormationNetwork is null || affected.Count == 0))
            throw new InvalidDataException("Automatic air raids require formation routes and regional civilian impact rules.");
        var airDefense = new HashSet<(string Country, string Region)>();
        foreach (var item in security.AirDefenses ?? [])
            if (string.IsNullOrWhiteSpace(item.RegionId) || string.IsNullOrWhiteSpace(item.CountryId) ||
                owners.GetValueOrDefault(item.RegionId) != item.CountryId || item.Systems < 0 || item.Level is < 0 or > 100 ||
                item.MissileDefenseSystems < 0 || item.MissileDefenseLevel is < 0 or > 100 ||
                !airDefense.Add((item.CountryId, item.RegionId)))
                throw new InvalidDataException("Invalid regional air or missile defense.");
        var reserves = new HashSet<(string Country, string Region)>();
        foreach (var item in security.NuclearReserves ?? [])
            if (string.IsNullOrWhiteSpace(item.RegionId) || string.IsNullOrWhiteSpace(item.CountryId) ||
                owners.GetValueOrDefault(item.RegionId) != item.CountryId || item.GameUnits <= 0 ||
                !reserves.Add((item.CountryId, item.RegionId)))
                throw new InvalidDataException("Invalid fictional nuclear reserve.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in security.StrategicIncidents ?? [])
        {
            var dispute = security.Disputes.FirstOrDefault(row => row.Id == item.DisputeId);
            var nuclear = item.Kind == StrategicIncidentKind.NuclearUse;
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.RegionId) ||
                item.On <= scenario.Start || !Enum.IsDefined(item.Kind) ||
                dispute is null || dispute.DomesticOpposition is not null || item.CountryId != dispute.SideA && item.CountryId != dispute.SideB ||
                owners.GetValueOrDefault(item.RegionId) == item.CountryId || !dispute.Fronts.Any(front => front.RegionId == item.RegionId) ||
                !affected.Contains(item.RegionId) ||
                (nuclear ? item.ReserveRegionId is null || !reserves.Contains((item.CountryId, item.ReserveRegionId))
                    : item.ReserveRegionId is not null))
                throw new InvalidDataException("Invalid fictional strategic incident.");
            if (item.Flight is { } flight)
            {
                var route = flight.OverflightRegions ?? [];
                if (flight.TechPower is < 0 or > 100 || route.IsDefault || route.Length > 32 ||
                    route.Any(region => string.IsNullOrWhiteSpace(region) || region == item.RegionId || !owners.ContainsKey(region)) ||
                    route.Distinct(StringComparer.Ordinal).Count() != route.Length)
                    throw new InvalidDataException($"Invalid flight regions or tech power for strategic incident {item.Id}.");
            }
        }
    }

    private static void ValidateTradeCases(SecurityDefinition security, HashSet<string> governments,
        FoodMarketDefinition? market, Dictionary<string, string> owners)
    {
        var bodies = (security.VotingBodies ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var reviewed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in security.TradeCases ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Title) ||
                !bodies.TryGetValue(item.BodyId, out var body) || item.Complainant == item.Respondent ||
                !governments.Contains(item.Complainant) || !governments.Contains(item.Respondent) ||
                !item.HistoricalRequest && item.Source is not null ||
                item.HistoricalRequest && (!Uri.TryCreate(item.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps ||
                    !body.Seats.Any(seat => seat.CountryId == item.Complainant && seat.IsHeld(item.AvailableOn)) ||
                    !body.Seats.Any(seat => seat.CountryId == item.Respondent && seat.IsHeld(item.AvailableOn))))
                throw new InvalidDataException($"Invalid trade case {item.Id}.");
            if (item.Panel is not { } panel) continue;
            if (panel.EstablishmentDays is < 1 or > 90 || panel.ReportDays is < 1 or > 365 ||
                panel.AdoptionDays is < 20 or > 60 || string.IsNullOrWhiteSpace(panel.Finding))
                throw new InvalidDataException($"Invalid trade panel calendar for {item.Id}.");
            if (panel.Appeal is { } appeal && (appeal.ReportDays is < 1 or > 90 || appeal.AdoptionDays is < 1 or > 30 ||
                string.IsNullOrWhiteSpace(appeal.Finding) || appeal.OverturnsRemedy && !panel.RequiresChange))
                throw new InvalidDataException($"Invalid trade appeal calendar for {item.Id}.");
            if (panel.Compliance is { } compliance &&
                (compliance.ReviewDays is < 1 or > 90 || compliance.FilingDays is < 1 or > 90))
                throw new InvalidDataException($"Invalid trade compliance calendar for {item.Id}.");
            if (panel.RestrictionId is not { } restrictionId)
            {
                if (panel.ImplementationDays is not null || panel.ReplacementPremium is not null || panel.Compliance is not null)
                    throw new InvalidDataException($"Trade panel {item.Id} has a remedy without a modeled restriction.");
                continue;
            }
            var restriction = security.Sanctions?.FirstOrDefault(entry => entry.Id == restrictionId);
            if (restriction is null || !reviewed.Add(restrictionId) || restriction.Issuer != item.Respondent ||
                restriction.Target != item.Complainant || restriction.Instrument != SanctionInstrument.Staples ||
                restriction.ProposalId is not null || restriction.BackedFrom > item.AvailableOn ||
                panel.ImplementationDays is not (>= 1 and <= 450) ||
                panel.ReplacementPremium is not { } premium || !Between(premium, 0, 5) ||
                market?.Links.Any(link => owners.GetValueOrDefault(link.FromRegionId) == item.Respondent &&
                    owners.GetValueOrDefault(link.ToRegionId) == item.Complainant) != true)
                throw new InvalidDataException($"Invalid trade panel remedy for {item.Id}.");
        }
    }

    private static void ValidateTradeArchive(IEnumerable<HistoricalTradeCase> cases, HashSet<string> governments)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in cases)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Title) ||
                string.IsNullOrWhiteSpace(item.Complainant) || string.IsNullOrWhiteSpace(item.Respondent) ||
                item.CountryIds.IsDefaultOrEmpty || item.CountryIds.Distinct(StringComparer.Ordinal).Count() != item.CountryIds.Length ||
                item.CountryIds.Any(id => !governments.Contains(id)) || item.Milestones.IsDefaultOrEmpty ||
                !item.Milestones.Any(row => row.On == item.RequestedOn) ||
                item.Milestones.Any(row => string.IsNullOrWhiteSpace(row.Title) ||
                    !Uri.TryCreate(row.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Invalid historical trade case {item.Id}.");
        }
    }

    private static void ValidateMembership(SecurityDefinition security, DateOnly start, HashSet<string> governments)
    {
        var bodies = (security.VotingBodies ?? []).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var supporting = (security.Proposals ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var dates = new HashSet<(string, string, DateOnly)>();
        foreach (var item in security.MembershipChanges ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || !bodies.Contains(item.BodyId) ||
                !dates.Add((item.BodyId, item.CountryId, item.EffectiveOn)) || !governments.Contains(item.CountryId) ||
                string.IsNullOrWhiteSpace(item.Reason) || string.IsNullOrWhiteSpace(item.Source) || !Enum.IsDefined(item.Status) ||
                !item.Historical && item.EffectiveOn < start || item.Historical && item.RequiresProposal is not null ||
                item.RequiresProposal is { } id && (!supporting.TryGetValue(id, out var proposal) || proposal.VoteOn >= item.EffectiveOn))
                throw new InvalidDataException($"Invalid organization membership change {item.Id}.");
        }
    }

    private static void ValidateDefenseRevisions(DefenseDefinition defense, DateOnly start)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var nextApproval = start;
        var branches = (defense.Composition?.Services ?? []).Select(item => item.Branch).ToHashSet();
        foreach (var item in (defense.BudgetRevisions ?? []).OrderBy(item => item.ApprovedOn))
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Reason) ||
                item.ApprovedOn < nextApproval || item.EffectiveMonth <= item.ApprovedOn || item.EffectiveMonth.Day != 1 ||
                item.BudgetShare is null && item.Allocations is null ||
                item.BudgetShare is { } share && !Between(share, 0, 1) ||
                item.Allocations is { } plan && (defense.Composition is null || !branches.SetEquals(plan.Keys) ||
                    plan.Values.Any(value => !Between(value, 0, 1)) || plan.Values.Sum() > 1))
                throw new InvalidDataException($"Invalid defense budget revision for {defense.CountryId}.");
            nextApproval = item.EffectiveMonth;
        }
    }

    private static void ValidateCoalition(FrontDefinition front, DisputeDefinition dispute, HashSet<string> governments)
    {
        foreach (var group in (front.Coalition ?? []).GroupBy(item => item.CountryId))
        {
            if (!governments.Contains(group.Key) || group.Key == dispute.SideA || group.Key == dispute.SideB)
                throw new InvalidDataException($"Invalid coalition member {group.Key} in {dispute.Id}.");
            DateOnly? until = DateOnly.MinValue;
            foreach (var item in group.OrderBy(item => item.From))
            {
                if (until is null || item.From < until || item.Until <= item.From || !Enum.IsDefined(item.Side) ||
                    !Between(item.Commitment, 0, 1) || item.Commitment == 0 || !Between(item.Morale, 0, 100) ||
                    string.IsNullOrWhiteSpace(item.Reason))
                    throw new InvalidDataException($"Invalid coalition mandate for {item.CountryId} in {dispute.Id}.");
                until = item.Until;
            }
        }
    }

    private static void ValidateAdministration(SecurityDefinition security, Scenario scenario, Dictionary<string, string> regions)
    {
        var governments = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var disputes = security.Disputes.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var dates = new HashSet<(string, DateOnly)>();
        foreach (var item in security.AdministrationAgreements ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Basis) ||
                !dates.Add((item.RegionId, item.EffectiveOn)) || item.EffectiveOn <= scenario.Start ||
                !regions.ContainsKey(item.RegionId) || !governments.ContainsKey(item.From) || !governments.ContainsKey(item.To) ||
                item.From == item.To || item.TransferAccounts && item.EffectiveOn.Day != 1 ||
                item.DisputeId is { } id && (!disputes.TryGetValue(id, out var dispute) ||
                    !dispute.Fronts.Any(front => front.RegionId == item.RegionId) ||
                    !(dispute.SideA == item.From && dispute.SideB == item.To || dispute.SideA == item.To && dispute.SideB == item.From)))
                throw new InvalidDataException($"Invalid administration agreement {item.Id}.");
        }
    }

    private static void ValidateSanctions(SecurityDefinition security, DateOnly start, HashSet<string> governments)
    {
        var proposals = (security.Proposals ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in security.Sanctions ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Purpose) ||
                !governments.Contains(item.Issuer) || !governments.Contains(item.Target) || item.Issuer == item.Target ||
                item.ApprovedOn < start || item.BackedFrom <= item.ApprovedOn || item.ReviewOn < item.BackedFrom || item.EndsOn <= item.ReviewOn ||
                !Enum.IsDefined(item.Instrument) || item.RestrictedShare <= 0 || !Between(item.RestrictedShare, 0, 1) ||
                item.ProposalId is { } requirement &&
                (!proposals.TryGetValue(requirement, out var proposal) || proposal.VoteOn > item.ApprovedOn) ||
                item.EndIfDisputeSettled is { } dispute && !security.Disputes.Any(row => row.Id == dispute))
                throw new InvalidDataException($"Invalid trade sanction {item.Id}.");
        }
    }

    private static void ValidateAid(SecurityDefinition security, DateOnly start, Dictionary<string, string> regions)
    {
        var proposals = (security.Proposals ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var disputes = security.Disputes.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in security.FoodAid ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Purpose) ||
                !regions.TryGetValue(item.FromRegion, out var donor) || !regions.TryGetValue(item.ToRegion, out var recipient) ||
                donor == recipient || item.PledgedOn < start || item.FinalDeliveryMonth < item.FirstDeliveryMonth ||
                item.FirstDeliveryMonth.Day != 1 || item.FinalDeliveryMonth.Day != 1 ||
                new DateOnly(item.PledgedOn.Year, item.PledgedOn.Month, 1) > item.FirstDeliveryMonth ||
                !double.IsFinite(item.PledgedUnits) || item.PledgedUnits <= 0 ||
                !double.IsFinite(item.MonthlyCapacity) || item.MonthlyCapacity < 0 ||
                item.UnitValueUsd is { } unitValue && (!double.IsFinite(unitValue) || unitValue <= 0) ||
                item.ActiveDisputeId is { } dispute && !disputes.Contains(dispute) ||
                item.ProposalId is { } requirement &&
                (!proposals.TryGetValue(requirement, out var proposal) || proposal.VoteOn > item.PledgedOn))
                throw new InvalidDataException($"Invalid humanitarian food aid offer {item.Id}.");
        }
    }

    private static void ValidateVoting(SecurityDefinition security, DateOnly start, HashSet<string> governments)
    {
        var bodies = new Dictionary<string, VotingBody>(StringComparer.Ordinal);
        foreach (var body in security.VotingBodies ?? [])
        {
            if (string.IsNullOrWhiteSpace(body.Id) || string.IsNullOrWhiteSpace(body.Name) || string.IsNullOrWhiteSpace(body.Source) ||
                body.Seats.IsDefaultOrEmpty || body.Seats.Any(item => !governments.Contains(item.CountryId) || item.Until <= item.From) ||
                !bodies.TryAdd(body.Id, body))
                throw new InvalidDataException("Invalid voting body.");
            foreach (var leases in body.Seats.GroupBy(item => item.CountryId))
            {
                DateOnly? until = DateOnly.MinValue;
                foreach (var lease in leases.OrderBy(item => item.From))
                {
                    if (until is null || (lease.From ?? DateOnly.MinValue) < until)
                        throw new InvalidDataException($"Overlapping voting seats for {leases.Key}.");
                    until = lease.Until;
                }
            }
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var disputes = security.Disputes.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var proposal in security.Proposals ?? [])
        {
            if (string.IsNullOrWhiteSpace(proposal.Id) || !ids.Add(proposal.Id) || string.IsNullOrWhiteSpace(proposal.Title) ||
                string.IsNullOrWhiteSpace(proposal.LegalEffect) || !Enum.IsDefined(proposal.Rule) || proposal.Version <= 0 ||
                proposal.ProposedOn < start || proposal.VoteOn <= proposal.ProposedOn || !Between(proposal.BaseSupport, -100, 100) ||
                !disputes.Contains(proposal.DisputeId) || !bodies.TryGetValue(proposal.BodyId, out var body) ||
                proposal.RequirePartiesToAbstain && proposal.Rule != VoteRule.CouncilSubstantive ||
                proposal.SupportAdjustments?.Any(item => !governments.Contains(item.Key) || !Between(item.Value, -100, 100)) == true)
                throw new InvalidDataException($"Invalid international proposal {proposal.Id}.");

            var seats = body.Seats.Where(item => item.IsHeld(proposal.VoteOn)).ToArray();
            var admitted = security.MembershipChanges?.Any(item => item.BodyId == body.Id && item.CountryId == proposal.Sponsor &&
                item.Status == MembershipStatus.Member && item.EffectiveOn <= proposal.VoteOn) == true;
            if (!seats.Any(item => item.CountryId == proposal.Sponsor) && !admitted ||
                proposal.Rule is VoteRule.CouncilSubstantive or VoteRule.CouncilProcedural &&
                (seats.Length != 15 || seats.Count(item => item.Permanent) != 5))
                throw new InvalidDataException($"Invalid voting seats for {proposal.Id}.");
        }
    }

    private static void ValidateComposition(DefenseDefinition defense, MilitaryComposition composition,
        Dictionary<string, string> regions, Scenario scenario)
    {
        if (composition.Services.IsDefault || composition.Presence.IsDefault || string.IsNullOrWhiteSpace(composition.Source) ||
            !Enum.IsDefined(composition.Evidence))
            throw new InvalidDataException($"Missing military composition for {defense.CountryId}.");
        if (composition.NationalExpenditure is { } costs &&
            (costs.Year <= 0 || costs.Year > scenario.Start.Year || string.IsNullOrWhiteSpace(costs.Source) ||
             !double.IsFinite(costs.Total) || costs.Total <= 0 || !Between(costs.Compensation, 0, costs.Total) ||
             !Between(costs.Investment, 0, costs.Total - costs.Compensation)))
            throw new InvalidDataException($"Invalid national defense expenditure for {defense.CountryId}.");
        var services = composition.Services;
        if (services.Select(item => item.Branch).Distinct().Count() != services.Length ||
            services.Sum(item => item.BudgetShare) > 1 || services.Sum(item => (long)(item.Personnel ?? 0)) > defense.ActivePersonnel ||
            services.Sum(item => (long)(item.Reserves ?? 0)) > defense.Reserves ||
            services.Any(item => !ValidService(item)))
            throw new InvalidDataException($"Invalid service accounts for {defense.CountryId}.");

        var roster = new Dictionary<(MilitaryBranch, string), long>();
        var terminals = (scenario.CivilTransport?.Terminals ?? []).ToLookup(item => (item.RegionId, item.Mode));
        foreach (var item in composition.Presence)
        {
            var mode = item.Branch == MilitaryBranch.Navy ? "port" : "airport";
            if (!Enum.IsDefined(item.Branch) || item.Branch is MilitaryBranch.Strategic || !regions.ContainsKey(item.RegionId) ||
                item.Mobility is { } mobility && (item.Branch != MilitaryBranch.Land || !Enum.IsDefined(mobility)) ||
                item.Personnel < 0 || item.ApproximateSite && item.Branch is not (MilitaryBranch.Air or MilitaryBranch.Navy) ||
                item.ApproximateSite && item.Branch == MilitaryBranch.Navy && !terminals[(item.RegionId, mode)].Any() ||
                item.SiteName is not null && (!item.ApproximateSite || string.IsNullOrWhiteSpace(item.SiteName)) ||
                item.SharedTerminalId is { } id && (!item.ApproximateSite || !terminals[(item.RegionId, mode)].Any(site => site.Id == id)) ||
                !roster.TryAdd((item.Branch, item.RegionId), item.Personnel))
                throw new InvalidDataException($"Invalid military presence for {defense.CountryId}.");
        }
        if (roster.Values.Sum() > (defense.ActivePersonnel ?? 0) ||
            roster.GroupBy(item => item.Key.Item1).Any(group =>
                services.FirstOrDefault(item => item.Branch == group.Key)?.Personnel is { } cap && group.Sum(item => item.Value) > cap))
            throw new InvalidDataException($"Regional military presence exceeds personnel for {defense.CountryId}.");

        foreach (var day in (composition.Transfers ?? []).OrderBy(item => item.On).GroupBy(item => item.On))
        {
            foreach (var departures in day.GroupBy(item => (item.Branch, item.FromRegionId)))
            {
                if (day.Key <= scenario.Start || departures.Sum(item => (long)item.Personnel) > roster.GetValueOrDefault(departures.Key) ||
                    departures.Any(item => item.Personnel <= 0 || item.FromRegionId == item.ToRegionId || !regions.ContainsKey(item.ToRegionId)))
                    throw new InvalidDataException($"Invalid military presence transfer for {defense.CountryId}.");
            }
            foreach (var item in day)
            {
                roster[(item.Branch, item.FromRegionId)] -= item.Personnel;
                var destination = (item.Branch, item.ToRegionId);
                roster[destination] = roster.GetValueOrDefault(destination) + item.Personnel;
            }
        }
    }

    private static bool ValidService(ServiceDefinition item) =>
        Enum.IsDefined(item.Branch) && item.Branch != MilitaryBranch.Unallocated && item.Personnel is not < 0 &&
        item.Reserves is not < 0 && Between(item.BudgetShare, 0, 1) && Between(item.PayrollShare, 0, 1) &&
        Between(item.InvestmentShare, 0, 1 - item.PayrollShare) &&
        (item.Infantry is null || item.Branch == MilitaryBranch.Land && item.Infantry >= 0 && item.Infantry <= item.Personnel) &&
        (item.SubmarinePersonnel is null || item.Branch == MilitaryBranch.Navy && item.SubmarinePersonnel >= 0 && item.SubmarinePersonnel <= item.Personnel) &&
        (item.SurfaceFleet is null || item.Branch == MilitaryBranch.Navy && item.SurfaceFleet >= 0) &&
        (item.Submarines is null || item.Branch == MilitaryBranch.Navy && item.Submarines >= 0) &&
        (item.Aircraft is null || item.Branch == MilitaryBranch.Air && item.Aircraft >= 0) &&
        (item.StrategicStatus is null || item.Branch == MilitaryBranch.Strategic) &&
        (item.SubmarineEvidence is null || item.Branch == MilitaryBranch.Navy && Enum.IsDefined(item.SubmarineEvidence.Value)) &&
        (item.PersonnelEvidence is null || Enum.IsDefined(item.PersonnelEvidence.Value)) &&
        (item.IncludedSubmarineShare is null || item.Branch == MilitaryBranch.Navy && Between(item.IncludedSubmarineShare.Value, 0, 1)) &&
        (item.IncludedStrategicShare is null || Between(item.IncludedStrategicShare.Value, 0, 1)) &&
        (item.IncludedSubmarineShare ?? 0) + (item.IncludedStrategicShare ?? 0) <= 1;

    private static bool Between(double value, double minimum, double maximum) => value >= minimum && value <= maximum;
}
