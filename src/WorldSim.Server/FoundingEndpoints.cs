using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class FoundingEndpoints
{
    internal static void MapFounding(this RouteGroupBuilder world, Accounts users)
    {
        var group = world.MapGroup("/states");
        group.MapGet("/public/{polity}", (string id, string polity, DateOnly? date, Worlds worlds) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
            if (run?.World.PlayerStates?.Find(polity) is not { Status: "Founded" } state)
                return Results.NotFound();
            return Results.Ok(GovernmentView.Public(run.World, state));
        });
        var authenticated = group.MapGroup("").RequireAuthorization();
        authenticated.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            return await next(context);
        });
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
                var cities = map.In(region);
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
            var (run, claim, today) = runner.Government(account);
            var policy = db.Rules(id);
            var state = claim?.Order.Branch == run.BranchId && claim.World == id ? run.World.PlayerStates?.Find(claim.StateId) : null;
            return Results.Ok(new
            {
                run.BranchId,
                run.Paused,
                run.World.Date,
                run.World.Revision,
                visitor.Credits,
                policy.Enabled,
                Available = runner.Scenario.StatePriceReference != null,
                Claim = claim,
                Story = state?.Status == "Preparing" ? state.Story : null,
                Cabinet = today != null && state?.Office != null ? GovernmentView.Private(run.World, state, today, runner.Scenario) : null
            });
        });
        authenticated.MapPost("/quote", (string id, StateDraft draft, Worlds worlds, FoundingPlaces map, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            try
            {
                var run = runner.Current;
                var policy = db.Rules(id);
                var market = runner.FoundingMarketFor(run, draft.Region, map.In(draft.Region));
                var quote = market.Quote(draft, policy.Version, map.Names);
                return Results.Ok(new { run.BranchId, run.Paused, run.World.Date, policy.Enabled, Quote = quote, market.Offer });
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
        authenticated.MapPost("/reserve", async (string id, FoundingOrder order, Worlds worlds, ClaimsPrincipal user,
            SqliteAccountStore accounts, TimeProvider clock, FoundingPlaces map, IHubContext<WorldHub> hub) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            if (!Account(user, out var account) || accounts.Visit(account, users.CreditDay(clock.GetUtcNow())) == null)
                return Results.Unauthorized();
            try
            {
                var receipt = runner.ReserveState(account, order, map.In(order.Draft?.Region), map.Names);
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
                var receipt = runner.Govern(account, order);
                await hub.Clients.Group(id).SendAsync("updated", id);
                return Results.Ok(receipt);
            }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).AddEndpointFilter(Accounts.ValidateCsrf);
    }

    private static bool Account(ClaimsPrincipal user, out Guid account) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out account) && account != Guid.Empty;

    private static IResult Conflict(InvalidOperationException e) => Results.Problem(e.Message, statusCode: 409);
}
