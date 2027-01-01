using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal sealed record ReadCabinet(Guid Branch, string Country, long Mandate, bool Visit = false,
    int? Severity = null, bool? Digest = null, string? Toggle = null, string? Status = null, string? Draft = null);

internal static class FoundingEndpoints
{
    internal static IResult Submission(QueueStatus status) => status.Failure is { } failure
        ? Results.Problem(failure, statusCode: StatusCodes.Status409Conflict)
        : status.Receipt is { } receipt ? Results.Ok(receipt)
        : Results.Json(new { Queued = status.Request, status.Submitted }, statusCode: StatusCodes.Status202Accepted);

    internal static void MapFounding(this RouteGroupBuilder world, Accounts users)
    {
        world.MapGet("/pending/{request:guid}", (string id, Guid request, Worlds worlds, ClaimsPrincipal user, HttpResponse response) =>
        {
            response.Headers.CacheControl = "private, no-store";
            if (!Account(user, out var account)) return Results.Unauthorized();
            return worlds.Find(id)?.Status(account, request) is { } status ? Submission(status) : Results.NotFound();
        }).RequireAuthorization();
        var group = world.MapGroup("/states");
        group.MapGet("/public/{polity}", (string id, string polity, DateOnly? date, Worlds worlds) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
            if (run?.World.PlayerStates?.Find(polity) is not { Status: "Founded" } state)
                return Results.NotFound();
            return Results.Ok(GovernmentView.Public(run.World, state, runner.Scenario));
        });
        var authenticated = group.MapGroup("").RequireAuthorization();
        authenticated.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            return await next(context);
        });
        authenticated.MapPost("/briefing", (string id, ReadCabinet input, ClaimsPrincipal user, Worlds worlds, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            if (!Account(user, out var account)) return Results.Unauthorized();
            var (run, claim, today) = runner.Government(account, out var career);
            var country = career?.Role == GovernmentMarket.Executive ? career.Country : claim?.StateId;
            if (today == null || country == null || input.Branch != run.BranchId || country != input.Country ||
                run.World.PlayerStates?.Find(country)?.Office?.Leader.Mandate != input.Mandate ||
                input.Severity is < 1 or > 3 || input.Toggle?.Length > 120 || input.Draft?.Length > 4096 ||
                input.Status is not (null or "read" or "later" or "done" or "open")) return Results.BadRequest();
            return Results.Ok(db.CabinetVisits(account, run.BranchId, country, input.Mandate, input.Visit ? today : null,
                run.World.Revision, input.Severity, input.Digest, input.Toggle, input.Draft, status: input.Status));
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapGet("/push-key", (string id, Worlds worlds, CabinetPush push) =>
            worlds.Find(id) == null ? Results.NotFound() : Results.Ok(new { push.PublicKey }));
        authenticated.MapPost("/push", (string id, CabinetSubscription input, ClaimsPrincipal user, CabinetPush push) =>
        {
            if (!Account(user, out var account)) return Results.Unauthorized();
            return push.Change(id, account, input) ? Results.Ok(new { input.Enabled }) : Results.BadRequest();
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapGet("/regions", (string id, Worlds worlds) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = runner.Current;
            var candidates = FoundingMarket.Candidates(runner.Scenario, run.World, runner.StateTariff);
            return Results.Ok(new { run.BranchId, Regions = candidates });
        });
        authenticated.MapGet("/offer", (string id, string region, Worlds worlds, FoundingPlaces map, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = runner.Current;
            var policy = db.Rules(id);
            try
            {
                var cities = map.CitiesFor(runner.Scenario.Map, region);
                var market = runner.FoundingMarketFor(run, region, cities);
                return Results.Ok(new { run.BranchId, run.Paused, policy.Version, policy.Enabled, Cities = cities, market.Offer });
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        });
        authenticated.MapGet("/mine", (string id, Worlds worlds, ClaimsPrincipal user, SqliteAccountStore accounts,
            TimeProvider clock, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            if (!Account(user, out var account) || accounts.Visit(account, users.CreditDay(clock.GetUtcNow())) is not { } visitor)
                return Results.Unauthorized();
            var (run, claim, today) = runner.Government(account, out var career);
            var policy = db.Rules(id);
            var state = claim?.Order.Branch == run.BranchId && claim.World == id ? run.World.PlayerStates?.Find(claim.StateId) : null;
            if (today != null && career?.Role == GovernmentMarket.Executive)
                state = run.World.PlayerStates?.Find(career.Country);
            return Results.Ok(new
            {
                run.BranchId,
                run.Paused,
                run.Speed,
                Phase = Math.Min(1d, (double)run.ClockRemainder / SimulationClock.Day),
                run.World.Date,
                run.World.Revision,
                visitor.Credits,
                policy.Enabled,
                Available = runner.Scenario.StatePriceReference != null,
                Claim = claim,
                Career = career,
                Appointment = career is { AvailableOn: null, Role: not "founder" } && career.Branch == run.BranchId
                    ? Appointment(run.World, career, runner.Scenario) : null,
                Story = state?.Status == "Preparing" ? state.Story : null,
                Cabinet = today != null && state?.Office != null ? GovernmentView.Private(run.World, state, today, runner.Scenario,
                    state.InOffice ? runner.CabinetChoices(run.World, state) : null) : null
            });
        });
        authenticated.MapGet("/offices", (string id, Worlds worlds, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = runner.Current;
            var policy = db.Rules(id);
            return Results.Ok(new
            {
                run.BranchId,
                policy.Version,
                Forms = FoundingCatalog.Forms.Select(f => new { f.Id, f.Name, f.Role, f.Authority, f.Limit, f.Mandate, f.Powers }),
                Countries = GovernmentMarket.Offers(runner.Scenario, run.World, runner.StateTariff)
            });
        });
        authenticated.MapPost("/appoint", async (string id, SeatOrder order, Worlds worlds, ClaimsPrincipal user,
            SqliteAccountStore accounts, TimeProvider clock, IHubContext<WorldHub> hub) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            if (!Account(user, out var account) || accounts.Visit(account, users.CreditDay(clock.GetUtcNow())) == null)
                return Results.Unauthorized();
            try
            {
                var receipt = runner.Submit(account, order);
                if (receipt is QueueStatus status) return Submission(status);
                await hub.Clients.Group(id).SendAsync("updated", id);
                return Results.Ok(receipt);
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapPost("/retire", async (string id, CareerExit exit, Worlds worlds, ClaimsPrincipal user,
            IHubContext<WorldHub> hub) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            if (!Account(user, out var account)) return Results.Unauthorized();
            try
            {
                if (runner.Submit(account, exit) is QueueStatus status) return Submission(status);
                await hub.Clients.Group(id).SendAsync("updated", id);
                return Results.Ok(new { Closed = true });
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapPost("/quote", (string id, StateDraft draft, Worlds worlds, FoundingPlaces map, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            try
            {
                var run = runner.Current;
                var policy = db.Rules(id);
                var market = runner.FoundingMarketFor(run, draft.Region, map.CitiesFor(runner.Scenario.Map, draft.Region));
                var quote = market.Quote(draft, policy.Version, map.Names);
                return Results.Ok(new { run.BranchId, run.Paused, run.World.Date, policy.Enabled, Quote = quote, market.Offer });
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapPost("/reserve", async (string id, FoundingOrder order, Worlds worlds, ClaimsPrincipal user,
            SqliteAccountStore accounts, TimeProvider clock, IHubContext<WorldHub> hub) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            if (!Account(user, out var account) || accounts.Visit(account, users.CreditDay(clock.GetUtcNow())) == null)
                return Results.Unauthorized();
            try
            {
                var receipt = runner.Submit(account, order);
                if (receipt is QueueStatus status) return Submission(status);
                await hub.Clients.Group(id).SendAsync("updated", id);
                return Results.Ok(receipt);
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapPost("/report", (string id, IdentityReport report, Worlds worlds, ClaimsPrincipal user) =>
        {
            if (!Account(user, out var account)) return Results.Unauthorized();
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            try
            {
                runner.ReportIdentity(account, report);
                return Results.Ok(new { Submitted = true });
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapGet("/reports", (string id, Worlds worlds, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var branch = runner.Current.BranchId;
            return Results.Ok(new { Branch = branch, Reports = db.Reports(branch) });
        }).RequireAuthorization(Accounts.AdminPolicy);
        authenticated.MapPost("/review", async (string id, IdentityReview review, Worlds worlds, ClaimsPrincipal user,
            IHubContext<WorldHub> hub) =>
        {
            if (!Account(user, out var account)) return Results.Unauthorized();
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            try
            {
                runner.ReviewIdentity(account, review);
                if (review.Decision != "dismiss") await hub.Clients.Group(id).SendAsync("updated", id);
                return Results.Ok(new { Reviewed = true });
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).RequireAuthorization(Accounts.AdminPolicy).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapPost("/orders", async (string id, PlayerOrder order, Worlds worlds, ClaimsPrincipal user,
            IHubContext<WorldHub> hub) =>
        {
            if (!Account(user, out var account)) return Results.Unauthorized();
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            try
            {
                var receipt = runner.Submit(account, order);
                if (receipt is QueueStatus status) return Submission(status);
                await hub.Clients.Group(id).SendAsync("updated", id);
                return Results.Ok(receipt);
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
    }

    private static object Appointment(WorldState world, CareerLink link, Scenario scenario)
    {
        var state = world.PlayerStates!.Find(link.Country)!;
        var office = state.Office!;
        var member = state.Seats!.Value.Single(s => s.Id.ToString("D") == link.Seat);
        var country = world.Countries.First(c => c.Id == state.Id);
        var map = scenario.At(world);
        var definition = map.Countries.First(c => c.Id == state.Id);
        var authorised = PlayerAuthority.Powers(world, state, country, map)
            .Where(a => GovernmentMarket.Allows(member.Role, a.Id) &&
                (member.Role != GovernmentMarket.President || CommandLaw.PresidentialPower(country, a.Id)));
        return new
        {
            state.Name,
            member.Role,
            member.Party,
            member.Since,
            member.Form,
            member.Term,
            Currency = definition.CurrencyId,
            FlagId = state.Status == "Cabinet" ? definition.Flag : null,
            Portfolio = Portfolio.For(member.Role),
            Council = state.InOffice && member.Role is GovernmentMarket.President or "Defence"
                ? GovernmentView.Council(world, country) : null,
            Defence = member.Role == "Defence" ? GovernmentView.Defence(world, scenario, state.Id, false) : null,
            Title = PlayerAuthority.Model(state).Role,
            office.Leader.Mandate,
            country.IncomeTaxRate,
            Settlement = member.Role == "Finance" ? GovernmentView.SettledBudget(country.PublicAccounts) : null,
            Powers = authorised,
            office.Policy,
            Agenda = office.Agenda.Select(m => new { m.Id, m.Action, m.Stage, m.Review, m.Target, m.Option, m.Value, m.Quality, m.Region, m.Plan, m.Cost, m.Counterparty, m.Preparation, m.WarRegions, m.PeaceMode }),
            Minutes = office.Minutes.TakeLast(12).Reverse().Select(m => new { m.On, m.Action, m.Result, m.Reason }),
            Chapters = country.PublicAccounts?.Law.Current.Chapters.Select((line, i) => new { Id = ((BudgetChapter)i).ToString(), line.Total }),
            Opinions = member.Role == "Foreign affairs" ? GovernmentView.Opinions(world, state, map) : null,
            Restrictions = member.Role == "Foreign affairs" ? state.Diplomacy?.Treaties
                .Where(t => t.Kind is "sanctions" or "embargo" && t.InForce(world.Date))
                .Select(t => new { t.Partner, t.Kind, t.Expires }) : null,
            Countries = world.Countries.Where(c => c.Id != state.Id && c.Institutions?.HasState == true &&
                world.Constitution?.Order?.Status(c.Id)?.Lost != true).Select(c => c.Id),
            Wars = world.Security!.Disputes.Where(w => (w.SideA == state.Id || w.SideB == state.Id) &&
                w.WarSince != null && w.PeaceOn == null && w.DomesticOpposition == null)
                .Select(w => new { w.Id, Opponent = w.SideA == state.Id ? w.SideB : w.SideA }),
            Executive = state.HasExecutive,
            Truces = (world.PlayerStates.Proposals ?? []).Where(p => p.Topic == "peace" && p.Region == null &&
                p.Recipient.Country == state.Id && p.Expires > world.Date && member.Role != GovernmentMarket.President && GovernmentMarket.Allows(member.Role, "peace"))
                .Select(p => new { p.Id, p.Clause, p.Dispute, p.Sender.Country, p.Expires }),
            Ministries = (country.Politics?.Ministers ?? []).Select(m => new
            {
                m.Office,
                Party = country.Politics!.MinistryParty(m) is { } p ? PoliticalViews.PartyLabel(p.Name) : "Independent",
                Occupied = state.Seats.Value.Any(s => s.Role == m.Office)
            }),
            Parties = (country.Politics?.Parties ?? []).Where(p => p.Admitted)
                .Select(p => new { p.Id, Name = PoliticalViews.PartyLabel(p.Name) })
        };
    }

    private static bool Account(ClaimsPrincipal user, out Guid account) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out account) && account != Guid.Empty;

    private static IResult Conflict(InvalidOperationException e) => Results.Problem(e.Message, statusCode: 409);
}
