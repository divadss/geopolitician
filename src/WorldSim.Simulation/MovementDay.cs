using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// All formations see the same start-of-day traffic. Reservations are combined before civil settlement.
internal sealed class MovementDay(Scenario scenario, SecurityState state, IReadOnlyDictionary<string, CountryState> countries,
    DateOnly date, CivilTransportState? civil, IReadOnlyDictionary<string, double>? losses)
{
    private readonly Dictionary<string, long> _traffic = state.Defense.SelectMany(force => force.Composition?.Formations ?? [])
        .Where(group => group.Movement is not null).GroupBy(group => group.RegionId)
        .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Personnel));
    public Dictionary<string, (double Share, string Cause)> Reservations { get; } = new();

    private Dictionary<string, DisputeState>? _disputes;
    private HashSet<string>? _closed;

    public bool Open(CivilTerminal? site)
    {
        if (site is null) return true;
        _closed ??= (scenario.Security?.TransportRestrictions ?? [])
            .Where(rule => rule.LostShare >= 1 && rule.From <= date && date < rule.Until &&
                state.Transport?.Actions.Any(action => action.Active && action.Id == rule.Id) == true)
            .Select(rule => rule.TerminalId).ToHashSet(StringComparer.Ordinal);
        return !_closed.Contains(site.Id);
    }

    public double Pace(ArmyFormation group, string next, double latitude, CivilTerminal? terminal, double funding)
    {
        if (!scenario.GlobalCalibration) return 1;
        var winter = Math.Max(0, Math.Cos((date.DayOfYear - 15) * 2 * Math.PI / 365.25) * Math.Sign(latitude));
        // Reproducible regional weather, independent of iteration order and process hash randomization.
        var seed = (uint)date.DayNumber;
        foreach (var ch in next) seed = unchecked(seed * 16777619 ^ ch);
        var weather = 1 - .24 * winter * Math.Min(1, Math.Abs(latitude) / 60) - (seed % 11 == 0 ? .22 : 0);
        var others = Math.Max(0, _traffic.GetValueOrDefault(group.RegionId) - group.Personnel);
        var congestion = 1 / (1 + others / 50_000d + Math.Sqrt(group.Personnel / 100_000d));
        if (terminal is not null)
        {
            var activity = civil?.Terminals.FirstOrDefault(item => item.TerminalId == terminal.Id);
            static double Load(double used, double available) => available > 0 ? used / available : 0;
            var load = activity is null ? 0 : Math.Max(Load(activity.Handled.Passengers, activity.Available.Passengers),
                Math.Max(Load(activity.Handled.Food, activity.Available.Food), Load(activity.Handled.Energy, activity.Available.Energy)));
            congestion *= (1 - .35 * Math.Clamp(load, 0, 1)) * (1 - (losses?.GetValueOrDefault(terminal.RegionId) ?? 0));
        }
        return Math.Clamp(weather * congestion * (.55 + .45 * funding) * (1 - group.Fatigue / 200), .15, 1);
    }

    public int Load(CivilTerminal site, int requested, string cause)
    {
        if (!Open(site) || requested <= 0) return 0;
        var available = Math.Max(0, .25 - Reservations.GetValueOrDefault(site.Id).Share);
        var capacity = site.MonthlyCapacity.Passengers / DateTime.DaysInMonth(date.Year, date.Month);
        if (capacity <= 0 && site.Mode == "port") capacity = 40_000;
        var loaded = (int)Math.Min(requested, Math.Floor(available * capacity));
        Reserve(site, loaded, cause);
        return loaded;
    }

    public void Reserve(CivilTerminal? site, double travelers, string cause)
    {
        if (site is null || travelers <= 0) return;
        var capacity = site.MonthlyCapacity.Passengers / DateTime.DaysInMonth(date.Year, date.Month);
        // Freight-only ports have no passenger count. Estimate shared berth time separately.
        if (capacity <= 0 && site.Mode == "port" && scenario.GlobalCalibration) capacity = 40_000;
        if (capacity <= 0) return;
        var old = Reservations.GetValueOrDefault(site.Id);
        Reservations[site.Id] = (Math.Min(.25, old.Share + travelers / capacity), old.Cause ?? cause);
    }

    public TransitPermit? Permission(string guest, string host, bool returning, TransitPermit? previous)
    {
        if (host == guest || countries.GetValueOrDefault(host)?.Institutions?.HasState == false) return null;
        _disputes ??= state.Disputes.Where(item => item.DomesticOpposition is null && item.PeaceOn is null)
            .OrderByDescending(item => item.WarSince is not null).DistinctBy(item => BilateralDiplomacy.Key(item.SideA, item.SideB))
            .ToDictionary(item => BilateralDiplomacy.Key(item.SideA, item.SideB), StringComparer.Ordinal);
        var dispute = _disputes.GetValueOrDefault(BilateralDiplomacy.Key(guest, host));
        if (dispute?.WarSince is not null) return null;
        var rules = scenario.Security!;
        if ((rules.Sanctions ?? []).Any(rule => rule.Issuer == host && rule.Target == guest &&
            state.Sanctions?.Any(item => item.Id == rule.Id && item.ImplementedOn <= date && item.EndedOn is null) == true)) return null;
        var relationship = rules.OpeningRelationships?.GetValueOrDefault(guest, []).FirstOrDefault(item => item.PartnerId == host);
        var consent = BilateralDiplomacy.Score(guest, host, relationship, dispute, state.DiplomaticRelations).FromSecond;
        if (consent < -15) return null;
        var standing = state.DefensePacts?.Any(p => p.DissolvedOn == null && p.Since <= date &&
            p.Members.Contains(host) && p.Members.Contains(guest)) ??
            scenario.History?.Assurances.Any(t => DefensePact.Covers(t) && t.Since <= date &&
                t.Providers.Contains(host) && t.Recipients.Contains(guest)) == true;
        if (standing) return new(host, "Standing");
        if (previous is not null)
        {
            if (previous.Until <= date || previous.Basis == "Standing") return null;
            return previous.Basis switch
            {
                "Temporary" or "Single journey" when consent >= 30 => previous,
                "Paid" when consent >= 30 && countries[guest].BudgetBalance >= 0 => previous,
                "Humanitarian return" when returning && consent >= 10 => previous,
                _ => null
            };
        }
        DateOnly Expiry(int days) => date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));
        if (consent >= 60) return new(host, "Temporary", Expiry(30));
        if (consent >= 45) return new(host, "Single journey");
        if (consent >= 30 && countries[guest].BudgetBalance >= 0) return new(host, "Paid", Expiry(14));
        return returning && consent >= 10 ? new(host, "Humanitarian return", Expiry(10)) : null;
    }
}

internal sealed class TransitAccess
{
    private readonly Dictionary<string, TransitPermit> _permits = new();
    public HashSet<string> Allowed { get; }
    public TransitAccess(MovementDay day, string country, HashSet<string> stations,
        IReadOnlyDictionary<string, string> owners, IReadOnlyDictionary<string, string> controllers,
        HashSet<string> contested, bool returning, ImmutableArray<TransitPermit>? previous = null)
    {
        Allowed = new(stations, StringComparer.Ordinal);
        var decisions = new Dictionary<string, TransitPermit?>();
        foreach (var (region, host) in owners)
        {
            if (Allowed.Contains(region) || contested.Contains(region) || controllers.GetValueOrDefault(region, host) != host) continue;
            if (!decisions.TryGetValue(host, out var permit))
                decisions[host] = permit = day.Permission(country, host, returning, previous?.FirstOrDefault(item => item.CountryId == host));
            if (permit is null) continue;
            Allowed.Add(region);
            _permits[region] = permit;
        }
    }

    public ImmutableArray<TransitPermit> Used(IEnumerable<string> route) =>
        [.. route.Where(_permits.ContainsKey).Select(region => _permits[region]).DistinctBy(item => item.CountryId)];
    public bool Paid(string region) => _permits.GetValueOrDefault(region)?.Basis == "Paid";
}
