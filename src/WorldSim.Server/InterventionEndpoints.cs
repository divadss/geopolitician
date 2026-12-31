using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class InterventionEndpoints
{
    internal static void MapInterventions(this RouteGroupBuilder world, Accounts users)
    {
        var group = world.MapGroup("/interventions");
        group.MapGet("/outcome", (string id, string eventId, DateOnly? date, Worlds worlds, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
            if (run == null || db.ReadEvent(run.BranchId, eventId, run.World.Revision) is not
                { Type: "player_intervention" } root || root.Date > run.World.Date) return Results.NotFound();
            var definitions = runner.Scenario.At(run.World).Countries.ToDictionary(c => c.Id);
            var consequences = db.Consequences(run.BranchId, root.Id, run.World.Date, run.World.Revision);
            var series = db.Observations(run.BranchId, root.CountryId, run.World.Date, true);
            return Results.Ok(new
            {
                Root = root.Id,
                Through = run.World.Date,
                Events = consequences.Select(e => PoliticalViews.Event(e, definitions.GetValueOrDefault(e.CountryId))),
                Outcomes = HistoricalViews.OutcomeSeries(series, root.Date).Select(o => new
                {
                    o.Published,
                    o.Population,
                    o.RealOutputUsd,
                    o.Employment,
                    o.Support,
                    o.DebtUsd,
                    o.Shortfall
                })
            });
        });
        group.MapGet("/history", (string id, string country, DateOnly? date, int? offset, Worlds worlds, SqliteRunStore db) =>
        {
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Current;
            return run == null ? Results.NotFound() : Results.Ok(db.PlayerEvents(run.BranchId, country, run.World.Date, offset ?? 0, run.World.Revision));
        });
        group.MapGet("", (string id, string country, string? region, Worlds worlds, SqliteRunStore db, ClaimsPrincipal user) =>
        {
            if (!Account(user, out var account)) return Results.Unauthorized();
            if (worlds.Find(id) is not { } runner) return Results.NotFound();
            var run = runner.Current;
            if (run.World.Countries.FirstOrDefault(c => c.Id == country) is not { } nation) return Results.NotFound();
            var scenario = runner.Scenario.At(run.World);
            var policy = db.Rules(id);
            return Results.Ok(new
            {
                run.BranchId,
                run.Paused,
                AccountId = account,
                Policy = policy,
                Protected = PlayerProtection.National(run.World, country) ||
                    region != null && PlayerProtection.Territory(scenario, run.World, region),
                RegionalPrices = region == null ? null : InterventionMarket.RegionalPrices(scenario, run.World, country, region, policy),
                CanSetPolicyRate = InterventionMarket.CanSetPolicyRate(scenario, run.World, country),
                Metrics = InterventionMarket.Catalog.Values.OrderBy(m => m.Group).ThenBy(m => m.Label),
                Targets = InterventionMarket.TransportTargets(scenario, run.World, country),
                Parties = nation.Politics?.Parties.Select(p => new { p.Id, Name = PoliticalViews.PartyLabel(p.Name), Members = p.Organization?.Members ?? 0 }) ?? [],
                Partners = scenario.Countries.Where(c => c.Id != country && !PlayerProtection.National(run.World, c.Id))
                    .Select(c => new { c.Id, c.Name }).OrderBy(c => c.Name)
            });
        }).RequireAuthorization();
        group.MapGet("/receipt/{request:guid}", (string id, Guid request, ClaimsPrincipal user,
            SqliteRunStore db, HttpResponse response) =>
        {
            if (!Account(user, out var account)) return Results.Unauthorized();
            response.Headers.CacheControl = "no-store";
            var receipt = db.Receipt(account, request);
            return Results.Ok(new { Receipt = receipt?.World == id ? receipt : null });
        }).RequireAuthorization();
        group.MapGet("/mine", (ClaimsPrincipal user, SqliteRunStore db, int? offset) =>
            Account(user, out var account) ? Results.Ok(db.Spending(account, offset ?? 0)) : Results.Unauthorized())
            .RequireAuthorization();
        group.MapPost("/policy", (string id, InterventionPolicy policy, Worlds worlds, SqliteRunStore db) =>
        {
            if (worlds.Find(id) == null) return Results.NotFound();
            try { return Results.Ok(db.ChangeRules(id, policy)); }
            catch (InvalidOperationException e) { return Conflict(e); }
        }).RequireAuthorization(Accounts.AdminPolicy).AddEndpointFilter(Accounts.ValidateCsrf);
        foreach (var preview in new[] { true, false })
        {
            group.MapPost(preview ? "/preview" : "", async (string id, InterventionOrder order, Worlds worlds,
                ClaimsPrincipal user, SqliteAccountStore accounts, TimeProvider clock, IHubContext<WorldHub> hub) =>
            {
                if (worlds.Find(id) is not { } runner) return Results.NotFound();
                if (!Account(user, out var account) || !preview && accounts.Visit(account, users.CreditDay(clock.GetUtcNow())) == null)
                    return Results.Unauthorized();
                try
                {
                    var receipt = preview ? runner.Intervene(account, order, true) : runner.Submit(account, order);
                    if (receipt is QueueStatus status) return FoundingEndpoints.Submission(status);
                    if (!preview) await hub.Clients.Group(id).SendAsync("updated", id);
                    return Results.Ok(receipt);
                }
                catch (InvalidOperationException e) { return Conflict(e); }
            }).RequireAuthorization().AddEndpointFilter(Accounts.ValidateCsrf);
        }
    }

    private static bool Account(ClaimsPrincipal user, out Guid account) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out account);
    private static IResult Conflict(InvalidOperationException e) => Results.Problem(e.Message, statusCode: 409);
}
