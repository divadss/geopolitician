using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class GovernmentView
{
    internal static object? Defence(WorldState world, Scenario scenario, string id, bool executive)
    {
        var state = world.Security!;
        if (state.Defense.FirstOrDefault(f => f.CountryId == id) is not { ActivePersonnel: > 0 } force) return null;
        var country = scenario.At(world).Countries.First(c => c.Id == id);
        var currency = world.Currencies.Single(c => c.Id == country.CurrencyId);
        var control = ArmyFormations.Controllers(state);
        var nuclear = executive ? state.NuclearAffairs?.Countries.GetValueOrDefault(id)?.Doctrine : null;
        return new
        {
            force.ActivePersonnel,
            force.MobilizedPersonnel,
            force.Reserves,
            force.LastCallups,
            force.LastReleases,
            force.ServiceSystem,
            force.Orders,
            force.Command?.Doctrine,
            Nuclear = nuclear == null ? null : new { nuclear.Available, nuclear.Pledged, Alert = force.Sustainment?.Alert ?? 0 },
            Currency = country.CurrencyId,
            Budget = EquipmentMarket.AvailableBudget(force),
            Offers = EquipmentMarket.Offers.Select(e => new
            {
                e.Type,
                Branch = e.Branch.ToString(),
                e.CrewPerUnit,
                Price = e.BasePriceUsdMillions * currency.UnitsPerDollar
            }),
            Sites = force.Composition == null ? null : country.Regions.Where(r => control.GetValueOrDefault(r.Id, id) == id)
                .Select(r => new
                {
                    Region = r.Id,
                    Branches = Enum.GetValues<MilitaryBranch>().Where(b => EquipmentMarket.CanStation(force.Composition, b, r.Id)).Select(b => b.ToString()),
                    Infantry = EquipmentMarket.AvailableCrew(force, CrewSource.Infantry, r.Id),
                    Unallocated = EquipmentMarket.AvailableCrew(force, CrewSource.Unallocated, r.Id)
                }),
            Purchases = (force.EquipmentPurchases ?? []).TakeLast(6).Select(p => new { p.Type, p.Quantity, p.RegionId, p.Status })
        };
    }

    internal static object Public(WorldState world, PlayerState player)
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
            Member = title?.UnitedNations == true,
            player.Diplomacy
        };
    }

    internal static object Private(WorldState world, PlayerState player, OfficeCheckpoint today, Scenario map)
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
            State = Public(world, player),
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
            Balance = player.InOffice ? ProgrammeBalance.Read(map, world, c, frontier) : null,
            Sheets = frontier.Districts.Select(d => d.Region).Concat(frontier.Borders.SelectMany(b => b.Across))
                .Distinct(StringComparer.Ordinal).ToDictionary(id => id, id => ScenarioIndex.For(map).Owners.GetValueOrDefault(id)),
            Proposals = (world.PlayerStates?.Proposals ?? []).Where(p => player.InOffice &&
                leader.GovernmentTerm == c.GovernmentTerm && p.Involves(c.Id) && p.Expires > date),
            Counterparts = world.PlayerStates?.States.Where(p => p.HasExecutive && p.Id != c.Id).Select(p => p.Id),
            Age = leader.Age(date),
            Office = player.InOffice ? office.Checkpoint == null ? office with { Checkpoint = today } : office : office with
            {
                Interests = [],
                Agenda = [.. office.Agenda.Where(a => a.Mandate == leader.Mandate || a.Stage == "enacted")],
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
