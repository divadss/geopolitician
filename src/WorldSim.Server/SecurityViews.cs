using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

internal static class SecurityViews
{
    public static IReadOnlyList<MilitaryMarkerView> Markers(Scenario scenario, SecurityState? security,
        IReadOnlyDictionary<string, RouteEndpoint> territories)
    {
        if (security is null || security.Defense.IsEmpty) return [];
        var countries = scenario.Countries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var administrators = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, country.Id)))
            .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);
        foreach (var item in security.Administration ?? []) administrators[item.RegionId] = item.Administrator;
        var result = new List<MilitaryMarkerView>();
        var terminals = (scenario.CivilTransport?.Terminals ?? []).ToLookup(item => item.RegionId, StringComparer.Ordinal);
        foreach (var defense in security.Defense)
        {
            var country = countries[defense.CountryId];
            if (defense.Composition is not { } composition) continue;
            result.AddRange(composition.Presence.Where(item => item.Personnel > 0).GroupBy(item => item.RegionId)
                .Select(group => new MilitaryMarkerView(country.Id, country.Name, country.Flag, territories[group.Key], "Regional",
                    group.Sum(item => item.Personnel), false, false, administrators[group.Key])));
            result.AddRange(composition.Presence.Where(item => item.ApproximateSite)
                .Select(item =>
                {
                    var territory = territories[item.RegionId];
                    var terminal = item.SharedTerminalId is { } shared ? terminals[item.RegionId].FirstOrDefault(site => site.Id == shared)
                        : item.Branch == MilitaryBranch.Navy ? terminals[item.RegionId].FirstOrDefault(site => site.Mode == "port") : null;
                    if (terminal is not null) territory = territory with { Longitude = terminal.Longitude, Latitude = terminal.Latitude };
                    return new MilitaryMarkerView(country.Id, country.Name, country.Flag, territory, item.Branch.ToString(),
                        0, false, true, administrators[item.RegionId], item.SharedTerminalId, item.SiteName);
                }));
        }
        return result;
    }

    public static IResult Army(string id, string countryId, string regionId, DateOnly? date, Worlds worlds)
    {
        var runner = worlds.Find(id);
        var run = View(runner, date);
        if (runner is null || run?.World.Security is not { } security) return Results.NotFound();
        var country = runner.Scenario.Countries.FirstOrDefault(item => item.Id == countryId);
        var region = runner.Scenario.Countries.SelectMany(item => item.Regions).FirstOrDefault(item => item.Id == regionId);
        var force = security.Defense.FirstOrDefault(item => item.CountryId == countryId);
        if (country is null || region is null || force?.Composition is not { } composition) return Results.NotFound();
        var units = composition.Presence.Where(item => item.RegionId == regionId && item.Personnel > 0)
            .OrderBy(item => item.Branch).Select(item => new { item.Branch, item.Personnel }).ToArray();
        if (units.Length == 0) return Results.NotFound();
        return Results.Ok(new
        {
            run.World.Date, CountryId = country.Id, Country = country.Name, country.Flag, RegionId = region.Id, Region = region.Name,
            Personnel = units.Sum(item => item.Personnel), NationalPersonnel = force.ActivePersonnel, Units = units
        });
    }

    public static IResult Profile(string id, string territory, DateOnly? date, Worlds worlds)
    {
        var runner = worlds.Find(id);
        var run = View(runner, date);
        if (runner is null || run?.World.Security is not { } security) return Results.NotFound();
        var country = runner.Scenario.Countries.FirstOrDefault(item => item.Id == territory || item.Regions.Any(region => region.Id == territory));
        if (country is null) return Results.NotFound();

        var names = runner.Scenario.Countries.ToDictionary(item => item.Id, item => item.Name, StringComparer.Ordinal);
        var relations = security.Disputes.Where(dispute => dispute.SideA == country.Id || dispute.SideB == country.Id).Select(dispute =>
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
                dispute.WarSince,
                dispute.WarStartKnown,
                WarId = dispute.ActiveWarId ?? dispute.Id,
                dispute.PeaceOn,
                Escalation = (dispute.Escalation ?? []).Reverse().Select(item => new
                {
                    item.On,
                    TowardPartner = first ? item.ViewedByA : item.ViewedByB,
                    FromPartner = first ? item.ViewedByB : item.ViewedByA
                }),
                dispute.LastConsultation,
                OpeningSource = runner.Scenario.Security?.Disputes.FirstOrDefault(item => item.Id == dispute.Id)?.OpeningSource,
                Battles = Battles(dispute).Select(item => new { item.Battle.Id, item.Battle.RegionId, item.Battle.Status,
                    item.Battle.CeasefireUntil, item.Battle.OpenedOn, item.WarId })
            };
        });
        var currency = run.World.Currencies.Single(item => item.Id == country.CurrencyId);
        var countryState = run.World.Countries.Single(item => item.Id == country.Id);
        var regionIds = country.Regions.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var output = run.World.Regions.Where(region => regionIds.Contains(region.Id)).Sum(region => region.NominalOutput);
        if (security.Administration is { IsEmpty: false } administration)
        {
            var entries = run.World.Regions.ToDictionary(item => item.Id, StringComparer.Ordinal);
            var quotes = run.World.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
            var rates = runner.Scenario.Countries.ToDictionary(item => item.Id, item => quotes[item.CurrencyId], StringComparer.Ordinal);
            foreach (var item in administration.Where(item => item.AccountingAuthority != item.RecognizedTerritory))
            {
                if (item.RecognizedTerritory == country.Id) output -= entries[item.RegionId].NominalOutput;
                if (item.AccountingAuthority == country.Id)
                    output += entries[item.RegionId].NominalOutput * currency.UnitsPerDollar / rates[item.RecognizedTerritory];
            }
        }
        var defense = security.Defense.FirstOrDefault(row => row.CountryId == country.Id);
        return Results.Ok(new
        {
            run.World.Date,
            country.CurrencyId,
            currency.UnitsPerDollar,
            Defense = defense,
            SpendingShare = output > 0 ? defense?.LastMonthlySpending / output : null,
            CivilianControl = countryState.Institutions?.Practice.Axes.CivilianControl,
            countryState.CrisisInvestmentRisk,
            Presence = security.Defense.SelectMany(row => (row.Composition?.Presence ?? [])
                .Where(item => item.Personnel > 0 || item.ApproximateSite)
                .Where(item => item.RegionId == territory || territory == country.Id && row.CountryId == country.Id)
                .Select(item => new { Owner = names[row.CountryId], item.RegionId, item.Branch, item.Personnel, item.ApproximateSite,
                    item.SiteName, item.SharedTerminalId })),
            Guarantees = (runner.Scenario.Security?.Guarantees ?? []).Where(item => item.Since <= run.World.Date &&
                (item.Provider == country.Id || item.Recipient == country.Id)).Select(item => new
                { item.Title, Provider = names[item.Provider], Recipient = names[item.Recipient], item.Since, item.Until,
                    item.Credibility, item.Source, Active = item.Until is null || item.Until > run.World.Date }),
            Proposals = Proposals(runner.Scenario, run.World.Date, country.Id, security, names),
            Memberships = (security.Memberships ?? []).Where(item => item.CountryId == country.Id).Reverse()
                .Select(item => new { Record = item, Organization = (runner.Scenario.Security?.VotingBodies ?? [])
                    .First(body => body.Id == item.BodyId).Name }),
            FoodAid = FoodAid(runner.Scenario, run.World.Date, country.Id, security, names),
            Sanctions = Sanctions(runner.Scenario, country.Id, security, names),
            Administration = (security.Administration ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                (item.RecognizedTerritory == country.Id || item.Administrator == country.Id || item.AccountingAuthority == country.Id))
                .Select(item => new
                {
                    item.RegionId, Region = runner.Scenario.Countries.SelectMany(row => row.Regions).First(row => row.Id == item.RegionId).Name,
                    RecognizedTerritory = names[item.RecognizedTerritory], Administrator = names[item.Administrator],
                    AccountingAuthority = names[item.AccountingAuthority], item.EffectiveOn, item.Basis
                }),
            CivilianImpacts = (security.CivilianImpacts ?? []).Where(item => item.RegionId == territory || territory == country.Id &&
                regionIds.Contains(item.RegionId)),
            Displacement = (security.Displacement ?? []).Where(item => item.OriginRegionId == territory || item.HostRegionId == territory ||
                territory == country.Id && (regionIds.Contains(item.OriginRegionId) || regionIds.Contains(item.HostRegionId))),
            CivilianCasualties = (security.CivilianCasualties ?? []).Where(item => item.RegionId == territory ||
                territory == country.Id && regionIds.Contains(item.RegionId)),
            CoalitionInvolvement = security.Disputes.SelectMany(dispute =>
                Battles(dispute).SelectMany(item => (item.Battle.Coalition ?? []).Where(member => member.CountryId == country.Id)
                    .Select(member => new { BattleId = item.Battle.Id, War = dispute.Name, item.Battle.RegionId, item.Battle.Status,
                        Ally = names[member.Side == ConflictSide.A ? dispute.SideA : dispute.SideB],
                        member.JoinedOn, member.LeftOn, member.Reason }))),
            Relations = relations
        });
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
                Record = record, Issuer = names[item.Issuer], Target = names[item.Target], item.Purpose,
                item.RestrictedShare, item.ReviewOn, ScheduledEnd = item.EndsOn,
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
                program.Id, program.PledgedOn, Donor = names[origin.Country], Recipient = names[destination.Country],
                Origin = origin.Region, Destination = destination.Region, offer.Purpose, offer.PledgedUnits,
                offer.MonthlyCapacity, program.Delivered, program.Deliveries,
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
        var bodies = (scenario.Security?.VotingBodies ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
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
                item.Id, item.Title, Body = body.Name, Sponsor = names[item.Sponsor], item.ProposedOn, item.VoteOn,
                item.Rule, item.Version, item.LegalEffect, MembershipSource = body.Source,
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
        var regions = runner.Scenario.Countries.SelectMany(country => country.Regions).ToDictionary(row => row.Id, StringComparer.Ordinal);
        return Results.Ok(security.Disputes.SelectMany(dispute =>
            Battles(dispute).Where(item => (war is null || war == dispute.Id || war == item.WarId) &&
                (region is null || region == item.Battle.RegionId) && item.Battle.OpenedOn <= cutoff)
            .Select(item => new { item.Battle, State = BattleAt(runner, run, item.Battle, cutoff), item.WarId })
            .Where(item => status is null || status.Equals(item.State.Status, StringComparison.OrdinalIgnoreCase))
            .Select(item => new
            {
                item.Battle.Id,
                item.Battle.RegionId,
                Name = regions[item.Battle.RegionId].Name,
                item.WarId,
                War = dispute.Name,
                regions[item.Battle.RegionId].Longitude,
                regions[item.Battle.RegionId].Latitude,
                item.State.Status,
                item.Battle.Administrator
            })));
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
            var countries = runner.Scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
            var region = runner.Scenario.Countries.SelectMany(country => country.Regions).First(row => row.Id == battle.RegionId);
            return Results.Ok(new
            {
                Date = cutoff,
                Battle = BattleAt(runner, run, battle, cutoff),
                WarId = warId,
                War = dispute.Name,
                Region = region.Name,
                SideA = countries[dispute.SideA].Name,
                SideB = dispute.DomesticOpposition?.Name ?? countries[dispute.SideB].Name,
                SideACountryId = dispute.SideA,
                SideBCountryId = dispute.DomesticOpposition is null ? dispute.SideB : null,
                SideAFlag = countries[dispute.SideA].Flag,
                SideBFlag = dispute.DomesticOpposition is null ? countries[dispute.SideB].Flag : null,
                ObjectiveA = TerritoryObjective(dispute.ObjectiveA),
                dispute.ObjectiveB,
                battle.PreviousBattleId,
                battle.OpeningAgreement,
                Administrator = countries[battle.Administrator].Name,
                CivilianEffects = cutoff == run.World.Date ? CivilianEffects(runner.Scenario, run.World, battle.RegionId) : null,
                Coalition = (battle.Coalition ?? []).Where(item => item.JoinedOn <= cutoff).Select(item => new
                {
                    item.CountryId, Country = countries[item.CountryId].Name, countries[item.CountryId].Flag, item.Side, item.JoinedOn,
                    LeftOn = item.LeftOn <= cutoff ? item.LeftOn : null, Reason = CoalitionMandateText(item.Reason)
                })
            });
        }
        return Results.NotFound();
    }

    private static string TerritoryObjective(string objective) =>
        objective == "Maintain the opening civil administration in the modeled region"
            ? "Maintain the opening civil administration in the region" : objective;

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

    public static IResult History(string id, string battleId, DateOnly? date, DateOnly? through, int? limit, Worlds worlds)
    {
        var runner = worlds.Find(id);
        var (run, asOf) = BattleView(runner, date);
        if (runner is null || run?.World.Security is not { } security ||
            !security.Disputes.Any(dispute => Battles(dispute).Any(item => item.Battle.Id == battleId && item.Battle.OpenedOn <= asOf)))
            return Results.NotFound();
        var cutoff = through is { } requested && requested < asOf ? requested : asOf;
        return Results.Ok(runner.BattleHistory(run.BranchId, battleId, cutoff, Math.Clamp(limit ?? 30, 1, 100)));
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
        var days = runner.BattleHistory(run.BranchId, battle.Id, cutoff, 1);
        var latest = days.Count == 0 ? null : days[0];
        var snapshot = cutoff == run.World.Date;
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
