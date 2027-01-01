using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

internal static class SecurityViews
{
    // The map and the cabinet must read the same directed pair, including
    // the precedence of live disputes over earlier bilateral observations.
    internal static Func<string, BilateralScore> OpinionReader(SecurityDefinition? rules, SecurityState security,
        string country, IEnumerable<DisputeState> disputes)
    {
        var modeled = (rules?.Disputes ?? []).Where(d => d.Modeled).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var live = BilateralDiplomacy.IndexDisputes(disputes, modeled);
        var opening = rules?.OpeningRelationships?.TryGetValue(country, out var rows) == true && !rows.IsDefaultOrEmpty
            ? rows.ToDictionary(item => item.PartnerId, StringComparer.Ordinal) : null;
        return partner =>
        {
            var key = BilateralDiplomacy.Key(country, partner);
            return BilateralDiplomacy.Score(country, partner, opening?.GetValueOrDefault(partner),
                live.GetValueOrDefault(key), security.DiplomaticRelations, key);
        };
    }

    public static IResult SeaRegions(string id, Worlds worlds)
    {
        if (worlds.Find(id)?.Scenario.Security?.FormationNetwork?.SeaRegions is not { IsEmpty: false } regions)
            return Results.NotFound();
        return Results.Ok(new
        {
            Type = "FeatureCollection",
            Features = regions.Select(region => new
            {
                Type = "Feature",
                Properties = new { region.Id, region.Name, region.AreaKm2, Lake = region.Outline != null },
                Geometry = new
                {
                    Type = "Polygon",
                    Coordinates = new[] { region.Outline ?? new[]
                    {
                        new[] { region.West, region.South }, new[] { region.East, region.South },
                        new[] { region.East, region.North }, new[] { region.West, region.North },
                        new[] { region.West, region.South }
                    } }
                }
            })
        });
    }

    public static int AvailableReserve(NuclearReserve reserve, SecurityState? security) =>
        reserve.GameUnits - (security?.StrategicHistory ?? []).Count(row =>
            row.Incident.CountryId == reserve.CountryId && row.Incident.ReserveRegionId == reserve.RegionId);

    private static RouteEndpoint CoastalPoint(Scenario scenario, RouteEndpoint region) =>
        scenario.Security?.FormationNetwork?.CoastalCells?.GetValueOrDefault(region.Id) is { } cell
            ? region with { Longitude = cell.Longitude, Latitude = cell.Latitude } : region;

    public static IReadOnlyList<JourneyView> Journeys(Scenario scenario, WorldState world,
        IReadOnlyDictionary<string, RouteEndpoint> territories)
    {
        // A convoy can share most of its waypoints. Land and sea coordinates
        // for the same coastal region must remain distinct.
        Dictionary<string, RouteEndpoint>? marine = null;
        RouteEndpoint Point(string id, bool navy)
        {
            if (navy && marine?.TryGetValue(id, out var known) == true) return known;
            if (!territories.TryGetValue(id, out var region))
            {
                var sea = SeaRegionAt(scenario, id)!;
                region = new(id, sea.Name, sea.Longitude, sea.Latitude);
            }
            if (!navy) return region;
            marine ??= new(StringComparer.Ordinal);
            return marine[id] = CoastalPoint(scenario, region);
        }
        var result = new List<JourneyView>();
        Dictionary<string, double>? rates = null;
        foreach (var force in world.Security?.Defense ?? [])
        {
            CountryDefinition? country = null;
            var rate = 0d;
            foreach (var group in force.Composition?.Formations ?? [])
            {
                if (group.Movement is not { } move) continue;
                if (country == null)
                {
                    country = ScenarioIndex.For(scenario).Countries[force.CountryId];
                    rates ??= world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar, StringComparer.Ordinal);
                    rate = rates[country.CurrencyId];
                }
                var route = move.Route is { Length: > 0 } path ? path : [group.RegionId];
                var leg = (uint)move.LegIndex < route.Length && route[move.LegIndex] == group.RegionId
                    ? move.LegIndex : Math.Max(0, route.IndexOf(group.RegionId));
                var navy = group.Branch == MilitaryBranch.Navy;
                var points = new RouteEndpoint[route.Length];
                for (var i = 0; i < points.Length; i++) points[i] = Point(route[i], navy);
                var destination = route[^1] == move.DestinationRegionId ? points[^1] : Point(move.DestinationRegionId, navy);
                // A staging base or embarkation port is not the assigned battlefield.
                var battleId = move.Purpose == MarchPurpose.Deployment && group.Branch == MilitaryBranch.Land &&
                    group.Mission is { } mission && mission.RegionId == destination.Id ? mission.BattleId : null;
                result.Add(new(move.OrderId, country.Id, country.Name, group.Id, group.Branch, group.Personnel, move.Purpose,
                    points, destination, leg, move.LegProgress, move.DistanceKm,
                    move.Mode, move.Waiting, move.WaitingDays, world.Date.DayNumber - (move.StartedOn ?? world.Date).DayNumber,
                    move.Reroutes, group.Fatigue, move.Costs ?? new(), country.CurrencyId, rate, move.Transit ?? [], battleId));
            }
        }
        return result;
    }

    private static Dictionary<string, string> Administrators(Scenario scenario, SecurityState security)
    {
        var administrators = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id)))
            .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);
        foreach (var item in security.Administration ?? []) administrators[item.RegionId] = item.Administrator;
        foreach (var item in security.Occupations ?? []) administrators[item.RegionId] = item.Controller;
        return administrators;
    }

    private static void AddRegionalMarkers(List<MilitaryMarkerView> result, Scenario scenario, DefenseState defense,
        CountryDefinition country, IReadOnlyDictionary<string, RouteEndpoint> territories, Dictionary<string, string> administrators)
    {
        foreach (var group in ArmyFormations.RegionalPersonnel(defense).Where(item => item.Personnel > 0).GroupBy(item => item.RegionId))
        {
            var land = territories.GetValueOrDefault(group.Key);
            var sea = land is null ? SeaRegionAt(scenario, group.Key) : null;
            if (land is null && sea is null) continue;
            var position = land ?? new RouteEndpoint(sea!.Id, sea.Name, sea.Longitude, sea.Latitude);
            result.Add(new(country.Id, country.Name, country.Flag, position, sea is null ? "Regional" : "Navy",
                group.Sum(item => item.Personnel), false, false, administrators.GetValueOrDefault(group.Key)));
        }
    }

    // The unselected overview drops all station and national markers. Avoid
    // building the naval inventory and site directory only to discard them.
    public static IReadOnlyList<MilitaryMarkerView> RegionalMarkers(Scenario scenario, SecurityState? security,
        IReadOnlyDictionary<string, RouteEndpoint> territories)
    {
        if (security is null || security.Defense.IsEmpty) return [];
        var countries = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var administrators = Administrators(scenario, security);
        var result = new List<MilitaryMarkerView>();
        foreach (var defense in security.Defense)
            if (defense.Composition != null)
                AddRegionalMarkers(result, scenario, defense, countries[defense.CountryId], territories, administrators);
        return result;
    }

    public static IReadOnlyList<MilitaryMarkerView> Markers(Scenario scenario, SecurityState? security,
        IReadOnlyDictionary<string, RouteEndpoint> territories, DateOnly date)
    {
        if (security is null || security.Defense.IsEmpty) return [];
        var countries = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var administrators = Administrators(scenario, security);
        var result = new List<MilitaryMarkerView>();
        var terminals = (scenario.CivilTransport?.Terminals ?? []).ToLookup(item => item.RegionId, StringComparer.Ordinal);
        var seaMap = scenario.Id == "world-2000" ? new NavalGeography(scenario.Security?.FormationNetwork) : null;
        bool Visible(MilitaryBranch branch, string region) =>
            branch != MilitaryBranch.Navy || seaMap == null || seaMap.Connected(region);
        foreach (var site in security.Stations?.Sites ?? [])
        {
            if (site.Status is "Closed" or "Civil use" || !territories.TryGetValue(site.Region, out var area)) continue;
            if (!Visible(site.Branch, site.Region)) continue;
            if (site.Branch == MilitaryBranch.Navy) area = CoastalPoint(scenario, area);
            var owner = countries[site.Country];
            result.Add(new(owner.Id, owner.Name, owner.Flag, area, site.Branch.ToString(), 0, false, true,
                site.Host, SiteName: site.Country + " · " + site.Status));
        }
        foreach (var defense in security.Defense)
        {
            var country = countries[defense.CountryId];
            if (defense.Composition is not { } composition) continue;
            var naval = composition.Presence.Where(p => p.Branch == MilitaryBranch.Navy && p.Personnel > 0 &&
                Visible(p.Branch, p.RegionId)).GroupBy(p => p.RegionId).ToArray();
            if (naval.Length > 0 && scenario.Security is { } rules)
            {
                // Only these two categories are displayed on naval markers.
                // Apportioning the full roster at every port also repeats the
                // regional breakdown of unrelated land and air units.
                var inventory = EquipmentRoster.DetailedAt(rules, country.Id, date, defense)
                    .Where(e => e.Category is EquipmentCategory.Submarines or EquipmentCategory.AircraftCarriers).ToArray();
                foreach (var location in naval)
                {
                    var anchor = territories.GetValueOrDefault(location.Key);
                    if (anchor == null && SeaRegionAt(scenario, location.Key) is { } sector)
                        anchor = new(sector.Id, sector.Name, sector.Longitude, sector.Latitude);
                    if (anchor == null) continue;
                    var local = EquipmentRoster.ForRegion(inventory, composition, location.Key)
                        .Concat(EquipmentRoster.PurchasesAt(defense, date, location.Key)).ToArray();
                    int? Count(EquipmentCategory category) => local.Any(e => e.Category == category && e.Count != null)
                        ? local.Where(e => e.Category == category).Sum(e => e.Count) : null;
                    result.Add(new(country.Id, country.Name, country.Flag, CoastalPoint(scenario, anchor), "Navy", location.Sum(p => p.Personnel),
                        National: true, ApproximateSite: false, Administrator: null, Submarines: Count(EquipmentCategory.Submarines),
                        AircraftCarriers: Count(EquipmentCategory.AircraftCarriers),
                        OffshoreEstimate: seaMap != null && !seaMap.IsWater(location.Key)));
                }
            }
            AddRegionalMarkers(result, scenario, defense, country, territories, administrators);
            result.AddRange(composition.Presence.Where(item => item.ApproximateSite && Visible(item.Branch, item.RegionId))
                .Select(item =>
                {
                    var territory = territories[item.RegionId];
                    if (item.Branch == MilitaryBranch.Navy) territory = CoastalPoint(scenario, territory);
                    var terminal = item.SharedTerminalId is { } shared ? terminals[item.RegionId].FirstOrDefault(site => site.Id == shared)
                        : item.Branch == MilitaryBranch.Navy ? terminals[item.RegionId].FirstOrDefault(site => site.Mode == "port") : null;
                    if (terminal is not null && (item.Branch != MilitaryBranch.Navy || seaMap == null))
                        territory = territory with { Longitude = terminal.Longitude, Latitude = terminal.Latitude };
                    return new MilitaryMarkerView(country.Id, country.Name, country.Flag, territory, item.Branch.ToString(),
                        0, false, true, administrators[item.RegionId], item.SharedTerminalId, item.SiteName);
                }));
        }
        return result;
    }

    public static IResult Army(string id, string countryId, string regionId, DateOnly? date, Worlds worlds,
        HttpContext http, Accounts accounts)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var runner = worlds.Find(id);
        var run = View(runner, date);
        if (runner is null || run?.World.Security is not { } security) return Results.NotFound();
        var scenario = runner.Scenario.At(run.World);
        var country = scenario.Countries.FirstOrDefault(item => item.Id == countryId);
        var regions = scenario.Countries.SelectMany(item => item.Regions).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var region = regions.GetValueOrDefault(regionId);
        var sea = region is null ? SeaRegionAt(scenario, regionId) : null;
        var force = security.Defense.FirstOrDefault(item => item.CountryId == countryId);
        if (country is null || (region is null && sea is null) || force?.Composition is not { } composition) return Results.NotFound();
        var units = ArmyFormations.RegionalPersonnel(force).Where(item => item.RegionId == regionId && item.Personnel > 0)
            .OrderBy(item => item.Branch).Select(item => new { item.Branch, item.Personnel }).ToArray();
        var inventory = scenario.Security is { } rules
            ? EquipmentRoster.DetailedAt(rules, countryId, run.World.Date, force) : [];
        var connected = scenario.Id != "world-2000" || new NavalGeography(scenario.Security?.FormationNetwork).Connected(regionId);
        var equipment = EquipmentRoster.ForRegion(inventory, composition, regionId)
            .Concat(EquipmentRoster.PurchasesAt(force, run.World.Date, regionId))
            .Where(item => connected || !EquipmentRoster.UsesFleetRegister(item.Category))
            .Select(item => new { item.Category, item.Count, item.Level, item.Model, item.Groups, item.Type, item.Purchased });
        var government = run.World.Countries.First(item => item.Id == countryId);
        var airDefense = (scenario.Security?.AirDefenses ?? [])
            .FirstOrDefault(item => item.CountryId == countryId && item.RegionId == regionId);
        var formations = ArmyFormations.For(composition);
        var parents = formations.Where(g => g.DetachmentOf != null).Select(g => g.DetachmentOf!).ToHashSet(StringComparer.Ordinal);
        var roster = formations.Where(item => item.RegionId == regionId && item.Mission?.Lift == null).Select(item => new
        {
            item.Id,
            item.RegionId,
            item.Branch,
            item.Personnel,
            item.Mobility,
            item.ServiceType,
            item.Fatigue,
            Resting = item.RestUntil > run.World.Date,
            EquipmentCrew = item.EquipmentPurchaseId is not null,
            Home = LocationName(item.Home),
            HomeRegionId = item.Home,
            Detachment = item.DetachmentOf is not null,
            HasDetachments = parents.Contains(item.Id),
            Mission = item.Mission is { } mission ? new { mission.BattleId, mission.Defending, Region = regions[mission.RegionId].Name } : null,
            Movement = item.Movement is { } move ? new
            {
                move.Purpose,
                move.DestinationRegionId,
                move.OrderId,
                Destination = LocationName(move.DestinationRegionId)
            } : null
        }).ToArray();
        return Results.Ok(new
        {
            run.World.Date,
            run.World.Revision,
            CountryId = country.Id,
            Country = country.Name,
            country.Flag,
            RegionId = regionId,
            Region = region?.Name ?? sea!.Name,
            SeaAreaKm2 = sea?.AreaKm2,
            Personnel = units.Sum(item => item.Personnel),
            NationalPersonnel = force.ActivePersonnel,
            Units = units,
            Commandable = date is null && scenario.Security?.FormationNetwork is not null &&
                run.Paused && runner.DirectOrders(run, accounts.Administrator(http.User), countryId).Army &&
                force.Governance?.CanAuthorize != false && government.Institutions?.HasState != false,
            Formations = roster,
            CarrierAirGroups = CarrierGroups(composition, LocationName, regionId),
            NationalEquipment = inventory.Concat(EquipmentRoster.PurchasesAt(force, run.World.Date)),
            Equipment = equipment,
            AirDefense = airDefense
        });

        string LocationName(string location) => regions.GetValueOrDefault(location)?.Name ?? SeaRegionAt(scenario, location)?.Name ?? location;
    }

    private static readonly ConditionalWeakTable<FormationNetwork, Dictionary<string, SeaRegion>> Seas = new();

    private static SeaRegion? SeaRegionAt(Scenario scenario, string id) =>
        scenario.Security?.FormationNetwork is { SeaRegions.Length: > 0 } map
            ? Seas.GetValue(map, static n => n.SeaRegions!.Value.DistinctBy(r => r.Id)
                .ToDictionary(r => r.Id, StringComparer.Ordinal)).GetValueOrDefault(id) : null;

    private static IEnumerable<object> CarrierGroups(MilitaryCompositionState? roster, Func<string, string> name, string? regionId = null)
    {
        if (roster?.CarrierAirGroups is not { Length: > 0 } groups) yield break;
        var formations = ArmyFormations.For(roster).ToDictionary(f => f.Id);
        foreach (var group in groups)
        {
            if (!formations.TryGetValue(group.FormationId, out var ship) || regionId != null && ship.RegionId != regionId) continue;
            yield return new
            {
                group.Ship,
                group.FormationId,
                ship.RegionId,
                Location = name(ship.RegionId),
                group.Fighters,
                Aboard = group.Fighters - (group.Flight?.Count ?? 0),
                Flight = group.Flight is { } flight ? new
                {
                    flight.Count,
                    flight.RegionId,
                    Area = name(flight.RegionId),
                    flight.Departed,
                    flight.Returning
                } : null,
                group.CompletedFlights,
                group.LastReturn
            };
        }
    }

    private static IEnumerable<object> NavalPositions(Scenario scenario, DefenseState? defense,
        IReadOnlyDictionary<string, string> regions)
    {
        if (defense?.Composition is not { } units) yield break;
        var sea = new NavalGeography(scenario.Security?.FormationNetwork);
        string Name(string id) => regions.GetValueOrDefault(id) ?? SeaRegionAt(scenario, id)?.Name ?? id;
        foreach (var group in ArmyFormations.For(units).Where(g => g.Branch == MilitaryBranch.Navy && g.Personnel > 0)
            .GroupBy(g => (g.Home, g.RegionId)).OrderBy(g => g.Key.Home, StringComparer.Ordinal)
            .ThenBy(g => g.Key.RegionId, StringComparer.Ordinal))
            yield return new
            {
                Home = Name(group.Key.Home),
                Location = Name(group.Key.RegionId),
                Personnel = group.Sum(g => g.Personnel),
                ShoreOnly = scenario.Id == "world-2000" && !sea.Connected(group.Key.RegionId)
            };
    }

    // The branch plan is an opening baseline. Keep it immutable, since the
    // register already reconciles deliveries and write-offs as of the view date.
    internal static int? AircraftCount(SecurityDefinition? rules, DefenseState? force, DateOnly date,
        IReadOnlyList<EquipmentInventoryEntry>? opening = null)
    {
        if (force == null || rules == null) return null;
        opening ??= EquipmentRoster.DetailedAt(rules, force.CountryId, date, force);
        var entries = opening.Concat(EquipmentRoster.PurchasesAt(force, date))
            .Where(item => item.Category == EquipmentCategory.Aircraft && item.Count.HasValue).ToArray();
        if (entries.Length == 0) return force.Composition?.Services.FirstOrDefault(b => b.Plan.Branch == MilitaryBranch.Air)?.Plan.Aircraft;
        return entries.Sum(item => item.Count!.Value);
    }

    public static IResult Profile(string id, string territory, DateOnly? date, Worlds worlds, HttpContext http,
        Accounts accounts, string? view = null, string? before = null)
    {
        var runner = worlds.Find(id);
        var run = View(runner, date);
        if (runner is null || run?.World.Security is not { } security) return Results.NotFound();
        var scenario = runner.Scenario.At(run.World);
        var country = scenario.Countries.FirstOrDefault(item => item.Id == territory || item.Regions.Any(region => region.Id == territory));
        if (country is null) return Results.NotFound();
        var national = territory == country.Id;
        if (view == "blocs") return national ? Results.Ok(RegionalAgreementViews.Map(scenario, run.World, country.Id)) : Results.NotFound();
        if (view == "comparison") return national ? Results.Ok(DiplomaticViews.Comparison(run)) : Results.NotFound();
        if (view == "perspective")
        {
            var observer = national ? run.World.Countries.FirstOrDefault(c => c.Id == territory) : null;
            return observer == null ? Results.NotFound() : Results.Ok(DiplomaticViews.Perspective(run, observer));
        }
        var regionIds = country.Regions.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        bool InScope(string regionId) => national ? regionIds.Contains(regionId) : regionId == territory;

        var names = scenario.Countries.ToDictionary(item => item.Id, item => item.Name, StringComparer.Ordinal);
        var scope = national ? regionIds : null;
        var history = security.StrategicHistory ?? [];
        IEnumerable<StrategicIncidentRecord> incidents = [];
        var hasOlder = false;
        if (view is "military" or "incidents")
        {
            var page = IncidentTimeline.Page(history, run.World.Date, territory, scope, before);
            incidents = page.Items;
            hasOlder = page.HasOlder;
        }
        else if (view is not ("relationships" or "diplomacy"))
        {
            // The public profile keeps its complete, chronological history.
            incidents = history.Where(r => r.Incident.On <= run.World.Date && IncidentTimeline.Concerns(r, territory, scope));
        }
        var incidentRegions = ScenarioIndex.For(runner.Scenario).Regions;
        var reports = incidents.Select(r => IncidentView(r, names, incidentRegions));
        if (view == "incidents")
            return Results.Ok(new
            {
                run.World.Date,
                run.World.Revision,
                CountryId = country.Id,
                StrategicHistory = reports,
                HasOlderIncidents = hasOlder
            });

        var rules = scenario.Security;
        var countryDisputes = security.Disputes.Where(dispute => dispute.SideA == country.Id || dispute.SideB == country.Id).ToArray();
        var readOpinion = OpinionReader(rules, security, country.Id, countryDisputes);
        var relationships = names.Where(partner => partner.Key != country.Id).Select(partner =>
        {
            var current = readOpinion(partner.Key);
            return new
            {
                CountryId = partner.Key,
                Country = partner.Value,
                TowardPartner = current.FromFirst,
                FromPartner = current.FromSecond
            };
        });
        if (view == "relationships")
            return Results.Ok(new { run.World.Date, run.World.Revision, CountryId = country.Id, Relationships = relationships });

        var regionNames = runner.Scenario.Countries.SelectMany(item => item.Regions)
            .ToDictionary(item => item.Id, item => item.Name, StringComparer.Ordinal);
        var disputeDefinitions = (rules?.Disputes ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var relations = countryDisputes.Select(dispute =>
        {
            var first = dispute.SideA == country.Id;
            var partner = first ? dispute.SideB : dispute.SideA;
            return new
            {
                dispute.Id,
                dispute.Name,
                Partner = dispute.DomesticOpposition?.Name ?? names[partner],
                TowardPartner = first ? dispute.AttitudeA : dispute.AttitudeB,
                FromPartner = first ? dispute.AttitudeB : dispute.AttitudeA,
                dispute.Decision,
                dispute.Surrender,
                Politics = dispute.Politics is { } politics ? new
                {
                    politics.Cause,
                    politics.Months,
                    politics.Pressure,
                    politics.RegionalStrain,
                    politics.LastBlock,
                    politics.Acute,
                    politics.Responses,
                    politics.Timeline,
                    politics.GoalA,
                    politics.GoalB,
                    Demand = politics.Demand is { } demand ? new
                    {
                        Issuer = names.GetValueOrDefault(demand.Issuer, demand.Issuer),
                        Target = names.GetValueOrDefault(demand.Target, demand.Target),
                        demand.Request,
                        demand.Status,
                        demand.Deadline
                    } : null,
                    Backing = politics.Backing is { } aid && dispute.PeaceOn == null ? new
                    {
                        Sponsor = names.GetValueOrDefault(aid.Sponsor, aid.Sponsor),
                        Recipient = names.GetValueOrDefault(aid.Recipient, aid.Recipient),
                        aid.Months
                    } : null
                } : null,
                Initiator = dispute.Initiator == null ? null : names.GetValueOrDefault(dispute.Initiator),
                Signatories = dispute.Initiator == null ? [] : (dispute.Partners ?? [])
                    .Where(p => p.JointDeclaration && p.On <= run.World.Date).Select(p => p.CountryId).Prepend(dispute.Initiator).ToArray(),
                Councils = dispute.Councils?.Where(c => c.On <= run.World.Date),
                Objective = first ? dispute.Politics?.GoalA ?? dispute.ObjectiveA : dispute.Politics?.GoalB ?? dispute.ObjectiveB,
                CounterpartObjective = first ? dispute.Politics?.GoalB ?? dispute.ObjectiveB : dispute.Politics?.GoalA ?? dispute.ObjectiveA,
                dispute.WarSince,
                dispute.WarStartKnown,
                UnderwayAtOpening = ConflictHistory.UnderwayAtOpening(dispute.WarSince, scenario.Start, disputeDefinitions.GetValueOrDefault(dispute.Id)),
                FirstContact = dispute.Chronicle?.FirstContact,
                OpeningActions = dispute.Chronicle?.OpeningActions,
                NoFront = dispute.WarSince != null && dispute.Battles.IsEmpty,
                Phase = dispute.Chronicle?.Phase,
                QuietDays = dispute.Chronicle?.QuietDays ?? 0,
                Rounds = dispute.Chronicle?.Rounds ?? 0,
                SeaContactDays = dispute.Chronicle?.SeaContactDays ?? 0,
                Campaign = dispute.Campaign is { } campaign ? new
                {
                    campaign.Id,
                    campaign.Initiators,
                    campaign.Allies,
                    campaign.MaritimeDays,
                    campaign.AirDays,
                    campaign.LandingDays,
                    campaign.Operation,
                    Destination = (campaign.Destination ?? campaign.Theatre?.Coast) is { } dest ? regionNames.GetValueOrDefault(dest) : null,
                    StagingCountry = campaign.StagingCountry is { } host ? names.GetValueOrDefault(host) : null,
                    ContactDays = dispute.Chronicle?.Days ?? 0
                } : null,
                WarId = dispute.ActiveWarId ?? dispute.Id,
                dispute.PeaceOn,
                Escalation = (dispute.Escalation ?? []).Reverse().Select(item => new
                {
                    item.On,
                    TowardPartner = first ? item.ViewedByA : item.ViewedByB,
                    FromPartner = first ? item.ViewedByB : item.ViewedByA
                }),
                dispute.LastConsultation,
                Modeled = disputeDefinitions.GetValueOrDefault(dispute.Id)?.Modeled == true,
                OpeningSource = disputeDefinitions.GetValueOrDefault(dispute.Id)?.OpeningSource,
                Battles = Battles(dispute).Where(item => national || item.Battle.RegionId == territory).Select(item => new
                {
                    item.Battle.Id,
                    item.Battle.RegionId,
                    Region = regionNames[item.Battle.RegionId],
                    item.Battle.Status,
                    item.Battle.ActiveDays,
                    item.Battle.PauseReason,
                    item.Battle.CeasefireUntil,
                    item.Battle.OpenedOn,
                    item.WarId
                })
            };
        });
        var currency = run.World.Currencies.Single(item => item.Id == country.CurrencyId);
        var countryState = run.World.Countries.Single(item => item.Id == country.Id);
        var output = run.World.Regions.Where(region => regionIds.Contains(region.Id)).Sum(region => region.NominalOutput);
        if (security.Administration is { IsEmpty: false } administration)
        {
            var entries = run.World.Regions.ToDictionary(item => item.Id, StringComparer.Ordinal);
            var quotes = run.World.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
            var rates = scenario.Countries.ToDictionary(item => item.Id, item => quotes[item.CurrencyId], StringComparer.Ordinal);
            foreach (var item in administration.Where(item => item.AccountingAuthority != item.RecognizedTerritory))
            {
                if (item.RecognizedTerritory == country.Id) output -= entries[item.RegionId].NominalOutput;
                if (item.AccountingAuthority == country.Id)
                    output += entries[item.RegionId].NominalOutput * currency.UnitsPerDollar / rates[item.RecognizedTerritory];
            }
        }
        var defense = security.Defense.FirstOrDefault(row => row.CountryId == country.Id);
        // Keep individual production cohorts in the save. Only send confirmed national balances.
        var missiles = national && defense?.Conventional is { } reserve ? new
        {
            reserve.Since,
            Stocks = reserve.Stocks.Select(m => new
            {
                m.Kind,
                m.Quantity,
                m.Grade,
                m.Opening,
                m.Made,
                m.Licensed,
                m.Exported,
                m.Imported,
                m.Used,
                m.Expired,
                m.Shortfall,
                m.NetTransfers,
                m.LostInTransit,
                Order = m.Order == null ? null : new { m.Order.Mode, m.Order.Supplier, m.Order.Plant, m.Order.Remaining, m.Order.Held },
                m.Incoming
            })
        } : null;
        if (defense?.Conventional != null) defense = defense with { Conventional = null };
        // The map exposes progress as observed today. Keep internal travel
        // schedules out of the profile while counting their reserved stock.
        var ammunition = national ? WorldSim.Simulation.AmmunitionBalance.Read(rules, defense, run.World.Date,
            scenario.GlobalCalibration) : null;
        if (defense?.DeploymentSupply is { Transfers: not null } supply)
            defense = defense with { DeploymentSupply = supply with { Transfers = null } };
        if (defense is { PendingBudget: not null } or { BudgetAuthority: not null })
            defense = defense with
            {
                PendingBudget = PublicAuthorization(defense.PendingBudget),
                BudgetAuthority = PublicAuthorization(defense.BudgetAuthority)
            };
        if (defense?.Governance is { Approver: DefenseApprover.Executive } mandate)
        {
            var government = run.World.Countries.First(c => c.Id == country.Id);
            defense = defense with { Governance = mandate with { Officeholder = PoliticalViews.OfficeParty(government, country) } };
        }
        var openingEquipment = rules is not null ? EquipmentRoster.DetailedAt(rules, country.Id, run.World.Date, defense) : [];
        var inventory = (rules?.NavalInventories ?? []).Where(item => item.CountryId == country.Id && item.EffectiveOn <= run.World.Date)
            .OrderBy(item => item.EffectiveOn).ToArray();
        if (runner.Scenario.GlobalCalibration && inventory.Length == 0 && defense is not null)
        {
            int Units(EquipmentCategory category) => openingEquipment.Where(item => item.Category == category).Sum(item => item.Count ?? 0);
            var carriers = Units(EquipmentCategory.AircraftCarriers);
            inventory = [new(country.Id, runner.Scenario.Start, Units(EquipmentCategory.SurfaceShips) + carriers,
                Units(EquipmentCategory.Submarines), EvidenceStatus.Estimated, "Scenario estimate", AircraftCarriers: carriers)];
        }
        var transportActions = (security.Transport?.Actions ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var terminals = ScenarioIndex.For(runner.Scenario).Terminals;
        http.Response.Headers.CacheControl = "private, no-store";
        var directOrders = date is null ? runner.DirectOrders(run, accounts.Administrator(http.User), country.Id) : default;
        var canNegotiate = directOrders.Peace;
        return Results.Ok(new
        {
            run.World.Date,
            run.World.Revision,
            DirectOrders = directOrders,
            CountryId = country.Id,
            country.CurrencyId,
            currency.UnitsPerDollar,
            Office = national && view == "diplomacy" ? DiplomaticViews.Office(run.World, country.Id) : null,
            Overseas = view == "diplomacy" || (view == "military" && !national) ? [] :
                Expeditions(defense?.Composition?.Formations ?? [], security.Disputes, country.Id, view == "military", terminals),
            Intelligence = run.World.PlayerStates?.Protected(country.Id) != true &&
                security.Intelligence?.FirstOrDefault(s => s.CountryId == country.Id) is { } service
                ? new
                {
                    service.Quality,
                    service.ReviewedOn,
                    Crises = (security.OpinionCrises ?? []).Where(c => c.Since <= run.World.Date &&
                        (c.Country == country.Id || c.Partner == country.Id)).Select(c => new
                        {
                            c.Since,
                            Country = names.GetValueOrDefault(c.Country, c.Country),
                            Partner = names.GetValueOrDefault(c.Partner, c.Partner)
                        }),
                    Reports = service.Reports.Where(r => r.On <= run.World.Date)
                        .OrderByDescending(r => r.Concerned == country.Id)
                        .Select(r => new
                        {
                            r.Subject,
                            r.Concerned,
                            r.Kind,
                            r.FirstOn,
                            r.On,
                            r.Confidence,
                            r.Source,
                            r.Treaty,
                            r.PreparedOn,
                            r.ConfirmedOn,
                            r.ActivityMonth,
                            SubjectName = names.GetValueOrDefault(r.Subject, r.Subject),
                            ConcernedName = names.GetValueOrDefault(r.Concerned, r.Concerned),
                            SourceName = names.GetValueOrDefault(r.Source, r.Source)
                        })
                } : null,
            DefensePacts = (security.DefensePacts ?? []).Where(p => p.Since <= run.World.Date &&
                (p.Party(country.Id) || p.Changes.Any(c => c.CountryId == country.Id && c.On <= run.World.Date) ||
                    p.Review?.Applications.Any(a => a.Applicant == country.Id && a.Reviewed <= run.World.Date) == true))
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Since,
                    p.Credibility,
                    p.DissolvedOn,
                    Member = p.Party(country.Id),
                    Review = RegionalAgreementViews.Pact(p, country.Id, run.World.Date),
                    Members = p.Members.Select(id => names.GetValueOrDefault(id, id)),
                    Changes = p.Changes.Where(c => c.On <= run.World.Date).Reverse(),
                    Sessions = security.Disputes.Where(d => d.PeaceOn == null)
                        .SelectMany(d => (d.Councils ?? []).Where(c => c.Treaty == p.Name && c.On <= run.World.Date)
                            .Select(c => new { d.Id, d.Initiator, c.Treaty, c.On, c.Defender, c.Activated, c.Decisions }))
                }),
            CivilConflicts = (security.CivilConflicts ?? []).Where(c => c.AsOf <= run.World.Date &&
                (national ? c.CountryId == country.Id || c.Sponsor == country.Id : c.Regions.Any(r => r.RegionId == territory)))
                .Select(c => new
                {
                    c.WarId,
                    Country = names.GetValueOrDefault(c.CountryId, c.CountryId),
                    c.Since,
                    c.AsOf,
                    c.Phase,
                    c.Recognition,
                    c.Viability,
                    c.Opposition,
                    c.Objective,
                    c.TransferOn,
                    c.RestorationOn,
                    c.ResolvedOn,
                    Regions = c.Regions.Where(r => national || r.RegionId == territory)
                        .OrderByDescending(r => r.Opposition).Select(r => new
                        {
                            r.RegionId,
                            Region = regionNames.GetValueOrDefault(r.RegionId, r.RegionId),
                            r.Government,
                            r.Opposition,
                            r.Foreign,
                            r.Support,
                            r.Administration,
                            r.Infrastructure,
                            r.Safety,
                            r.Intensity
                        })
                }),
            NuclearAffairs = security.NuclearAffairs is { } affairs && affairs.Countries.TryGetValue(country.Id, out var position)
                ? new
                {
                    Position = position with { Doctrine = null },
                    Doctrine = position.Doctrine is { } policy && policy.Since <= run.World.Date &&
                        !(policy.Inventory?.AsOf > run.World.Date) ? new
                        {
                            policy.Posture,
                            policy.Since,
                            policy.Credibility,
                            policy.Reserve,
                            policy.Available,
                            policy.Sealed,
                            policy.InTransit,
                            policy.Lost,
                            policy.Retired,
                            Inventory = policy.Inventory is { } warheads ? new
                            {
                                warheads.Opening,
                                warheads.Produced,
                                warheads.Used,
                                warheads.Migrated,
                                warheads.LegacyLost,
                                warheads.LegacyUsed,
                                Transfers = (warheads.Transfers ?? []).Where(t => t.Updated <= run.World.Date)
                                    .Select(t => new
                                    {
                                        t.EventId,
                                        t.Departed,
                                        t.Origin,
                                        t.Destination,
                                        t.Count,
                                        t.Updated,
                                        t.Paused,
                                        t.Supervised,
                                        Withdrawal = t.WithdrawalFrom != null,
                                        t.Diverted,
                                        t.Returning
                                    }),
                                Stores = warheads.Stores.Where(s => s.Available + s.Sealed + s.Destroyed > 0)
                                .Select(s => new
                                {
                                    s.RegionId,
                                    Region = incidentRegions.GetValueOrDefault(s.RegionId)?.Name,
                                    s.Available,
                                    s.Sealed,
                                    s.Destroyed,
                                    s.LastHit,
                                    s.LastDestroyed,
                                    s.LastSealed,
                                    s.SecuredOn,
                                    s.Blocked,
                                    Custody = s.Custody?.ReviewedOn <= run.World.Date ? s.Custody : null
                                })
                            } : null,
                            policy.InspectionMonths,
                            policy.PledgeOn,
                            policy.BreachOn,
                            policy.ReviewStarted,
                            policy.RegimeChangedOn,
                            policy.Statement,
                            Alert = defense?.Sustainment?.Alert ?? 0
                        } : null,
                    Councils = (affairs.Councils ?? []).Where(c => c.Country == country.Id && c.Since <= run.World.Date)
                        .Select(c => new
                        {
                            c.EventId,
                            c.Since,
                            c.Level,
                            c.Decided,
                            c.Reason,
                            Partner = names.GetValueOrDefault(c.Opponent, c.Opponent)
                        }),
                    Decisions = (affairs.Minutes ?? []).Where(m => m.Country == country.Id && m.On <= run.World.Date)
                        .Reverse().Take(24).Select(m => new
                        {
                            m.EventId,
                            m.On,
                            m.Decision,
                            m.Reason,
                            m.RegionId,
                            m.Destroyed,
                            m.Sealed,
                            Partner = m.Partner == null ? null : names.GetValueOrDefault(m.Partner, m.Partner)
                        }),
                    affairs.SettledMonth,
                    affairs.MarketShock,
                    affairs.ClimateStress,
                    affairs.HarvestLoss,
                    Reports = (affairs.Reports ?? []).Where(r => r.On <= run.World.Date && r.Concerns(country.Id))
                        .OrderByDescending(r => r.On).Select(r => new
                        {
                            r.EventId,
                            r.On,
                            r.DiplomaticAlert,
                            r.Action,
                            Region = r.Action?.RegionId is { } area ? regionNames.GetValueOrDefault(area, area) : null,
                            Actor = r.Action is { } completed ? names.GetValueOrDefault(completed.Actor, completed.Actor) : null,
                            UsedBy = r.UsedBy is { } actor ? names.GetValueOrDefault(actor) ?? actor : null,
                            Partner = names.GetValueOrDefault(r.CountryA == country.Id ? r.CountryB : r.CountryA),
                            CarePressure = r.CarePressure(run.World.Date)
                        }),
                    Crises = affairs.Crises.Where(crisis => crisis.OpenedOn <= run.World.Date && security.Disputes.Any(dispute => dispute.Id == crisis.DisputeId &&
                        (dispute.SideA == country.Id || dispute.SideB == country.Id)))
                        .Select(crisis => new
                        {
                            Name = security.Disputes.First(row => row.Id == crisis.DisputeId).Name,
                            crisis.Response,
                            crisis.OpenedOn,
                            crisis.ResolvedOn,
                            crisis.EventId
                        }),
                    RestrictionUntil = affairs.SafetyRestrictions?.FirstOrDefault(r => r.Country == country.Id && r.Since <= run.World.Date && r.Until > run.World.Date)?.Until,
                    Emergencies = affairs.Emergencies.Where(item => item.CountryId == country.Id && item.On <= run.World.Date)
                        .Select(item => new
                        {
                            Region = regionNames.GetValueOrDefault(item.RegionId, item.RegionId),
                            item.RegionId,
                            item.Aftermath,
                            item.Plant,
                            item.On,
                            item.Burden,
                            item.CauseId,
                            item.LastMonthReliefTreatments,
                            Displaced = security.Displacement?.FirstOrDefault(row => row.OriginRegionId == item.RegionId)?.Away ?? 0,
                            AwaitingCare = security.CivilianCasualties?.FirstOrDefault(row => row.RegionId == item.RegionId)?.AwaitingCare ?? 0
                        })
                } : null,
            Ammunition = ammunition,
            ConventionalMissiles = missiles,
            Defense = defense?.Composition is { } units ? defense with
            {
                Composition = units with
                {
                    Formations = null,
                    CarrierAirGroups = null,
                    Presence = ArmyFormations.RegionalPersonnel(defense),
                    UnassignedPersonnel = units.UnassignedPersonnel - (defense.RegionalStaff ?? []).Sum(p => p.Personnel)
                }
            } : defense,
            Peers = security.Defense.Where(f => f.CountryId != country.Id).Select(f => new
            {
                f.CountryId,
                Name = names[f.CountryId],
                f.ActivePersonnel,
                f.Reserves,
                f.Readiness,
                SpendingShare = f.Service?.SpendingShare,
                Weariness = f.Service?.Weariness
            }).OrderBy(f => f.Name, StringComparer.Ordinal),
            DeploymentRegions = (defense?.DeploymentSupply?.Regions ?? []).Select(item => new
            {
                Region = regionNames[item.RegionId],
                item.Personnel,
                item.Coverage,
                item.WithdrawUntil
            }),
            TransportRestrictions = (runner.Scenario.Security?.TransportRestrictions ?? [])
                .Where(rule => transportActions.ContainsKey(rule.Id) && terminals.TryGetValue(rule.TerminalId, out var terminal) &&
                    (terminal.RegionId == territory || territory == country.Id &&
                        (regionIds.Contains(terminal.RegionId) || rule.IssuerCountryId == country.Id)))
                .Select(rule => new
                {
                    rule.Id,
                    Terminal = terminals[rule.TerminalId].Name,
                    Issuer = rule.IssuerCountryId is { } issuer ? names[issuer] : null,
                    rule.LostShare,
                    Until = rule.ScenarioTemplate ? (DateOnly?)null : rule.Until,
                    transportActions[rule.Id].Active,
                    transportActions[rule.Id].ChangedOn
                }),
            AircraftCount = AircraftCount(rules, defense, run.World.Date, openingEquipment),
            Equipment = openingEquipment.Concat(EquipmentRoster.PurchasesAt(defense, run.World.Date)),
            NavalInventory = inventory,
            FleetReadiness = rules == null || defense == null ? null :
                WorldSim.Simulation.FleetReadiness.At(rules, defense, run.World.Date),
            NavalPositions = NavalPositions(scenario, defense, regionNames),
            CarrierAirGroups = CarrierGroups(defense?.Composition,
                id => regionNames.GetValueOrDefault(id) ?? SeaRegionAt(scenario, id)?.Name ?? id),
            SpendingShare = output > 0 ? defense?.LastMonthlySpending / output : null,
            CivilianControl = countryState.Institutions?.Practice.Axes.CivilianControl,
            countryState.CrisisInvestmentRisk,
            Presence = security.Defense.SelectMany(row => (ArmyFormations.RegionalPersonnel(row))
                .Where(item => item.Personnel > 0 || item.ApproximateSite)
                .Where(item => item.RegionId == territory || territory == country.Id && row.CountryId == country.Id)
                .Select(item => new
                {
                    row.CountryId,
                    Owner = names[row.CountryId],
                    item.RegionId,
                    Region = regionNames.GetValueOrDefault(item.RegionId) ?? SeaRegionAt(runner.Scenario, item.RegionId)?.Name ?? item.RegionId,
                    item.Branch,
                    item.Personnel,
                    item.ApproximateSite,
                    item.SiteName,
                    item.SharedTerminalId
                })),
            Guarantees = (runner.Scenario.Security?.Guarantees ?? []).Where(item => item.Since <= run.World.Date &&
                (item.Provider == country.Id || item.Recipient == country.Id)).Select(item => new
                {
                    item.Title,
                    Provider = names[item.Provider],
                    Recipient = names[item.Recipient],
                    item.Since,
                    item.Until,
                    item.Credibility,
                    item.Source,
                    Active = item.Until is null || item.Until > run.World.Date
                }),
            Proposals = Proposals(runner.Scenario, run.World.Date, country.Id, security, names),
            Memberships = (security.Memberships ?? []).Where(item => item.CountryId == country.Id).Reverse()
                .Select(item => new
                {
                    Record = item,
                    Organization = (runner.Scenario.Security?.VotingBodies ?? [])
                    .FirstOrDefault(body => body.Id == item.BodyId)?.Name ??
                        runner.Scenario.History?.Organizations.FirstOrDefault(body => body.Id == item.BodyId)?.Name ?? item.BodyId
                }),
            Trade = TradeCases(scenario, run.World, security, country.Id, names, directOrders.Trade),
            Agreements = national && view == "diplomacy" ? RegionalAgreementViews.For(scenario, run.World, country.Id) : null,
            Network = national ? ConflictViews.Network(run.World, country.Id, canNegotiate, regionNames) : null,
            Ceasefires = territory == country.Id ? Ceasefires(run.World, security, country.Id, names, regionNames, canNegotiate) : [],
            FoodAid = FoodAid(runner.Scenario, run.World.Date, country.Id, security, names),
            Sanctions = Sanctions(scenario, country.Id, security, names),
            Administration = (security.Administration ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                (item.RecognizedTerritory == country.Id || item.Administrator == country.Id || item.AccountingAuthority == country.Id))
                .Select(item => new
                {
                    item.RegionId,
                    Region = regionNames[item.RegionId],
                    RecognizedTerritory = names[item.RecognizedTerritory],
                    Administrator = names[item.Administrator],
                    AccountingAuthority = names[item.AccountingAuthority],
                    item.EffectiveOn,
                    item.Basis,
                    Sovereign = names[item.Sovereign ?? item.RecognizedTerritory]
                }),
            ContestedControl = (security.ContestedControl ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                (country.Regions.Any(region => region.Id == item.RegionId) || item.Claimants.Contains(country.Id))).Select(item => new
                {
                    item.RegionId,
                    Region = regionNames[item.RegionId],
                    item.Since,
                    Claimants = item.Claimants.Select(id => names[id])
                }),
            Occupations = (security.Occupations ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                (item.Sovereign == country.Id || item.Controller == country.Id)).Select(item => new
                {
                    item.RegionId,
                    Region = regionNames[item.RegionId],
                    Sovereign = names[item.Sovereign],
                    Controller = names[item.Controller],
                    item.BattleId,
                    item.Since,
                    item.CessionOn,
                    item.WithdrawalOn,
                    item.Resistance,
                    item.Disrupted,
                    Negotiable = canNegotiate && item.CanNegotiate(security) &&
                        (item.Sovereign == country.Id || item.Controller == country.Id) &&
                        !run.World.Countries.Any(party => (party.Id == item.Sovereign || party.Id == item.Controller) &&
                            party.Institutions is { HasState: false })
                }),
            MediationChannels = (runner.Scenario.Security?.MediationChannels ?? []).Where(item => item.From <= run.World.Date)
                .Join(security.Disputes.Where(item => item.SideA == country.Id || item.SideB == country.Id),
                    item => item.DisputeId, dispute => dispute.Id, (channel, dispute) => new
                    {
                        Channel = channel,
                        Dispute = dispute.Name,
                        Active = dispute.PeaceOn is null && channel.IsAvailable(run.World.Date)
                    }),
            TerritorialOffers = (security.TerritorialOffers ?? []).Reverse()
                .Where(item => (territory == country.Id || item.RegionId == territory) &&
                    (item.Proposer == country.Id || item.Recipient == country.Id))
                .Select(item => new
                {
                    Offer = item,
                    Region = regionNames[item.RegionId],
                    Proposer = names[item.Proposer],
                    Recipient = names[item.Recipient],
                    Status = item.Accepted is false ? "Declined" : item.SettledOn is not null
                        ? item.Accepted is true ? "Included in peace agreement" : "Closed at peace"
                        : item.Accepted is true ? "Accepted" : "Awaiting response"
                }),
            AirDefenses = (runner.Scenario.Security?.AirDefenses ?? [])
                .Where(item => item.RegionId == territory || territory == country.Id && item.CountryId == country.Id)
                .Select(item => new
                {
                    Region = regionNames[item.RegionId],
                    item.Systems,
                    item.Level,
                    item.MissileDefenseSystems,
                    item.MissileDefenseLevel
                }),
            NuclearReserves = (runner.Scenario.Security?.NuclearReserves ?? [])
                .Where(item => item.RegionId == territory || territory == country.Id && item.CountryId == country.Id)
                .Select(item => new
                {
                    item.RegionId,
                    Region = regionNames[item.RegionId],
                    Available = AvailableReserve(item, security)
                }),
            CivilBulletins = (security.CivilBulletins ?? []).Where(b => b.Report.On <= run.World.Date &&
                b.CountryId == country.Id && (territory == country.Id || b.RegionId == null || b.RegionId == territory))
                .OrderByDescending(b => b.Report.On).Select(b => new
                {
                    b.Report.EventId,
                    b.Report.On,
                    b.Report.Source,
                    Region = b.RegionId == null ? null : regionNames.GetValueOrDefault(b.RegionId)
                }),
            StrategicHistory = reports,
            HasOlderIncidents = hasOlder,
            CivilianImpacts = (security.CivilianImpacts ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                regionIds.Contains(item.RegionId)),
            Displacement = DisplacementFor(security, territory, territory == country.Id ? regionIds : null),
            CivilianCasualties = (security.CivilianCasualties ?? []).Where(item => item.RegionId == territory ||
                territory == country.Id && regionIds.Contains(item.RegionId)),
            ServiceLosses = territory == country.Id
                ? (security.ServiceLosses ?? []).Where(item => item.CountryId == country.Id) : [],
            PopulationBalance = PopulationBalance(scenario, run.World, territory, country),
            VitalBalances = (security.VitalBalances ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                regionIds.Contains(item.RegionId)).Select(item => new { Region = regionNames[item.RegionId], Record = item }),
            Stations = security.Stations?.Sites.Where(s => territory == country.Id ? s.Country == country.Id || s.Host == country.Id : s.Region == territory),
            StationAgreements = security.Stations?.Agreements.Where(s => national
                ? s.Host == country.Id || s.Guest == country.Id : s.Region == territory),
            Postings = security.Stations?.Postings.Where(p => territory == country.Id ? p.Formation.StartsWith(country.Id + "/", StringComparison.Ordinal) : p.Region == territory),
            Burden = national ? defense?.Burden : null,
            FledAbroad = (run.World.Migration?.Refugees ?? []).Where(g => InScope(g.Origin)).Sum(g => (long)g.Away),
            Sheltered = (run.World.Migration?.Refugees ?? []).Where(g => InScope(g.Shelter)).Sum(g => (long)g.Away),
            Episodes = security.Disputes.Where(d => d.WarSince != null || d.Politics?.Pressure > 0).SelectMany(d =>
                (d.EarlierWars ?? []).Select(p => new
                {
                    p.Id,
                    d.Name,
                    d.SideA,
                    d.SideB,
                    Domestic = d.DomesticOpposition != null,
                    Start = p.StartKnown ? (DateOnly?)p.BeganOn : null,
                    UnderwayAtOpening = ConflictHistory.UnderwayAtOpening(p.BeganOn, scenario.Start, disputeDefinitions.GetValueOrDefault(d.Id)),
                    End = (DateOnly?)p.EndedOn,
                    p.Initiator,
                    Partners = Partners(p.Partners, p.Councils),
                    Refusals = Refusals(p.Refusals),
                    Assistance = Assistance(p.Councils),
                    Participants = Participants(p.Chronicle, p.Campaign, p.Battles, Partners(p.Partners, p.Councils)),
                    OnNationalTerritory = p.Battles.Any(b => regionIds.Contains(b.RegionId)),
                    p.Chronicle,
                    p.Terms,
                    Fronts = p.Battles.Select(b => new { b.Id, b.RegionId, b.Status, b.ActiveDays, b.Outcome, b.PauseReason, b.LocalParties, b.OpenedOn, b.ClosedOn })
                })
                .Append(new
                {
                    Id = d.ActiveWarId ?? d.Id,
                    d.Name,
                    d.SideA,
                    d.SideB,
                    Domestic = d.DomesticOpposition != null,
                    Start = d.WarStartKnown ? d.WarSince : null,
                    UnderwayAtOpening = ConflictHistory.UnderwayAtOpening(d.WarSince, scenario.Start, disputeDefinitions.GetValueOrDefault(d.Id)),
                    End = d.PeaceOn,
                    d.Initiator,
                    Partners = Partners(d.Partners, d.Councils),
                    Refusals = Refusals(d.Refusals),
                    Assistance = Assistance(d.Councils),
                    Participants = Participants(d.Chronicle, d.Campaign, d.Battles, Partners(d.Partners, d.Councils)),
                    OnNationalTerritory = d.Battles.Any(b => regionIds.Contains(b.RegionId)),
                    d.Chronicle,
                    d.Terms,
                    Fronts = d.Battles.Select(b => new { b.Id, b.RegionId, b.Status, b.ActiveDays, b.Outcome, b.PauseReason, b.LocalParties, b.OpenedOn, b.ClosedOn })
                })),
            BasingPermits = (runner.Scenario.Security?.BasingPermits ?? []).Where(item => item.From <= run.World.Date &&
                (item.RegionId == territory || territory == country.Id && (item.CountryId == country.Id || regionIds.Contains(item.RegionId))))
                .Select(item => new
                {
                    Country = names[item.CountryId],
                    Region = regionNames[item.RegionId],
                    item.From,
                    item.Until,
                    item.Basis,
                    Active = item.Until > run.World.Date
                }),
            ReconstructionGrants = (rules?.ReconstructionGrants ?? []).Concat(security.RepairAwards ?? []).Where(item => item.AuthorizedOn <= run.World.Date &&
                (item.RegionId == territory || territory == country.Id && (regionIds.Contains(item.RegionId) ||
                    security.Administration?.Any(row => row.RegionId == item.RegionId && row.AccountingAuthority == country.Id) == true)))
                .Select(item => new
                {
                    item.Id,
                    Region = regionNames[item.RegionId],
                    item.AuthorizedOn,
                    item.PledgedMillionsUsd,
                    item.Source,
                    Record = (security.ReconstructionGrants ?? []).FirstOrDefault(row => row.Id == item.Id)
                }),
            PeriodEvidence = (runner.Scenario.Security?.PeriodEvidence ?? []).Where(item => item.CountryId == country.Id &&
                territory == country.Id && item.On <= run.World.Date).OrderByDescending(item => item.On),
            CoalitionInvolvement = security.Disputes.SelectMany(dispute =>
                Battles(dispute).Where(item => national || item.Battle.RegionId == territory)
                    .SelectMany(item => (item.Battle.Coalition ?? []).Where(member => member.CountryId == country.Id)
                    .Select(member => new
                    {
                        BattleId = item.Battle.Id,
                        War = dispute.Name,
                        item.Battle.RegionId,
                        Region = regionNames[item.Battle.RegionId],
                        item.Battle.Status,
                        Ally = names[member.Side == ConflictSide.A ? dispute.SideA : dispute.SideB],
                        member.JoinedOn,
                        member.LeftOn,
                        member.Reason
                    }))),
            Geopolitics = national && security.Geopolitics is { } geo &&
                geo.Policies.FirstOrDefault(p => p.Country == country.Id) is { } posture ? new
                {
                    International = run.World.International is { } review && review.Date <= run.World.Date ? new
                    {
                        review.Date,
                        Frozen = countryState.EconomyReport?.External.FrozenUsd,
                        Liquid = countryState.EconomyReport?.External.LiquidUsd,
                        Payments = countryState.Exposure?.PaymentBlock,
                        Restrictions = countryState.Exposure?.Restrictions,
                        Components = countryState.Exposure?.TechnologyGap,
                        ChipShare = review.Chips?.FirstOrDefault(p => p.Country == country.Id)?.Share,
                        Channels = review.Channels.Where(c => c.A == country.Id || c.B == country.Id).Select(c => new
                        {
                            Partner = names.GetValueOrDefault(c.A == country.Id ? c.B : c.A),
                            Status = c.Stage switch
                            {
                                "severed" => "Embassy closed",
                                "recalled" => "Ambassador recalled",
                                "talks" => "Normalisation talks",
                                _ => "Diplomatic ties restored"
                            }
                        }),
                        Missions = review.Missions.Where(m => m.Host == country.Id || m.Contributor == country.Id).Select(m => new
                        {
                            Host = names.GetValueOrDefault(m.Host),
                            Contributor = names.GetValueOrDefault(m.Contributor),
                            Kind = m.Kind switch { "peace" => "UN peace mission", "escort" => "Maritime escort", _ => "Counterterrorism coalition" },
                            m.Personnel,
                            m.CostUsd
                        }),
                        Factions = review.Factions.Where(f => f.Host == country.Id && f.Control >= .1).Select(f => new
                        {
                            Region = regionNames.GetValueOrDefault(f.Region),
                            f.Control,
                            f.Proclaimed,
                            Recognition = f.RecognizedBy == null ? null : names.GetValueOrDefault(f.RecognizedBy)
                        }),
                        Union = review.Areas.Where(a => a.Members.Contains(country.Id)).Select(a => new
                        {
                            Members = a.Members.Select(id => names.GetValueOrDefault(id, id)),
                            a.SettlementShare
                        }).FirstOrDefault(),
                        Rivers = review.Rivers.Where(r => r.Upstream == country.Id || r.Downstream == country.Id).Select(r => new
                        {
                            Partner = names.GetValueOrDefault(r.Upstream == country.Id ? r.Downstream : r.Upstream),
                            r.Treaty,
                            r.Shortfall
                        })
                    } : null,
                    geo.ReviewedOn,
                    posture.MajorPower,
                    posture.Revisionism,
                    posture.Orientation,
                    posture.Influence,
                    Partner = posture.Partner is { } partner ? names.GetValueOrDefault(partner) : null,
                    Partners = geo.Policies.Where(p => p.Partner == country.Id).OrderByDescending(p => p.Influence)
                    .Select(p => names.GetValueOrDefault(p.Country, p.Country)),
                    Areas = geo.Areas.Where(a => a.First == country.Id || a.Second == country.Id)
                    .OrderByDescending(a => a.Tension).Select(a => new
                    {
                        a.Name,
                        a.Kind,
                        a.Share,
                        a.Tension,
                        Control = a.First == country.Id ? a.FirstControl : 100 - a.FirstControl,
                        Partner = names.GetValueOrDefault(a.First == country.Id ? a.Second : a.First)
                    }),
                    Incidents = geo.Incidents.Where(i => i.First == country.Id || i.Second == country.Id)
                    .OrderByDescending(i => i.On).Select(i => new
                    {
                        i.On,
                        i.Cause,
                        i.Organization,
                        Region = regionNames.GetValueOrDefault(i.Region),
                        Partner = names.GetValueOrDefault(i.First == country.Id ? i.Second : i.First)
                    }),
                    Groups = geo.Organizations.Where(g => g.Host == country.Id || g.Rival == country.Id)
                    .Select(g => new
                    {
                        g.Name,
                        Region = regionNames.GetValueOrDefault(g.Region),
                        g.Strength,
                        g.Support,
                        g.LastIncident
                    }),
                    Protection = geo.Protection.Where(p => p.Country == country.Id || p.Intervening == country.Id)
                    .Select(p => new
                    {
                        p.Stage,
                        p.Since,
                        p.ReliefUsd,
                        Region = regionNames.GetValueOrDefault(p.Region),
                        Intervention = p.Intervening is { } responder ? names.GetValueOrDefault(responder) : null
                    }),
                    Issues = geo.Rivalries.Where(r => (r.Actor == country.Id || r.Target == country.Id) &&
                            (r.Claim > 0 || r.Exposed || r.BaseValue > 0 || r.AccessLoss > 0 || r.AlliancePressure > 0 ||
                             r.Realignment > 0 || r.MinorityGrievance >= 10))
                    .OrderByDescending(r => r.Exposed).ThenByDescending(r => r.Pressure).Select(r => new
                    {
                        Actor = names.GetValueOrDefault(r.Actor, r.Actor),
                        Target = names.GetValueOrDefault(r.Target, r.Target),
                        Region = r.Region == null ? null : regionNames.GetValueOrDefault(r.Region),
                        r.Claim,
                        r.BaseValue,
                        r.AccessLoss,
                        r.MinorityGrievance,
                        r.AlliancePressure,
                        r.Realignment,
                        r.Exposed,
                        Sponsoring = r.Exposed && r.Sponsoring
                    })
                } : null,
            Relationships = relationships,
            Relations = relations
        });

        IEnumerable<object> Refusals(ImmutableArray<CoalitionRefusal>? refusals) =>
            (refusals ?? []).Where(r => r.On <= run.World.Date)
                .OrderByDescending(r => r.On).ThenBy(r => r.CountryId, StringComparer.Ordinal)
                .Select(r => new { r.CountryId, r.Ally, r.On, r.Reason });

        IEnumerable<ForeignResponse> Assistance(ImmutableArray<DefenseCouncil>? councils) =>
            (councils ?? []).Where(c => c.Activated && c.On <= run.World.Date).SelectMany(c => c.Decisions)
                .Where(r => r.Decision is "Humanitarian assistance" or "Financial assistance");

        IEnumerable<WarPartner> Partners(ImmutableArray<WarPartner>? partners, ImmutableArray<DefenseCouncil>? councils) =>
            WarCoalition.Members(partners, councils).Where(p => p.On <= run.World.Date)
                .OrderBy(p => p.On).ThenBy(p => p.CountryId, StringComparer.Ordinal);
    }

    internal static IEnumerable<string> Participants(ConflictHistory? history, OverseasCampaign? campaign, IEnumerable<BattleState> battles,
        IEnumerable<WarPartner> partners)
    {
        IEnumerable<string> countries = history?.Participants ?? [];
        if (campaign is not null)
            countries = countries.Append(campaign.Defender).Concat(campaign.Initiators).Concat(campaign.Allies).Concat(campaign.Engaged);
        return countries.Concat(battles.SelectMany(b => (b.Coalition ?? []).Select(x => x.CountryId)))
            .Concat(partners.Select(p => p.CountryId)).Distinct();
    }

    private static IEnumerable<object> Expeditions(ImmutableArray<ArmyFormation> formations,
        ImmutableArray<DisputeState> disputes, string country, bool compact, IReadOnlyDictionary<string, CivilTerminal> terminals)
    {
        Dictionary<string, OverseasCampaign>? operations = null;
        foreach (var group in formations)
        {
            if (group.Mission is not { Lift: { } lift } mission) continue;
            if (operations == null)
            {
                operations = new(StringComparer.Ordinal);
                foreach (var dispute in disputes)
                {
                    if (dispute.Campaign is not { } campaign) continue;
                    if (!compact) operations.TryAdd(campaign.Id, campaign);
                    else
                    {
                        foreach (var order in campaign.Operations(country)) operations.TryAdd(order.Id, order);
                    }
                }
            }
            var operation = operations.GetValueOrDefault(mission.BattleId);
            object? report = operation;
            if (compact && operation != null) report = new { operation.Defender, operation.Initiators };
            yield return new
            {
                group.Id,
                group.Personnel,
                lift.Mode,
                lift.Cargo,
                lift.Equipped,
                lift.Arrived,
                lift.Returning,
                mission.Defending,
                Campaign = report,
                Status = compact ? ExpeditionStatus.For(group, operation, terminals) : null
            };
        }
    }

    private static object IncidentView(StrategicIncidentRecord item, Dictionary<string, string> names,
        IReadOnlyDictionary<string, RegionDefinition> regions) => new
        {
            item.Incident.Id,
            item.Incident.Kind,
            item.Incident.On,
            item.Incident.RegionId,
            Region = regions[item.Incident.RegionId].Name,
            Country = names[item.Incident.CountryId],
            TargetCountryId = item.Mission?.Contact.Enemy,
            Underway = item.Mission?.Contact.Underway == true,
            Hits = item.Mission?.Hits,
            SuppliesLost = item.Mission is { Supplies.Ammunition: > 0 } mission ? (FieldCargo?)mission.Supplies : null,
            AirRaid = InterceptionView(item.AirRaid, regions),
            Ballistic = item.ConventionalStrike == MissileKind.Ballistic,
            NavalMissile = item.MissileFlight != null && item.Incident.Flight == null && item.ConventionalStrike != MissileKind.Ballistic,
            MissileFlight = InterceptionView(item.MissileFlight, regions)
        };

    private static object? InterceptionView(AirRaidOutcome? outcome, IReadOnlyDictionary<string, RegionDefinition> regions) => outcome is null ? null : new
    {
        outcome.Committed,
        outcome.Intercepted,
        outcome.Reached,
        outcome.DefenseLevel,
        Engagements = outcome.Engagements?.Select(row => new
        {
            row.RegionId,
            Region = regions[row.RegionId].Name,
            row.Source,
            row.Shipborne,
            row.DefenseTechPower,
            row.TargetTechPower,
            row.Chance,
            row.Attempts,
            row.ShotDown
        })
    };

    private static IEnumerable<object> Ceasefires(WorldState world, SecurityState security, string country,
        Dictionary<string, string> names, Dictionary<string, string> regionNames, bool editable)
    {
        var offers = security.CeasefireOffers ?? [];
        foreach (var dispute in security.Disputes.Where(item => item.DomesticOpposition is null &&
            (item.SideA == country || item.SideB == country)))
        {
            var canNegotiate = editable && CeasefireAccords.CanNegotiate(dispute, world.Countries);
            var records = offers.Where(item => item.DisputeId == dispute.Id && item.ProposedOn <= world.Date).Reverse().ToArray();
            if (!canNegotiate && records.Length == 0) continue;
            var other = dispute.SideA == country ? dispute.SideB : dispute.SideA;
            var scopes = canNegotiate ? dispute.Battles.Where(item => item.ClosedOn is null).Select(item => (string?)item.RegionId)
                .Distinct(StringComparer.Ordinal).Prepend(null).Where(region => CeasefireAccords.CanPropose(offers, dispute, world.Date, region))
                .Select(region => new { Id = region, Name = region is null ? "All fronts" : regionNames[region] }).ToArray() : [];
            yield return new
            {
                dispute.Id,
                dispute.Name,
                CounterpartId = other,
                Counterpart = names[other],
                CanPropose = scopes.Length > 0,
                Scopes = scopes,
                Offers = records.Select(item => new
                {
                    Offer = item,
                    Proposer = names[item.Proposer],
                    Recipient = names[item.Recipient],
                    Scope = item.RegionId is null ? "All fronts" : regionNames[item.RegionId],
                    Status = item.ImplementedOn is not null && item.IsFor(dispute) && dispute.PeaceOn <= world.Date
                        ? "Ended at peace" : item.StatusOn(world.Date),
                    CanRespond = canNegotiate && item.IsFor(dispute) && item.Recipient == country && item.CanRespond(world.Date) &&
                        dispute.Battles.Any(battle => CeasefireAccords.AppliesTo(battle, item.RegionId))
                })
            };
        }
    }

    private static object? TradeCases(Scenario scenario, WorldState world, SecurityState security, string country,
        Dictionary<string, string> countries, bool live)
    {
        if (scenario.Security is not { } definition) return null;
        var cases = (definition.TradeCases ?? []).AddRange(security.ModeledTradeCases ?? []);
        var archive = definition.TradeArchive ?? [];
        // An autonomous world starts without future trade disputes. The
        // standing forum still exists before the first consultation is opened.
        var ids = cases.Select(item => item.BodyId).ToHashSet(StringComparer.Ordinal);
        if (scenario.GlobalCalibration) ids.Add(ModeledTradeCase.Forum);
        if (ids.Count == 0 && archive.IsEmpty) return null;
        var bodies = (definition.VotingBodies ?? []).Where(body => ids.Contains(body.Id))
            .Select(body => OrganizationPolicy.OpeningSeats(scenario, body))
            .ToDictionary(body => body.Id, StringComparer.Ordinal);
        if (cases.IsEmpty && archive.IsEmpty && bodies.Count == 0) return null;
        var eligible = live && scenario.GlobalCalibration && bodies.GetValueOrDefault(ModeledTradeCase.Forum) is { } wto &&
            world.Countries.Any(item => item.Id == country && item.Institutions?.HasState != false)
            ? wto.EligibleSeats(world.Date, security.Memberships ?? []).ToArray() : null;
        var memberSeat = eligible?.FirstOrDefault(seat => seat.CountryId == country);
        var existing = memberSeat != null && !cases.IsEmpty
            ? cases.Where(item => item.Complainant == country &&
                item.Id == ModeledTradeCase.Id(country, item.Respondent))
                .Select(item => item.Respondent).ToHashSet(StringComparer.Ordinal) : null;
        string[] actions = ["trade-request", "trade-reply", "trade-talk", "trade-agree", "trade-panel",
            "trade-appeal", "trade-implement", "trade-review"];
        return new
        {
            ConsultationPartners = memberSeat != null
                    ? eligible!.Where(seat => seat.CountryId != country && countries.ContainsKey(seat.CountryId) &&
                            existing?.Contains(seat.CountryId) != true)
                        .Select(seat => new { Id = seat.CountryId, Name = countries[seat.CountryId] })
                        .OrderBy(item => item.Name, StringComparer.Ordinal).ToArray()
                    : [],
            Forums = bodies.Values.Where(body => body.UseHistoricalMembership ||
                scenario.GlobalCalibration && body.Id == ModeledTradeCase.Forum || cases.Any(item => item.BodyId == body.Id &&
                item.AvailableOn <= world.Date && (item.Complainant == country || item.Respondent == country))).Select(body =>
            {
                var member = eligible != null && body.Id == ModeledTradeCase.Forum ? memberSeat :
                    body.EligibleSeats(world.Date, security.Memberships ?? []).FirstOrDefault(seat => seat.CountryId == country);
                return new
                {
                    body.Id,
                    body.Name,
                    Member = member is not null,
                    MemberSince = member?.From,
                    Source = body.UseHistoricalMembership ? body.Source : null
                };
            }),
            Archive = archive.Where(item => item.IsVisible(country, world.Date))
                .OrderBy(item => item.RequestedOn).ThenBy(item => item.Id, StringComparer.Ordinal)
                .Select(item => new
                {
                    item.Id,
                    item.Title,
                    item.Complainant,
                    item.Respondent,
                    item.RequestedOn,
                    Milestones = item.Through(world.Date)
                }),
            Cases = cases.Where(item => item.AvailableOn <= world.Date && (item.Complainant == country || item.Respondent == country))
                .Select(item =>
                {
                    var forum = bodies[item.BodyId];
                    var progress = TradeCaseState.On(item, security, world.Date);
                    var standing = TradeCaseState.HaveStanding(forum, security, item, world.Date, world.Countries);
                    var counterpart = country == item.Complainant ? item.Respondent : item.Complainant;
                    return new
                    {
                        item.Id,
                        item.Title,
                        Forum = forum.Name,
                        item.HistoricalRequest,
                        item.Source,
                        item.Complainant,
                        item.Respondent,
                        ComplainantName = countries[item.Complainant],
                        RespondentName = countries[item.Respondent],
                        CounterpartId = counterpart,
                        Counterpart = countries[counterpart],
                        Progress = progress,
                        Standing = standing,
                        ElapsedDays = progress is null ? (int?)null :
                            (progress.Panel?.ClosedOn ?? progress.SettledOn ?? world.Date).DayNumber - progress.RequestedOn.DayNumber,
                        Impact = security.TradeImpacts?.FirstOrDefault(row => row.CaseId == item.Id),
                        ImplementationOverdue = progress?.Panel is { ImplementationDueOn: { } due, ImplementedOn: null, ClosedOn: null } &&
                            due < world.Date,
                        Actions = live && standing ? actions.Where(action => TradeCaseState.Allows(action, item, progress, country, world.Date)) : []
                    };
                })
        };
    }

    public static IEnumerable<DisplacementLedger> DisplacementFor(SecurityState? security, string territory, IReadOnlySet<string>? regions) =>
        (security?.Displacement ?? []).Where(item => item.OriginRegionId == territory || item.HostRegionId == territory ||
            regions is not null && (regions.Contains(item.OriginRegionId) || regions.Contains(item.HostRegionId)));

    public static object? PopulationBalance(Scenario scenario, WorldState world, string territory, CountryDefinition country)
    {
        if (world.Security is not { } security || scenario.Security?.VitalRates is not { } configuredRates) return null;
        var scope = territory == country.Id ? country.Regions.Select(item => item.Id).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal) { territory };
        if (territory == country.Id)
        {
            foreach (var item in security.Administration ?? [])
            {
                if (item.Sovereign == country.Id) scope.Add(item.RegionId);
                else if (item.Sovereign is not null) scope.Remove(item.RegionId);
            }
        }
        var rates = configuredRates.Where(item => scope.Contains(item.RegionId)).ToArray();
        var balances = (security.VitalBalances ?? []).Where(item => scope.Contains(item.RegionId)).ToArray();
        var month = balances.Length > 0 ? (DateOnly?)balances.Max(item => item.Month) : null;
        var settled = balances.Where(item => item.Month == month).ToArray();
        return new
        {
            Regions = scope.Count,
            CalibratedRegions = rates.Length,
            PlayerPopulation = scope.Sum(region => security.PlayerEffects?.GetValueOrDefault(region)?.Population ?? 0),
            SettledRegions = settled.Length,
            Month = month,
            Births = month.HasValue ? (long?)settled.Sum(item => item.LastMonthBirths) : null,
            BaselineDeaths = month.HasValue ? (long?)settled.Sum(item => item.LastMonthDeaths) : null,
            MilitaryDeaths = security.ServiceDeathsByResidence is { } deaths
                ? (long?)scope.Sum(region => deaths.GetValueOrDefault(region)) : null,
            Baselines = rates.Where(item => item.Evidence is not null).GroupBy(item => item.Evidence!)
                .OrderBy(item => item.Key.Area, StringComparer.Ordinal).Select(group => new
                {
                    Evidence = group.Key,
                    Regions = group.Count(),
                    BirthsPerThousand = Math.Round(group.First().AnnualBirthRate * 1_000, 6),
                    DeathsPerThousand = Math.Round(group.First().AnnualOrdinaryDeathRate * 1_000, 6)
                })
        };
    }

    private static IEnumerable<object> Sanctions(Scenario scenario, string countryId, SecurityState security,
        Dictionary<string, string> names)
    {
        var records = (security.Sanctions ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var item in (scenario.Security?.Sanctions ?? []).Where(item => item.Issuer == countryId || item.Target == countryId))
        {
            if (!records.TryGetValue(item.Id, out var record)) continue;
            yield return new
            {
                Record = record,
                Issuer = names[item.Issuer],
                Target = names[item.Target],
                item.Purpose,
                item.Instrument,
                item.RestrictedShare,
                item.ReviewOn,
                ScheduledEnd = item.EndsOn,
                Exemptions = "Humanitarian food deliveries"
            };
        }
    }

    private static IEnumerable<object> FoodAid(Scenario scenario, DateOnly date, string countryId, SecurityState security,
        Dictionary<string, string> names)
    {
        if (security.FoodAid is not { IsEmpty: false } programs) yield break;
        var regions = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id, region.Name)))
            .ToDictionary(item => item.Item1, item => (Country: item.Item2, Region: item.Name), StringComparer.Ordinal);
        var offers = (scenario.Security?.FoodAid ?? []).ToDictionary(offer => offer.Id, StringComparer.Ordinal);
        foreach (var program in programs)
        {
            var offer = offers[program.Id];
            var origin = regions[offer.FromRegion];
            var destination = regions[offer.ToRegion];
            if (origin.Country != countryId && destination.Country != countryId) continue;
            yield return new
            {
                program.Id,
                program.PledgedOn,
                Donor = names[origin.Country],
                Recipient = names[destination.Country],
                Origin = origin.Region,
                Destination = destination.Region,
                offer.Purpose,
                offer.PledgedUnits,
                offer.MonthlyCapacity,
                program.Delivered,
                program.Deliveries,
                Status = program.Delivered >= offer.PledgedUnits - 1e-8 ? "Fulfilled" :
                    new DateOnly(date.Year, date.Month, 1) > offer.FinalDeliveryMonth ? "Closed" :
                    offer.RecipientConsent ? "Delivery pending" : "Awaiting consent",
                RecipientTrust = program.RecipientTrustOn(date, offer.PledgedUnits)
            };
        }
    }

    private static IEnumerable<object> Proposals(Scenario scenario, DateOnly date, string countryId, SecurityState security,
        Dictionary<string, string> names)
    {
        var bodies = (scenario.Security?.VotingBodies ?? []).Select(body => OrganizationPolicy.OpeningSeats(scenario, body))
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        var decisions = (security.InternationalDecisions ?? []).ToDictionary(item => item.ProposalId, StringComparer.Ordinal);
        foreach (var item in (scenario.Security?.Proposals ?? []).Where(item => item.ProposedOn <= date))
        {
            var body = bodies[item.BodyId];
            var dispute = security.Disputes.FirstOrDefault(row => row.Id == item.DisputeId);
            var decision = decisions.GetValueOrDefault(item.Id);
            if (dispute?.SideA != countryId && dispute?.SideB != countryId &&
                (decision is not null ? !decision.Votes.Any(vote => vote.CountryId == countryId) :
                    !body.EligibleSeats(date, security.Memberships ?? []).Any(seat => seat.CountryId == countryId))) continue;
            yield return new
            {
                item.Id,
                item.Title,
                Body = body.Name,
                Sponsor = names[item.Sponsor],
                item.ProposedOn,
                item.VoteOn,
                item.Rule,
                item.Version,
                item.LegalEffect,
                MembershipSource = body.Source,
                Status = decision is null ? date < item.VoteOn ? "Scheduled" : "No recorded vote" :
                    decision.Adopted ? "Adopted" : "Rejected",
                RequiredFor = decision?.RequiredFor,
                Vetoes = decision?.Vetoes.Select(id => names[id]) ?? [],
                Votes = (decision?.Votes ?? []).Select(vote => new
                { vote.CountryId, Country = names[vote.CountryId], vote.Choice, vote.Permanent, vote.Reason }),
                MediationOffered = decision?.MediationOffered
            };
        }
    }

    public static IResult List(string id, DateOnly? date, string? region, string? war, string? status, Worlds worlds)
    {
        var runner = worlds.Find(id);
        var (run, cutoff) = BattleView(runner, date);
        if (runner is null || run?.World.Security is not { } security) return Results.NotFound();
        var regions = ScenarioIndex.For(runner.Scenario).Regions;
        var matches = security.Disputes.SelectMany(dispute =>
            Battles(dispute).Where(item => (war is null || war == dispute.Id || war == item.WarId) &&
                (region is null || region == item.Battle.RegionId) && item.Battle.OpenedOn <= cutoff)
                .Select(item => (item.Battle, item.WarId, War: dispute.Name))).ToArray();
        var archive = cutoff == run.World.Date ? null :
            runner.BattleOverviews(run.BranchId, [.. matches.Select(item => item.Battle.Id)], cutoff);
        return Results.Ok(matches
            .Select(item => new
            {
                item.Battle,
                Status = archive == null ? item.Battle.Status :
                    archive.GetValueOrDefault(item.Battle.Id, BattleOverview.Opening).Status,
                item.WarId,
                item.War
            })
            .Where(item => status is null || status.Equals(item.Status, StringComparison.OrdinalIgnoreCase))
            .Select(item => new
            {
                item.Battle.Id,
                item.Battle.RegionId,
                Name = regions[item.Battle.RegionId].Name,
                item.WarId,
                item.War,
                regions[item.Battle.RegionId].Longitude,
                regions[item.Battle.RegionId].Latitude,
                item.Status,
                item.Battle.Administrator
            }));
    }

    // Load only visible regional fronts, once per date. A fast running clock
    // may already be ahead of the map: use the exact archived day or omit it.
    public static IResult Deployments(string id, DateOnly date, Guid branch, string regions, Worlds worlds)
    {
        var runner = worlds.Find(id);
        if (runner == null) return Results.NotFound();
        var live = runner.Current;
        if (branch != live.BranchId || date > live.World.Date) return Results.NotFound();
        var run = date == live.World.Date ? live : BattleView(runner, date).Run;
        if (run == null || branch != run.BranchId || run.World.Security is not { } security) return Results.NotFound();
        var visible = regions.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var cache = DeploymentReports.For(runner);
        var reports = new List<FrontDeployment>();
        var snapshot = date == run.World.Date;
        foreach (var dispute in security.Disputes)
        {
            var battles = snapshot ? dispute.Battles : Battles(dispute).Select(x => x.Battle);
            foreach (var battle in battles)
            {
                if (!visible.Contains(battle.RegionId) || battle.OpenedOn > date || battle.ClosedOn <= date) continue;
                if (cache.Read(run, date, dispute, battle) is { } report) reports.Add(report);
            }
        }
        return Results.Ok(reports);
    }

    public static IResult Detail(string id, string battleId, DateOnly? date, Worlds worlds)
    {
        var runner = worlds.Find(id);
        var (run, cutoff) = BattleView(runner, date);
        if (runner is null || run?.World.Security is not { } security) return Results.NotFound();
        foreach (var dispute in security.Disputes)
        {
            var (warId, battle) = Battles(dispute).FirstOrDefault(item => item.Battle.Id == battleId && item.Battle.OpenedOn <= cutoff);
            if (battle is null) continue;
            var index = ScenarioIndex.For(runner.Scenario);
            var countries = index.Countries;
            var region = index.Regions[battle.RegionId];
            var selected = BattleAt(runner, run, battle, cutoff);
            var theatre = Battles(dispute).Where(x => x.WarId == warId && x.Battle.OpenedOn <= cutoff)
                .Select(x => x.Battle).OrderBy(x => x.RegionId, StringComparer.Ordinal).ThenBy(x => x.OpenedOn).ToArray();
            // Only the selected front needs a full report. Between checkpoints
            // fetch all other lines together, without reading their inventories.
            var archive = cutoff == run.World.Date ? null :
                runner.BattleOverviews(run.BranchId, [.. theatre.Where(x => x.Id != selected.Id).Select(x => x.Id)], cutoff);
            var first = battle.LocalParties?.SideA ?? dispute.SideA;
            var second = battle.LocalParties?.SideB ?? dispute.SideB;
            return Results.Ok(new
            {
                Date = cutoff,
                Battle = selected,
                Theatre = theatre.Select(front =>
                    {
                        var overview = archive == null ? BattleOverview.From(front) :
                            front.Id == selected.Id ? BattleOverview.From(selected.Latest) :
                            archive.GetValueOrDefault(front.Id, BattleOverview.Opening);
                        var closed = front.ClosedOn <= cutoff ? front.ClosedOn : null;
                        var left = front.LocalParties?.SideA ?? dispute.SideA;
                        var right = front.LocalParties?.SideB ?? dispute.SideB;
                        return new
                        {
                            front.Id,
                            overview.Status,
                            overview.Score,
                            ClosedOn = closed,
                            front.RegionId,
                            Region = index.Regions[front.RegionId].Name,
                            SideA = countries[left].Name,
                            SideB = dispute.DomesticOpposition?.Name ?? countries[right].Name,
                            SideACountryId = left,
                            SideBCountryId = dispute.DomesticOpposition == null ? right : null,
                            InCombat = closed == null && overview.FoughtOn(cutoff),
                            overview.Phase,
                            overview.On,
                            overview.Disputed,
                            overview.Supply
                        };
                    }).ToArray(),
                WarId = warId,
                War = dispute.Name,
                Region = region.Name,
                SideA = countries[first].Name,
                SideB = dispute.DomesticOpposition?.Name ?? countries[second].Name,
                SideACountryId = first,
                SideBCountryId = dispute.DomesticOpposition is null ? second : null,
                SideAFlag = countries[first].Flag,
                SideBFlag = dispute.DomesticOpposition is null ? countries[second].Flag : null,
                ObjectiveA = TerritoryObjective(dispute.ObjectiveA),
                dispute.ObjectiveB,
                battle.PreviousBattleId,
                battle.OpeningAgreement,
                Administrator = countries[battle.Administrator].Name,
                CivilianEffects = cutoff == run.World.Date ? CivilianEffects(runner.Scenario, run.World, battle.RegionId) : null,
                Coalition = (battle.Coalition ?? []).Where(item => item.JoinedOn <= cutoff).Select(item => new
                {
                    item.CountryId,
                    Country = countries[item.CountryId].Name,
                    countries[item.CountryId].Flag,
                    item.Side,
                    item.JoinedOn,
                    LeftOn = item.LeftOn <= cutoff ? item.LeftOn : null,
                    Reason = CoalitionMandateText(item.Reason)
                })
            });
        }
        return Results.NotFound();
    }

    private static string TerritoryObjective(string objective) =>
        objective == "Maintain the opening civil administration in the modeled region"
            ? "Maintain the opening civil administration in the region" : objective;

    private static DefenseAuthorization? PublicAuthorization(DefenseAuthorization? item) =>
        item == null ? null : item with { Reason = HistoricalViews.BudgetReason(item.Reason) };

    internal static string CoalitionMandateText(string reason) => reason switch
    {
        "Aggregate scenario estimate for documented support to Congolese forces." => "Support Congolese forces under the coalition mandate.",
        "Aggregate scenario estimate for Rwandan participation in the regional war." => "Participate in the regional conflict under the coalition mandate.",
        _ => reason
    };

    private static object? CivilianEffects(Scenario scenario, WorldState world, string regionId)
    {
        var policy = (scenario.Security?.CivilianImpacts ?? []).FirstOrDefault(item => item.RegionId == regionId);
        if (policy is null || world.Security is not { } security) return null;
        var impact = (security.CivilianImpacts ?? []).FirstOrDefault(item => item.RegionId == regionId);
        var casualties = (security.CivilianCasualties ?? []).FirstOrDefault(item => item.RegionId == regionId);
        var displacement = (security.Displacement ?? []).FirstOrDefault(item => item.OriginRegionId == regionId);
        return new
        {
            policy.Source,
            SettledMonth = impact?.LastSettledMonth,
            ProductionCapacityLoss = impact?.LastExposure * policy.ProductionCapacityLoss,
            TreatmentCapacityLoss = impact?.LastExposure * policy.TreatmentCapacityLoss,
            LinkedBattles = impact?.BattleIds.Length ?? 0,
            Deaths = casualties?.Deaths,
            Injuries = casualties?.Injuries,
            AwaitingCare = casualties?.AwaitingCare,
            Displaced = displacement?.Away
        };
    }

    public static IResult History(string id, string battleId, DateOnly? date, DateOnly? through, int? limit, bool? timeline, Worlds worlds)
    {
        var runner = worlds.Find(id);
        var (run, asOf) = BattleView(runner, date);
        if (runner is null || run?.World.Security is not { } security ||
            !security.Disputes.Any(dispute => Battles(dispute).Any(item => item.Battle.Id == battleId && item.Battle.OpenedOn <= asOf)))
            return Results.NotFound();
        var cutoff = through is { } requested && requested < asOf ? requested : asOf;
        var count = Math.Clamp(limit ?? 30, 1, 100);
        return timeline == true
            ? Results.Ok(runner.BattleTimeline(run.BranchId, battleId, cutoff, count))
            : Results.Ok(runner.BattleHistory(run.BranchId, battleId, cutoff, count));
    }

    private static IEnumerable<(string WarId, BattleState Battle)> Battles(DisputeState dispute) =>
        dispute.Battles.Select(battle => (dispute.ActiveWarId ?? dispute.Id, battle))
            .Concat((dispute.EarlierWars ?? []).Reverse().SelectMany(war => war.Battles.Select(battle => (war.Id, battle))));

    private static (RunState? Run, DateOnly Cutoff) BattleView(WorldRunner? runner, DateOnly? date)
    {
        if (runner is null) return (null, default);
        var live = runner.Current;
        if (date is not { } cutoff) return (live, live.World.Date);
        if (cutoff < runner.Scenario.Start || cutoff > live.World.Date) return (null, cutoff);
        return (runner.Checkpoint(cutoff) ?? live, cutoff);
    }

    private static BattleSummary BattleAt(WorldRunner runner, RunState run, BattleState battle, DateOnly cutoff)
    {
        var snapshot = cutoff == run.World.Date;
        var days = runner.BattleHistory(run.BranchId, battle.Id, cutoff, 1);
        var latest = days.Count > 0 ? days[0] : null;
        var closed = battle.ClosedOn <= cutoff ? battle.ClosedOn : null;
        var status = snapshot ? battle.Status : latest?.Status ?? "Active";
        var score = snapshot ? battle.Score : latest?.Score ?? 0;
        return new(battle.Id, battle.OpenedOn, status, score, (closed ?? cutoff).DayNumber - battle.OpenedOn.DayNumber + 1,
            snapshot ? battle.ActiveDays : latest?.ActiveDays ?? 0,
            snapshot ? battle.CeasefireUntil : latest?.CeasefireUntil, closed,
            closed is null ? null : battle.Outcome, latest);
    }

    private sealed record BattleSummary(string Id, DateOnly OpenedOn, string Status, double Score, int CalendarDays,
        int ActiveDays, DateOnly? CeasefireUntil, DateOnly? ClosedOn, string? Outcome, BattleDay? Latest);

    private static RunState? View(WorldRunner? runner, DateOnly? date) =>
        date is { } selected ? runner?.Checkpoint(selected) : runner?.Current;
}
