using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class BilateralIssues
{
    private readonly Dictionary<(string Country, string Counterpart), double> _pressure = [];

    private readonly Dictionary<string, RegionalRivalry> _rivalries = [];

    public RegionalRivalry? Rivalry(string a, string b) =>
        _rivalries.Count == 0 ? null : _rivalries.GetValueOrDefault(BilateralDiplomacy.Key(a, b));

    private readonly Dictionary<string, FrontierExposure> _frontiers = [];

    public FrontierExposure? Frontier(string a, string b) =>
        _frontiers.Count == 0 ? null : _frontiers.GetValueOrDefault(BilateralDiplomacy.Key(a, b));

    private readonly Dictionary<string, RegionalIncident> _incidents = [];
    public RegionalIncident? Incident(string a, string b) => _incidents.GetValueOrDefault(BilateralDiplomacy.Key(a, b));
    public string? Focus(string a, string b) => Incident(a, b)?.Region ?? Frontier(a, b)?.Region ?? Rivalry(a, b)?.Region;

    public BilateralIssues(SecurityDefinition definition, SecurityState state, DateOnly date)
    {
        foreach (var f in state.Network?.Exposures ?? [])
        {
            if (f.Incidents == 0 || !state.Disputes.Any(f.War.Matches)) continue;
            var key = BilateralDiplomacy.Key(f.Country, f.Belligerent);
            if (f.Pressure > (_frontiers.GetValueOrDefault(key)?.Pressure ?? 0)) _frontiers[key] = f;
        }
        foreach (var f in _frontiers.Values) Add(f.Country, f.Belligerent, .48 * f.Pressure);
        foreach (var mission in state.WarRelations?.Missions ?? [])
        {
            if (!mission.Delivered || !mission.Proxy || date >= mission.Release) continue;
            var war = state.Disputes.FirstOrDefault(d => (d.ActiveWarId ?? d.Id) == mission.War && d.PeaceOn == null);
            if (war is not { DomesticOpposition: null }) continue;
            var rival = mission.Recipient == war.SideA ? war.SideB : war.SideA;
            Add(rival, mission.Donor, 12);
        }
        foreach (var i in state.Geopolitics?.Incidents ?? [])
        {
            var key = BilateralDiplomacy.Key(i.First, i.Second);
            if (i.Pressure > (_incidents.GetValueOrDefault(key)?.Pressure ?? 0)) _incidents[key] = i;
            Add(i.First, i.Second, i.Pressure);
            if (i.First != i.Second) Add(i.Second, i.First, i.Pressure * .45);
        }
        foreach (var r in state.Geopolitics?.Rivalries ?? [])
        {
            if (r.Pressure <= 0) continue;
            Add(r.Actor, r.Target, r.Pressure);
            if (r.Exposed) Add(r.Target, r.Actor, Math.Min(30, 8 + .5 * r.Pressure));
            var pair = BilateralDiplomacy.Key(r.Actor, r.Target);
            if (r.Pressure > (_rivalries.GetValueOrDefault(pair)?.Pressure ?? 0)) _rivalries[pair] = r;
        }
        foreach (var cut in state.EnergyExportCuts ?? []) Add(cut.Importer, cut.Exporter, cut.Pressure);

        var activeRestrictions = (state.Sanctions ?? []).Where(item => item.ImplementedOn <= date && item.EndedOn is null)
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var restriction in definition.Sanctions ?? [])
        {
            if (!activeRestrictions.Contains(restriction.Id)) continue;
            Add(restriction.Target, restriction.Issuer, 10 + 60 * restriction.RestrictedShare);
            Add(restriction.Issuer, restriction.Target, restriction.RestrictedShare * 15);
        }

        var cases = (definition.TradeCases ?? []).Concat(state.ModeledTradeCases ?? [])
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var progress in state.TradeCases ?? [])
        {
            if (progress.SettledOn <= date || progress.Panel?.ClosedOn <= date ||
                !cases.TryGetValue(progress.CaseId, out var item)) continue;
            var overdue = progress.Panel is { ImplementationDueOn: { } due, ImplementedOn: null } && due < date;
            Add(item.Complainant, item.Respondent, overdue ? 32 : progress.PanelRequestedOn.HasValue ? 12 : 5);
        }
    }

    public double Pressure(string country, string counterpart) => _pressure.GetValueOrDefault((country, counterpart));

    private void Add(string country, string counterpart, double change)
    {
        var direction = (country, counterpart);
        _pressure[direction] = Math.Min(90, _pressure.GetValueOrDefault(direction) + change);
    }
}
