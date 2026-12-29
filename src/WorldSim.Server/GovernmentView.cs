using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class GovernmentView
{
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
            player.Charter,
            player.OriginalCharter,
            FederalMembers = federation?.Members,
            player.Partition,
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
        var powers = PlayerAuthority.Powers(world, player, c);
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
        return new
        {
            State = Public(world, player),
            Today = today,
            Frontier = StateFrontier.Read(map, world, c.Id),
            Proposals = (world.PlayerStates?.Proposals ?? []).Where(p => player.InOffice &&
                leader.GovernmentTerm == c.GovernmentTerm && p.Involves(c.Id) && p.Expires > date),
            Counterparts = world.PlayerStates?.States.Where(p => p.Status == "Founded" && p.Id != c.Id).Select(p => p.Id),
            Age = leader.Age(date),
            Office = player.InOffice ? office : office with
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
                Ministries = politics?.Ministers.Select(m => new
                {
                    m.Office,
                    m.Party,
                    Name = PoliticalViews.Party(c, null, m.Party),
                    Skill = player.InOffice ? m.Skill : (double?)null,
                    Integrity = player.InOffice ? m.Integrity : (double?)null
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
            Wars = world.Security?.Disputes.Where(w => w.Involves(c.Id) && w.WarSince != null && w.PeaceOn == null)
                .Select(w => new { w.Id, w.SideA, w.SideB, w.WarSince }),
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
