using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal sealed class Accounts
{
    public const string AdminPolicy = "WorldAdministrator";
    private const string SessionScheme = "WorldSim";
    private const string ProviderClaim = "worldsim:provider";
    private const string SubjectClaim = "worldsim:subject";
    private const string CsrfHeader = "X-WorldSim-CSRF";
    private const string SignInLimit = "AccountSignIn";
    private const string CreditZoneId = "Europe/Prague";
    private static readonly TimeZoneInfo CreditZone = TimeZoneInfo.FindSystemTimeZoneById(CreditZoneId);
    private readonly Dictionary<string, string> _providers = new(StringComparer.Ordinal);
    private readonly string? _adminProvider;
    private readonly string? _adminSubject;
    private readonly bool _development;
    private readonly DateTimeOffset? _testCreditUtc;

    private Accounts(WebApplicationBuilder builder, string databasePath)
    {
        var config = builder.Configuration.GetSection("Accounts");
        _development = builder.Environment.IsDevelopment();
        _adminProvider = config["Administrator:Provider"];
        _adminSubject = config["Administrator:Subject"];
        if (string.IsNullOrWhiteSpace(_adminProvider) != string.IsNullOrWhiteSpace(_adminSubject))
            throw new InvalidOperationException("Set both Accounts:Administrator:Provider and Accounts:Administrator:Subject.");

        var secureCookie = _development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        var directory = new DirectoryInfo(Path.GetFullPath(config["KeyDirectory"] ?? databasePath + ".keys"));
        builder.Services.AddDataProtection().SetApplicationName("Geopolitician").PersistKeysToFileSystem(directory);
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = CsrfHeader;
            options.Cookie.Name = "worldsim.csrf";
            options.Cookie.SecurePolicy = secureCookie;
        });
        var authentication = builder.Services.AddAuthentication(SessionScheme).AddCookie(SessionScheme, options =>
        {
            options.Cookie.Name = "worldsim.session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = secureCookie;
            options.ExpireTimeSpan = TimeSpan.FromDays(14);
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        builder.Services.AddAuthorizationBuilder().AddPolicy(AdminPolicy, policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => IsAdministrator(context.User)));
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(SignInLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 12,
                    Window = TimeSpan.FromMinutes(1)
                }));
        });

        Register("Google", (id, secret) => authentication.AddGoogle(options =>
        {
            Configure(options, "Google", id, secret);
            options.Scope.Remove("email");
        }));
        Register("Facebook", (id, secret) => authentication.AddFacebook(options =>
        {
            Configure(options, "Facebook", id, secret);
            options.Scope.Remove("email");
            options.Fields.Remove("email");
        }));
        Register("Microsoft", (id, secret) => authentication.AddMicrosoftAccount(options =>
            Configure(options, "Microsoft", id, secret)));
        Register("GitHub", (id, secret) => AddProfileProvider("GitHub", id, secret,
            "https://github.com/login/oauth/authorize", "https://github.com/login/oauth/access_token",
            "https://api.github.com/user", "id", "login"));

        if (_development && config["TestProviderUrl"] is { } testProvider)
        {
            if (!Uri.TryCreate(testProvider, UriKind.Absolute, out var address) || !address.IsLoopback ||
                address.Scheme is not ("http" or "https") || address.AbsolutePath != "/" ||
                address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
                throw new InvalidOperationException("Accounts:TestProviderUrl requires a loopback origin.");
            AddProfileProvider("LocalTest", "worldsim-tests", "worldsim-test-fixture",
                new Uri(address, "/authorize").AbsoluteUri, new Uri(address, "/token").AbsoluteUri,
                new Uri(address, "/profile").AbsoluteUri, "sub", "name");
            _providers.Add("LocalTest", "Test provider");
            // Browser runs can span Prague midnight. Only freeze the credit day,
            // leaving sign-in timestamps, cookie lifetimes and world time intact.
            _testCreditUtc = config.GetValue<DateTimeOffset?>("TestCreditUtc")?.ToUniversalTime();
        }

        void Register(string name, Action<string, string> register)
        {
            var clientId = config[$"Providers:{name}:ClientId"];
            var secret = config[$"Providers:{name}:ClientSecret"];
            if (string.IsNullOrWhiteSpace(clientId) && string.IsNullOrWhiteSpace(secret)) return;
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException($"Set both client credentials for {name}.");
            register(clientId, secret);
            _providers.Add(name, name);
        }

        void Configure(OAuthOptions options, string provider, string id, string secret)
        {
            options.ClientId = id;
            options.ClientSecret = secret;
            options.CallbackPath = "/signin-" + provider.ToLowerInvariant();
            options.SignInScheme = SessionScheme;
            options.SaveTokens = false;
            options.CorrelationCookie.SecurePolicy = secureCookie;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.Events.OnTicketReceived = AcceptIdentity;
            options.Events.OnRemoteFailure = context =>
            {
                context.HandleResponse();
                context.Response.Redirect("/?signIn=failed");
                return Task.CompletedTask;
            };
        }

        void AddProfileProvider(string name, string id, string secret, string authorization, string token,
            string profile, string subjectField, string nameField) => authentication.AddOAuth(name, options =>
        {
            Configure(options, name, id, secret);
            options.AuthorizationEndpoint = authorization;
            options.TokenEndpoint = token;
            options.UserInformationEndpoint = profile;
            options.UsePkce = true;
            options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, subjectField);
            options.ClaimActions.MapJsonKey(ClaimTypes.Name, nameField);
            options.Events.OnCreatingTicket = LoadProfile;
        });
    }

    public static Accounts Configure(WebApplicationBuilder builder, string databasePath) => new(builder, databasePath);

    public void Map(RouteGroupBuilder api)
    {
        api.MapGet("/session", Session);
        api.MapGet("/session/sign-in/{provider}", SignIn).RequireRateLimiting(SignInLimit);
        api.MapPost("/session/sign-out", async (HttpContext http) =>
        {
            await http.SignOutAsync(SessionScheme);
            return Results.NoContent();
        }).RequireAuthorization().AddEndpointFilter(ValidateCsrf);
        var directory = api.MapGroup("/admin/accounts").RequireAuthorization(AdminPolicy);
        directory.MapGet("", ListAccounts);
        directory.MapGet("/{accountId:guid}/spending", Spending);
        directory.MapPost("/{accountId:guid}/credits", SetCredits).AddEndpointFilter(ValidateCsrf);
    }

    private bool IsLocalDevelopment(HttpContext http) =>
        _development && http.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);

    private IResult SignIn(string provider, HttpContext http)
    {
        if (!_providers.ContainsKey(provider)) return Results.NotFound();
        if (!http.Request.IsHttps && !IsLocalDevelopment(http))
            return Results.Problem("Sign-in requires HTTPS.", statusCode: StatusCodes.Status400BadRequest);
        return Results.Challenge(new AuthenticationProperties { RedirectUri = "/", IsPersistent = true }, [provider]);
    }

    private IResult Session(HttpContext http, SqliteAccountStore store, TimeProvider clock, IAntiforgery antiforgery)
    {
        http.Response.Headers.CacheControl = "no-store";
        var now = _testCreditUtc ?? clock.GetUtcNow();
        var day = CreditDay(now);
        var account = Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? store.Visit(id, day) : null;
        var csrf = account is null ? null : antiforgery.GetAndStoreTokens(http).RequestToken;
        var nextDay = day.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return Results.Ok(new
        {
            Providers = _providers.Select(item => new { Id = item.Key, Name = item.Value }),
            LocalSignInSetup = _providers.Count == 0 && IsLocalDevelopment(http),
            Account = account,
            IsAdministrator = account is not null && IsAdministrator(http.User),
            CsrfToken = csrf,
            DailyCredits = SqliteAccountStore.DailyCredits,
            CreditTimeZone = CreditZoneId,
            ObservedAt = now,
            NextCreditAt = TimeZoneInfo.ConvertTimeToUtc(nextDay, CreditZone)
        });
    }

    private static IResult ListAccounts(HttpContext http, SqliteAccountStore store, int? offset, string? search)
    {
        const int pageSize = 50;
        var start = offset.GetValueOrDefault();
        if (start < 0 || start > int.MaxValue - pageSize || search?.Length > 120)
            return Results.BadRequest();
        http.Response.Headers.CacheControl = "no-store";
        var page = store.List(start, pageSize + 1, search);
        return Results.Ok(new
        {
            Accounts = page.Take(pageSize),
            NextOffset = page.Count > pageSize ? (int?)(start + pageSize) : null
        });
    }

    private sealed record CreditUpdate(long? ExpectedCredits, long? Credits);

    private static IResult SetCredits(Guid accountId, CreditUpdate update, ClaimsPrincipal user,
        SqliteAccountStore store, TimeProvider clock)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var administrator))
            return Results.Unauthorized();
        if (update.ExpectedCredits is not long expected || expected < 0 ||
            update.Credits is not long credits || credits is < 0 or > SqliteAccountStore.MaxSetCredits)
            return Results.BadRequest();
        var (account, conflict) = store.SetCredits(accountId, administrator, expected, credits, clock.GetUtcNow());
        if (account == null) return Results.NotFound();
        return conflict ? Results.Conflict() : Results.Ok(account);
    }

    private static IResult Spending(Guid accountId, long? before, HttpResponse response, SqliteAccountStore store, Worlds worlds)
    {
        response.Headers.CacheControl = "no-store";
        if (before is <= 0) return Results.BadRequest();
        if (store.History(accountId, before) is not { } page) return Results.NotFound();

        static string Label(string metric) => InterventionMarket.Catalog.GetValueOrDefault(metric)?.Label ?? metric;
        return Results.Ok(new
        {
            page.Account,
            page.NextBefore,
            Payments = page.Payments.Select(payment =>
            {
                var receipt = payment.Receipt;
                var order = receipt.Order;
                // Earlier receipts stored only the region and party identifiers.
                var scenario = worlds.Find(receipt.World)?.Scenario;
                var regionName = receipt.RegionName;
                var partyName = receipt.PartyName;
                if (order.Region != null && regionName == null)
                    regionName = scenario?.Countries.SelectMany(c => c.Regions).FirstOrDefault(r => r.Id == order.Region)?.Name;
                if (order.Party != null && partyName == null)
                    partyName = scenario?.Countries.FirstOrDefault(c => c.Id == order.Country)?.Assembly?.Parties.GetValueOrDefault(order.Party)?.Name;
                return new
                {
                    payment.AppliedAt,
                    payment.Cost,
                    receipt.EventId,
                    receipt.World,
                    receipt.Date,
                    order.Country,
                    order.Region,
                    RegionName = regionName,
                    order.Partner,
                    order.Party,
                    PartyName = partyName,
                    receipt.TargetName,
                    order.Direction,
                    order.Metric,
                    Label = Label(order.Metric),
                    Changes = receipt.Changes.Select(c => new { Label = Label(c.Metric), c.Before, c.After, c.Unit })
                };
            })
        });
    }

    public static async ValueTask<object?> ValidateCsrf(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!http.Request.Headers.ContainsKey(CsrfHeader) ||
            !await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
            return Results.Problem("The session confirmation is missing or expired. Refresh and retry.",
                statusCode: StatusCodes.Status400BadRequest);
        return await next(context);
    }

    internal Guid? Administrator(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && IsAdministrator(user) &&
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty ? id : null;

    private bool IsAdministrator(ClaimsPrincipal user) => !string.IsNullOrWhiteSpace(_adminProvider) &&
        string.Equals(user.FindFirstValue(ProviderClaim), _adminProvider, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(user.FindFirstValue(SubjectClaim), _adminSubject, StringComparison.Ordinal);

    internal DateOnly CreditDay(DateTimeOffset utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_testCreditUtc ?? utc, CreditZone).DateTime);

    private Task AcceptIdentity(TicketReceivedContext context)
    {
        var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 256)
        {
            context.HandleResponse();
            context.Response.Redirect("/?signIn=failed");
            return Task.CompletedTask;
        }
        var provider = context.Scheme.Name;
        var name = context.Principal?.Identity?.Name?.Trim();
        name = string.IsNullOrWhiteSpace(name) ? provider + " account" : name[..Math.Min(name.Length, 120)];
        var services = context.HttpContext.RequestServices;
        var utc = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var id = services.GetRequiredService<SqliteAccountStore>().SignIn(provider, subject, name, utc, CreditDay(utc));
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new(ClaimTypes.NameIdentifier, id.ToString("D", CultureInfo.InvariantCulture)), new(ProviderClaim, provider), new(SubjectClaim, subject)],
            SessionScheme));
        return Task.CompletedTask;
    }

    private static async Task LoadProfile(OAuthCreatingTicketContext context)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
        request.Headers.UserAgent.ParseAdd("Geopolitician/1.0");
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await context.Backchannel.SendAsync(request, context.HttpContext.RequestAborted);
        response.EnsureSuccessStatusCode();
        using var profile = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted));
        context.RunClaimActions(profile.RootElement);
    }
}
