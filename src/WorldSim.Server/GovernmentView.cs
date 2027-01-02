using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class GovernmentView
{
    private static IEnumerable<object> Sectors(DisputeState war, WarMandate member, DateOnly on)
    {
        foreach (var b in war.Battles)
        {
            if (b.Line is not {} line || line.On != on) continue;
            var left = member.Side == (b.LocalParties?.SideA ?? war.SideA);
            if (!left && member.Side != (b.LocalParties?.SideB ?? war.SideB)) continue;
            var f = left ? line.Left : line.Right;
            var units = f.Report?.Units.Where(u => u.Country == member.Country).ToArray() ?? [];
            var present = units.Length != 0 ? units.Sum(u => u.Present) :
                member.Country == member.Side && !(f.Report?.Units.Length > 0) ? f.Committed : 0;
            if (present == 0 && !units.Any(u => u.Incoming > 0)) continue;
            yield return new
            {
                b.Id, b.RegionId, b.Administrator, line.Phase, present, f.Cohesion, f.Wear, f.LineDays,
                f.Delivery, f.Ammunition, f.Isolation, f.Fatigue, f.Withdrawal, f.Trauma, f.Routes,
                Incoming = units.Sum(u => u.Incoming), Failures = f.Order?.Failures ?? 0,
                Condition = f.Report?.Lots.Where(l => l.Country == member.Country).GroupBy(l => l.Role)
                    .Select(g => new { Role = g.Key, Ready = g.Sum(l => l.Ready), Assigned = g.Sum(l => l.Assigned),
                        Transit = g.Sum(l => l.Transit), Unserviceable = g.Sum(l => l.Unserviceable) })
            };
        }
    }

    private static object? Report(SecurityState security, DisputeState war, WarMandate? member) => member?.Briefing is { } r ? new
    {
        r.On,
        member.Review,
        PublicDeaths = r.Confirmed,
        Assistance = security.WarRelations?.Missions.Where(m => m.Recipient == member.Country && m.War == (war.ActiveWarId ?? war.Id))
            .Select(m => new { m.Donor, m.Delivered, m.Kits, m.Volunteers, m.DefenceOnly, Usable = m.Delivered ? (int)(m.Kits * m.Compatibility) : 0 }).ToArray(),
        member.Wounded,
        member.DiedOfWounds,
        member.Entry.Personnel,
        AnnualOutput = member.Entry.Output * 12,
        member.Support,
        member.Exhaustion,
        member.CivilDeaths,
        SecondaryAim = member.Secondary.Goal,
        Fronts = Sectors(war, member, r.On).ToArray(),
        r.ConfirmedOn,
        r.Reported,
        r.Confirmed,
        r.ContactDays,
        r.Shortages,
        r.Overloaded,
        r.Retreats,
        r.Blackouts,
        r.Advances,
        r.PeakCommitment,
        r.Assessment,
        Limited = member.Limits?.Reached(member) == true || member.Review?.Current.Action is "defend" or "recover" or "contain" or "talks"
    } : null;

    internal static object? Defence(WorldState world, Scenario scenario, string id, bool executive)
    {
        var state = world.Security!;
        if (state.Defense.FirstOrDefault(f => f.CountryId == id) is not { ActivePersonnel: > 0 } force) return null;
        var country = scenario.At(world).Countries.First(c => c.Id == id);
        var currency = world.Currencies.Single(c => c.Id == country.CurrencyId);
        var law = world.Countries.First(c => c.Id == id).PublicAccounts?.Law;
        var control = ArmyFormations.Controllers(state);
        var nuclear = executive ? state.NuclearAffairs?.Countries.GetValueOrDefault(id)?.Doctrine : null;
        return new
        {
            force.ActivePersonnel,
            force.MobilizedPersonnel,
            force.Reserves,
            force.LastCallups,
            force.LastReleases,
            ServiceSystem = force.EffectiveService?.Contains("estimated", StringComparison.OrdinalIgnoreCase) == true
                ? "Reserve call-up" : force.EffectiveService,
            force.Orders,
            force.Command?.Doctrine,
            Nuclear = nuclear == null ? null : new { nuclear.Available, nuclear.Pledged, Alert = force.Sustainment?.Alert ?? 0 },
            Currency = country.CurrencyId,
            Budget = EquipmentMarket.AvailableBudget(force, law),
            Ceiling = EquipmentMarket.MonthlyAuthority(force, law),
            force.LastMonthlySpending,
            force.Readiness,
            Branches = force.Composition?.Services.Select(s => new
            {
                Id = s.Plan.Branch.ToString(),
                s.Plan.Personnel,
                s.Spent
            }),
            Service = force.Service is { } education ? new
            {
                education.Recruits,
                education.Training,
                education.Graduates,
                education.Departures
            } : null,
            Offers = EquipmentMarket.Offers.Select(e => new
            {
                e.Type,
                Branch = e.Branch.ToString(),
                e.CrewPerUnit,
                Price = e.BasePriceUsdMillions * currency.UnitsPerDollar,
                Instalments = scenario.GlobalCalibration ? e.ProductionMonths : e.Instalments,
                Lines = force.Armaments == null ? null : ArmamentFactory.AvailableLines(scenario, world, force, e)
                    .Select(l => new { l.Supplier, l.Plant, l.Grade, l.Foreign, Capacity = l.Capacity * currency.UnitsPerDollar }),
                QualityLimit = EquipmentMarket.QualityLimit(scenario, world, force, e)
            }),
            Sites = force.Composition == null ? null : country.Regions.Where(r => control.GetValueOrDefault(r.Id, id) == id)
                .Select(r => new
                {
                    Region = r.Id,
                    Branches = Enum.GetValues<MilitaryBranch>().Where(b => EquipmentMarket.CanStation(force.Composition, b, r.Id)).Select(b => b.ToString()),
                    Infantry = EquipmentMarket.AvailableCrew(force, CrewSource.Infantry, r.Id),
                    Unallocated = EquipmentMarket.AvailableCrew(force, CrewSource.Unallocated, r.Id)
                }),
            Purchases = (force.EquipmentPurchases ?? []).Where(p => p.Status == ProcurementStatus.Pending)
                .Concat((force.EquipmentPurchases ?? []).Where(p => p.Status != ProcurementStatus.Pending).TakeLast(6))
                .Select(p => new
                {
                    p.Type,
                    p.Quantity,
                    p.RegionId,
                    p.Status,
                    p.MonthlyPayment,
                    Instalments = Math.Max(1, p.Instalments),
                    p.Paid,
                    p.Plant,
                    p.Supplier,
                    p.Held
                })
        };
    }

    internal static object Public(WorldState world, PlayerState player, Scenario scenario)
    {
        var title = world.Constitution?.Order?.Status(player.Id);
        var country = world.Countries.First(c => c.Id == player.Id);
        var current = player.InOffice || player.Office?.Leader.Status == "leave";
        var form = current ? PlayerAuthority.Model(player) : FoundingCatalog.GoverningForm(country.Institutions);
        var federation = world.Constitution?.Federations.FirstOrDefault(x => x.Members.Contains(player.Id));
        return new
        {
            world.Date,
            player.Id,
            player.Parent,
            player.Name,
            player.Region,
            player.Flag,
            player.NameHidden,
            player.FlagHidden,
            player.Effective,
            player.Route,
            player.Story,
            player.Charter,
            player.OriginalCharter,
            FederalMembers = federation?.Members,
            player.Partition,
            player.DebtHandover,
            player.PensionSettlement,
            CitizenshipAccess = OrganizationPolicy.CitizenshipAccess(world, player.Id, player.Parent),
            player.Monetary,
            Gateway = country.EconomyReport != null && country.Development?.Rural is { Gateway: { } port } rural
                ? new { Port = port, rural.TransitAvailability } : null,
            player.Paid,
            player.Late,
            FoundingForm = player.Form,
            Form = form?.Id,
            Role = form?.Role,
            Party = PoliticalViews.OfficeParty(country, null),
            Status = title?.Status,
            DissolvedOn = TerritorialViews.DissolvedOn(title, world.Date),
            Claimant = title?.Claimant,
            Host = title?.Host,
            Member = PlayerAuthority.UnitedNationsMember(world, player, scenario),
            player.Diplomacy
        };
    }

    // Cash by chapter differs from the claims incurred this month. Opening
    // invoices, including transfers of territory, follow FiscalPeriod.Paid.
    internal static object? SettledBudget(PublicAccounts? book)
    {
        if (book == null || book.Months.IsEmpty) return null;
        static object Read(FiscalPeriod period) => new
        {
            period.Last,
            period.Paid,
            Due = period.Charges.Spending,
            Total = period.Charges.Revenue.Total,
            period.Charges.Revenue,
            Chapters = period.Charges.Chapters.Select((line, i) => new
            {
                Id = ((BudgetChapter)i).ToString(),
                Paid = line.Total + period.InheritedDue(i) - (period.Overdue?[i] ?? 0)
            })
        };
        var last = book.Months[^1];
        var prior = book.Months.Length > 1 ? book.Months[^2] : null;
        return new
        {
            Current = Read(last),
            Previous = prior != null && prior.Last.DayNumber + 1 == last.First.DayNumber ? Read(prior) : null
        };
    }

    internal static object? Opinions(WorldState world, PlayerState player, Scenario scenario)
    {
        if (world.Security is not { } security || player.Status is "Dissolved" or "In exile" ||
            player.Diplomacy?.Positions is not { Length: > 0 } partners) return null;
        var read = SecurityViews.OpinionReader(scenario.Security, security, player.Id,
            security.Disputes.Where(d => d.SideA == player.Id || d.SideB == player.Id));
        return partners.ToDictionary(p => p.Country, p =>
        {
            var current = read(p.Country);
            return new { TowardPartner = current.FromFirst, FromPartner = current.FromSecond };
        }, StringComparer.Ordinal);
    }

    private static object Briefing(WorldState world, PlayerState player, CountryState c, IEnumerable<string> districts)
    {
        static double Rate(EconomicReport? report) => report?.Labour is { Workforce: > 0 } labour ?
            100 * labour.Unemployed / labour.Workforce : 0;
        var report = c.EconomyReport;
        var population = Math.Max(1, c.Development?.Observation.Population ?? 0);
        var income = Math.Max(.01, report?.RealPerCapita ?? 0);
        double Distance(CountryState other) =>
            Math.Abs(Math.Log(Math.Max(1, other.Development?.Observation.Population ?? 0) / (double)population)) +
            Math.Abs(Math.Log(Math.Max(.01, other.EconomyReport!.RealPerCapita) / income));
        var regionIds = districts.ToHashSet(StringComparer.Ordinal);
        var series = report?.History.TakeLast(12).ToArray() ?? [];
        static double? Change(double current, double previous) => previous > 0 ? current / previous - 1 : null;
        var government = c.Institutions?.Government;
        return new
        {
            Peers = world.Countries.Where(t => t.Id != c.Id && t.EconomyReport != null && t.Institutions?.HasState == true)
                .OrderBy(Distance).Take(4).Select(t => new
                {
                    t.Id,
                    Growth = t.EconomyReport!.AnnualGrowth,
                    Unemployment = Rate(t.EconomyReport),
                    t.EconomyReport.Inflation,
                    Support = t.GovernmentSupport
                }),
            Affairs = c.PublicAffairs,
            Communities = c.Communities,
            Faith = c.Faith is not { } faith ? null : new
            {
                faith.Law,
                faith.Freedom,
                faith.Tolerance,
                faith.Services,
                faith.Tension,
                faith.Exclusion,
                faith.SchoolInfluence,
                faith.Practice,
                faith.Grants,
                faith.Relations,
                faith.Polarization,
                faith.Refugees,
                faith.Protest,
                Theocracy = c.Institutions?.Government?.Authority == "Theocracy"
            },
            Rural = c.Primary is not { } farm ? null : new
            {
                farm.Stock,
                farm.Balance,
                farm.Protests,
                farm.Emergency,
                farm.FoodImportShare,
                farm.FertiliserImportShare,
                farm.TimberImportShare,
                Policy = c.LandPolicy is { } rural && rural.Term == c.GovernmentTerm &&
                    rural.Mandate == player.Office?.Leader.Mandate ? rural : null,
                HasLicences = (c.PublicAccounts?.Law.Taxes.Concession is { Fleets.Length: > 0 } ||
                    (c.PublicAccounts?.Law.Taxes.Concession == null && c.Primary?.CanLicense == true))
            },
            Materials = c.Progress?.Minerals.Select(m =>
            {
                var policy = c.MineralPolicy.IsDefaultOrEmpty ? null : c.MineralPolicy.FirstOrDefault(d =>
                    d.Mineral == m.Mineral && d.Term == c.GovernmentTerm && d.Mandate == player.Office!.Leader.Mandate);
                var main = m.Deliveries.IsDefaultOrEmpty ? null : m.Deliveries.MaxBy(d => d.Delivered);
                return new
                {
                    m.Mineral,
                    m.Coverage,
                    m.StockDays,
                    m.Critical,
                    m.Dependence,
                    m.Demand,
                    Supplier = main?.Delivered > 0 ? main.Supplier : null,
                    StrategicDays = m.Demand > 0 ? (m.Processing?.StrategicStock ?? 0) * 30 / m.Demand : 0,
                    Target = policy?.TargetDays ?? m.Processing?.TargetDays ?? 0,
                    Quota = policy?.ExportPercent ?? 100,
                    Embargo = policy?.Embargo,
                    Emergency = policy?.EmergencyMandate ?? false,
                    Triggered = m.Processing?.Emergency == true,
                    m.Exported,
                    m.Extracted,
                    Mines = !m.Sites.IsDefaultOrEmpty && m.Sites.Any(s => !s.Occupied && s.Geological > 0),
                    Survey = !m.Sites.IsDefaultOrEmpty && m.Sites.Any(s => !s.Occupied && !s.Finite && s.Geological > s.Economic),
                    Foreign = !m.Sites.IsDefaultOrEmpty && m.Sites.Any(s => !s.Occupied && s.Investor != null),
                    PaidSurvey = policy?.ExplorationUsd > 0,
                    PaidMine = policy?.ExpansionUsd > 0,
                    Takeover = policy?.Takeover == true
                };
            }),
            Commerce = c.EconomyReport?.Merchandise is { } market ? new
            {
                Directive = WorldEngine.ActiveCommerce(c, world),
                Products = market.Products.Select(x => new { x.Id, x.Supplier, x.SupplierShare, x.Days, x.Unmet, x.Target }),
                market.Support,
                market.Approval
            } : null,
            TradingPartners = world.Countries.Where(t => t.Id != c.Id).Select(t => t.Id),
            Growth = report?.AnnualGrowth,
            Inflation = report?.Inflation,
            Unemployment = Rate(report),
            Vacancies = report?.Labour.Vacancies ?? 0,
            Workers = report?.Labour.Workforce ?? 0,
            Drivers = series.Length < 2 || report == null ? null : new
            {
                Energy = Change(series[^1].Energy, series[^2].Energy),
                Harvest = Change(series[^1].Harvest, series[^2].Harvest),
                Inputs = Change(series[^1].ImportedInputs, series[^2].ImportedInputs),
                Employment = series[^1].EmployedPeople - series[^2].EmployedPeople,
                report.Labour.Retrained,
                report.Labour.Automated
            },
            Physical = series.Select(t => t.Real),
            Prices = series.Select(t => t.Prices),
            Jobs = series.Select(t => t.EmployedPeople),
            Factors = report?.Contributions.OrderByDescending(g => Math.Abs(g.Points)).Take(3) ?? Enumerable.Empty<GrowthContribution>(),
            Dates = (player.Diplomacy?.Treaties ?? []).Where(t => t.Expires > world.Date && t.Ended == null)
                .Select(t => new { t.Kind, On = t.Expires, Peer = t.Partner }),
            Pacts = (world.Security?.DefensePacts ?? []).Where(t => t.Members.Contains(c.Id) && t.DissolvedOn == null)
                .Select(t => new { t.Id, t.Members }),
            Districts = world.Regions.Where(r => regionIds.Contains(r.Id)).Select(r => new { r.Id, Support = r.Satisfaction }),
            Electoral = government?.PermitsElections(c) == true,
            Assembly = c.Assembly is { Seats.Count: > 0, Caretaker: false },
            Independent = c.Institutions?.Practice.Axes.ExecutiveChecks >= 40,
            Guarded = c.Institutions?.Practice.Axes.Competition < 55 || government?.Suspended == true,
            Referendum = government?.Charter?.Civic is { RepealOnly: false } ||
                government?.Charter?.Civic == null && c.Institutions?.Statutes?.Referenda == true,
            Dissolution = government?.Charter is { } rules && ConstitutionalProcedure.For(rules).Dissolution is
                DissolutionRule.CabinetAdvice or DissolutionRule.Discretionary,
            Transition = c.Institutions?.Transition != null,
            Groups = (c.Politics?.Power.Blocs ?? []).Select(g => new { Id = g.Name, g.Loyalty, g.Influence })
        };
    }

    internal static object? Council(WorldState world, CountryState country)
    {
        if (world.Security?.Defense.FirstOrDefault(d => d.CountryId == country.Id) is not { } force)
            return null;
        var government = country.Institutions?.Government;
        var law = government?.Charter;
        var staff = CommandLaw.Inspect(country, force, world.Date);
        return new
        {
            Commander = CommandLaw.Commander(country, staff.Emergency?.Permitted == true),
            Constitution = CommandLaw.Profile(country),
            HasForces = force.ActivePersonnel > 0,
            staff.Callup,
            CivilAuthority = force.Governance?.Authority.ToString() ?? (government?.Military == true ? "Military" : "Civilian"),
            CanOrder = force.Governance?.CanAuthorize != false && country.Assembly?.Caretaker != true,
            Countersign = CommandLaw.Countersign(country),
            DefensiveOnly = CommandLaw.DefensiveOnly(country),
            Deployment = law?.Procedure.Deployment.ToString(),
            Chambers = (law?.Articles?.WarChamber ?? WarChamber.Assembly).ToString(),
            PresidentialParty = GovernmentMarket.SeparatePresident(country) ?
                GovernmentMarket.Party(country, GovernmentMarket.President) : null,
            staff.Orders,
            staff.Appointment,
            staff.Planning,
            staff.Professionalism,
            staff.Loyalty,
            staff.Tension,
            staff.Met,
            staff.Advice,
            staff.Response,
            staff.LimitReached,
            staff.Minutes,
            staff.ReportedLosses,
            staff.Emergency,
            Priority = world.Security.Disputes.Where(w => w.Id == staff.Orders.Theatre && w.WarSince == staff.Orders.Episode &&
                w.Involves(country.Id)).Select(w => w.Opposes(country.Id, w.SideB) ? w.SideB : w.SideA).FirstOrDefault(),
            Review = world.Security.Disputes.Where(w => w.Involves(country.Id) && w.WarSince != null && w.PeaceOn == null)
                .SelectMany(w => w.Chronicle?.Strategy?.Members ?? []).Where(m => m.Country == country.Id && m.Left == null)
                .Select(m => new { m.Primary.Goal, m.Consent, Losses = m.Briefing?.Reported })
        };
    }

    internal static object Private(WorldState world, PlayerState player, OfficeCheckpoint today, Scenario map, CabinetOptions? choices = null)
    {
        var c = world.Countries.First(x => x.Id == player.Id);
        var office = player.Office!;
        var leader = office.Leader;
        var date = world.Date;
        var powers = PlayerAuthority.Powers(world, player, c, map.At(world));
        var regime = c.Institutions?.Government;
        var service = player.InOffice && office.IntelligenceStaff > 0 && office.IntelligenceSince <= date &&
            c.GovernmentTerm == leader.GovernmentTerm && regime is { Suspended: false } or { Military: true } ?
            world.Security?.Intelligence?.FirstOrDefault(s => s.CountryId == player.Id && s.Quality > 0 &&
                s.ReviewedOn <= date && s.ReviewedOn >= office.IntelligenceSince) : null;
        var floor = office.IntelligenceSince > leader.Since ? office.IntelligenceSince : leader.Since;
        var board = c.Assembly;
        var politics = c.Politics;
        var law = c.PublicAccounts?.Law;
        var treasury = c.Budget;
        var force = world.Security?.Defense.FirstOrDefault(d => d.CountryId == c.Id);
        var security = world.Security!;
        var areas = (security.Occupations ?? []).Where(o => o.Controller == c.Id || o.Sovereign == c.Id).ToArray();
        var clauses = (security.TerritorialOffers ?? []).Where(x =>
            x.Accepted == true && (x.Proposer == c.Id || x.Recipient == c.Id)).ToArray();
        var frontier = StateFrontier.Read(map, world, c.Id, includeCrossings: true);
        return new
        {
            State = Public(world, player, map),
            Opinions = Opinions(world, player, map.At(world)),
            Points = map.At(world).Countries.First(x => x.Id == player.Id).Regions.Select(r => new { r.Id, r.Latitude, r.Longitude }),
            Meetings = player.Conferences.IsDefault || !player.InOffice ? [] : player.Conferences,
            Briefing = player.InOffice && player.HasExecutive ? Briefing(world, player, c, frontier.Districts.Select(d => d.Region)) : null,
            Reliability = player.Reliability.IsDefault ? [] : player.Reliability,
            Wings = c.Politics?.Parties.FirstOrDefault(p => p.Id == office.Party)?.Organization?.Wings
                .Select(w => new { w.Name, w.Share, w.Loyalty }),
            Council = player.InOffice && player.HasExecutive ? Council(world, c) : null,
            Defence = player.HasExecutive ? Defence(world, map, player.Id, true) : null,
            FlagId = player.Status == "Cabinet" ? map.At(world).Countries.First(x => x.Id == player.Id).Flag : null,
            Currency = map.At(world).Countries.First(x => x.Id == player.Id).CurrencyId,
            Transition = player.Transition == null ? null : new
            {
                player.Transition.Route,
                player.Transition.From,
                player.Transition.To,
                player.Transition.On,
                player.Transition.Incident,
                player.Transition.IncidentOn
            },
            Today = today,
            Frontier = frontier,
            Settlement = c.Settlement,
            Preparations = player.InOffice ? security.Preparations?.Where(p => p.Country == c.Id)
                .Select(p => new { p.Opponent, p.Since, p.Mode, p.Readiness, p.Present, p.Aim.Goal }) : null,
            Alerts = service?.Reports.Where(r => r.On >= floor && r.On <= date && date.DayNumber - r.On.DayNumber < 14 &&
                r.Concerned == c.Id && r.ConfirmedOn == null && r.Observation != null)
                .OrderByDescending(r => r.On).DistinctBy(r => (r.Subject, r.Observation!.Region))
                .Select(r => new
                {
                    r.Subject,
                    r.On,
                    r.Confidence,
                    r.Observation,
                    Sheet = ScenarioIndex.For(map).Owners.GetValueOrDefault(r.Observation!.Region)
                }),
            Campaigns = player.InOffice && powers.Any(p => p.Id == "war") ? CampaignAims.Options(map.At(world), world, c.Id) : null,
            Balance = player.InOffice ? ProgrammeBalance.Read(map, world, c, frontier) : null,
            Sheets = frontier.Districts.Select(d => d.Region).Concat(frontier.Borders.SelectMany(b => b.Across))
                .Distinct(StringComparer.Ordinal).ToDictionary(id => id, id => ScenarioIndex.For(map).Owners.GetValueOrDefault(id)),
            Proposals = (world.PlayerStates?.Proposals ?? []).Where(p => player.InOffice &&
                leader.GovernmentTerm == c.GovernmentTerm && p.Involves(c.Id) && p.Expires > date),
            Choices = choices,
            PublicOrder = player.InOffice && regime != null ? new
            {
                regime.Protest,
                regime.MobilizedMonths,
                Last = c.PublicOrder?.Last,
                Memory = c.PublicOrder?.Memory ?? 0,
                Radicalization = c.PublicOrder?.Radicalization ?? 0,
                Sanctioned = c.PublicOrder?.SanctionsUntil > date,
                Detained = c.PublicOrder?.Districts.Sum(x => x.Detained) ?? 0,
                Curfews = c.PublicOrder?.Districts.Where(x => x.CurfewUntil > date).Select(x => x.Region)
            } : null,
            Safeguards = c.Directives?.Term == c.GovernmentTerm ? c.Directives.Safeguards : null,
            Counterparts = world.PlayerStates?.States.Where(p => p.InOffice && p.HasExecutive && p.Id != c.Id).Select(p => p.Id),
            BankShortfall = c.Banking?.CapitalConstrained == true,
            PeaceLimits = player.InOffice && c.Directives?.Term == c.GovernmentTerm ? c.Directives.Settlement : null,
            StandingActions = WorldEngine.StandingActions,
            Projects = WorldEngine.Projects,
            Blocs = politics?.Power.Blocs.Select(b => new { b.Name, b.Influence, b.Loyalty, b.Ambition }),
            Stability = politics?.Power.Stability,
            Corruption = politics?.Power.Corruption,
            Poll = c.NextElection == DateOnly.MaxValue ? (DateOnly?)null : c.NextElection,
            Indicators = WorldEngine.Indicators,
            Departments = WorldEngine.Departments,
            Deputies = player.Seats?.Where(s => s.Role != GovernmentMarket.Executive).Select(s => new { s.Id, s.Role }),
            Age = leader.Age(date),
            Office = player.InOffice ? office.Checkpoint == null ? office with { Checkpoint = today } : office : office with
            {
                Continuity = null,
                Interests = [],
                Agenda = [.. office.Agenda.Where(a => a.Mandate == leader.Mandate || a.Stage == "enacted")],
                IntelligenceDirected = false,
                IntelligenceStaff = 0,
                IntelligenceSpending = 0,
                IntelligenceSince = null,
                Minutes = [.. office.Minutes.Where(m => m.On <= leader.Since || m.Action is "term" or "leave" or
                    "inherit" or "restore" or "career" or "campaign" or "coalition" or "party" or "join" or "succession" || m.Result == "implemented")]
            },
            Powers = powers,
            Model = PlayerAuthority.Model(player),
            Templates = FoundingCatalog.Forms.Select(f => new { f.Id, f.Name, f.Role, f.Powers, f.Crown }),
            People = new
            {
                LanguageServices = player.InOffice && WorldEngine.LanguageServices(player, c) is { } languages ?
                    new { languages.On, languages.Status } : null,
                Party = office.Party == null ? null : PoliticalViews.Party(c, null, office.Party),
                NextElection = c.NextElection == DateOnly.MaxValue ? (DateOnly?)null : c.NextElection,
                Election = board?.Election,
                Caretaker = board?.Caretaker,
                Coalition = board?.Cabinet,
                Seats = board?.Seats.Values.Sum() ?? 0,
                Upper = politics?.Senate?.Values.Sum() ?? 0,
                Parties = politics?.Parties.Where(p => p.Admitted).Select(p => new
                {
                    p.Id,
                    Name = PoliticalViews.PartyLabel(p.Name),
                    Eligible = PlayerAuthority.OppositionParty(c, p),
                    p.Poll,
                    p.Support,
                    Seats = board?.Seats.GetValueOrDefault(p.Id) ?? 0,
                    Upper = politics.Senate?.GetValueOrDefault(p.Id) ?? 0
                }),
                Ministries = politics?.Ministers.Select(m =>
                {
                    var faction = politics.MinistryParty(m);
                    return new
                    {
                        m.Office,
                        Occupied = player.Seats?.Any(seat => seat.Role == m.Office) == true,
                        Party = faction?.Id ?? "independent",
                        Name = faction != null ? PoliticalViews.PartyLabel(faction.Name) : PoliticalViews.Party(c, null, m.Party),
                        Skill = player.InOffice ? m.Skill : (double?)null,
                        Integrity = player.InOffice ? m.Integrity : (double?)null
                    };
                }),
                Regime = regime?.Authority,
                Regency = regime?.Crown?.Regency.ToString(),
                Heir = regime?.Crown?.Heir != null,
                HeirAge = regime?.Crown?.Heir?.Age,
                HeirSupport = player.InOffice ? regime?.Crown?.Heir?.Support : null,
                Acceded = regime?.Crown?.Acceded,
                Army = force?.ActivePersonnel
            },
            Finances = new
            {
                c.IncomeTaxRate,
                Settlement = SettledBudget(c.PublicAccounts),
                ProgrammeTraining = c.EconomyReport?.Labour.ProgrammeTraining,
                Status = law?.Status,
                Total = law?.Current.Spending,
                Output = law?.ReferenceOutput / 12,
                Chapters = law?.Current.Chapters.Select((m, i) => new { Id = ((BudgetChapter)i).ToString(), m.Total }),
                Cash = treasury?.Cash,
                Held = treasury?.StabilizationFund,
                Arrears = treasury?.PaymentArrears,
                Limit = treasury?.BorrowingLimit,
                Issued = treasury?.NewBorrowing,
                DebtLimit = law?.DebtLimit
            },
            Wars = security.Disputes.Where(w => w.Involves(c.Id) && w.WarSince != null && w.PeaceOn == null)
                .Select(w => new
                {
                    w.Id,
                    w.SideA,
                    w.SideB,
                    w.WarSince,
                    PeaceMode = player.InOffice ? WarTermination.Mode(w, c) : null,
                    Limits = player.InOffice ? w.Chronicle?.Strategy?.Members.FirstOrDefault(m =>
                        m.Country == c.Id && m.Left == null && m.Term == c.GovernmentTerm)?.Limits : null,
                    Briefing = player.InOffice ? Report(security, w, w.Chronicle?.Strategy?.Members.FirstOrDefault(m =>
                        m.Country == c.Id && m.Left == null)) : null,
                    Aim = player.InOffice ? w.Chronicle?.Strategy?.Members.FirstOrDefault(m =>
                        m.Country == c.Id && m.Left == null)?.Primary : null,
                    Truce = (w.SideA == c.Id || w.SideB == c.Id) && CeasefireAccords.CanNegotiate(w, world.Countries) &&
                        CeasefireAccords.CanPropose(security.CeasefireOffers ?? [], w, date),
                    Conference = security.Network?.Agendas.Any(a => a.Convenor == c.Id && a.Wars.Any(x => x.Id == w.Id) &&
                        RegionalConferences.CanConvene(world, a)) == true,
                    Districts = areas.Where(o => o.DisputeId == w.Id && o.CanNegotiate(security) &&
                        security.ContestedControl?.Any(r => r.RegionId == o.RegionId) != true &&
                        security.TerritorialOffers?.Any(t => t.BattleId == o.BattleId && t.SettledOn == null &&
                            t.Accepted != false) != true).Select(o => new { o.RegionId, o.Controller, o.Sovereign, o.Disrupted })
                }),
            AfterAction = player.InOffice ? security.Disputes.Where(w => w.PeaceOn != null && w.Involves(c.Id))
                .OrderByDescending(w => w.PeaceOn).Take(12).Select(w => new
                {
                    w.Id,
                    w.SideA,
                    w.SideB,
                    w.PeaceOn,
                    Briefing = Report(security, w, w.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == c.Id))
                }).Where(x => x.Briefing != null) : null,
            Settlements = clauses.TakeLast(24).Reverse().Select(t => new
            {
                t.RegionId,
                t.Term,
                t.RespondedOn,
                t.SettledOn,
                t.Outcome,
                Effective = t.EffectiveOn,
                Partner = t.Proposer == c.Id ? t.Recipient : t.Proposer
            }),
            Conferences = (security.Network?.Conferences ?? []).Where(m => m.Active && m.Agenda.Parties.Contains(c.Id))
                .Select(m => new
                {
                    m.Id,
                    m.Phase,
                    m.Opened,
                    m.Agenda.Convenor,
                    m.Agenda.Parties,
                    Votes = m.Signatures.Length,
                    Invited = player.InOffice && RegionalConferences.CanVote(world, m, c.Id)
                }),
            Directorate = !player.InOffice || c.GovernmentTerm != leader.GovernmentTerm ? null : new
            {
                Policy = c.Bureau?.Term == c.GovernmentTerm ? c.Bureau.Policy : null,
                Allocation = c.Bureau?.Term == c.GovernmentTerm && office.IntelligenceStaff > 0 ? c.Bureau.Allocation : 0,
                Skills = service != null && c.Bureau?.Reviewed >= floor ? c.Bureau.Skills : null,
                Networks = service == null || c.Bureau?.Reviewed >= floor != true ? [] : c.Bureau!.Networks,
                Digest = service == null ? [] : (c.Bureau?.Digest ?? []).Where(n => n.On >= floor && n.On <= date).ToArray(),
                Cases = (c.Bureau?.Cases ?? []).Where(item => item.On <= date &&
                    (item.Parliamentary || service != null && item.On >= floor)).Select(item => new
                    {
                        item.Id,
                        item.On,
                        item.Kind,
                        item.Region,
                        item.Parliamentary,
                        item.Response,
                        item.Evidence,
                        Domestic = item.Closed <= date && item.Domestic,
                        Finding = item.Closed <= date ? item.Finding : null,
                        Closed = item.Closed <= date ? item.Closed : null
                    })
            },
            Intelligence = service == null ? null : new
            {
                service.ReviewedOn,
                service.Quality,
                Reports = service.Reports.Where(r => r.On >= floor && r.On <= date).OrderByDescending(r => r.On)
                    .Take(40).Select(r => new
                    {
                        r.Subject,
                        r.Concerned,
                        r.Kind,
                        r.On,
                        r.Confidence,
                        Verified = r.ConfirmedOn <= date,
                        Age = date.DayNumber - r.On.DayNumber
                    }),
                Assessments = (service.Assessments ?? []).Where(r => r.Subject != c.Id && r.On >= floor &&
                    !(r.SharedOn > date) && r.ConfidenceAt(date) > 0).OrderByDescending(r => r.On).Take(60)
                    .Select(r => new
                    {
                        r.Subject,
                        r.On,
                        Confidence = r.ConfidenceAt(date),
                        r.Personnel,
                        r.Readiness,
                        r.Stability,
                        r.Conflicting,
                        r.Signal,
                        Age = date.DayNumber - r.On.DayNumber
                    })
            }
        };
    }
}
