using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record BlocSummary(string Id, string Name, ImmutableArray<string> Members, ImmutableArray<string> Former,
    double Cohesion, int FractureYears, DateOnly? Dissolved);

internal static class RegionalAgreementViews
{
    internal static IReadOnlyList<BlocSummary>? Summaries(WorldState world, string country) =>
        world.Blocs?.Where(b => b.Members.Contains(country) || b.Former.Contains(country))
            .Select(b => new BlocSummary(b.Id, b.Label, b.Members, b.Former, b.Cohesion, b.FractureYears, b.Dissolved))
            .ToArray();

    // Separate country briefings from the compact thematic map. A mandate to
    // negotiate is not a recorded vote and never counts as membership.
    internal static object[] For(Scenario scenario, WorldState world, string country)
    {
        var rows = new List<object>();
        foreach (var bloc in world.Blocs ?? [])
        {
            var charter = bloc.Treaty;
            var member = bloc.Members.Contains(country);
            var former = bloc.Former.Contains(country);
            var sessions = (charter?.Sessions ?? []).Where(s => s.Opened <= world.Date && s.Reviewed <= world.Date &&
                (member || s.Decisions.Any(d => d.Country == country)))
                .OrderByDescending(s => s.Reviewed).Select(s => new
                {
                    s.Motion,
                    s.Sponsor,
                    s.Opened,
                    s.Reviewed,
                    s.Stage,
                    s.Reason,
                    Parties = s.Decisions.Select(d => d.Country),
                    Votes = s.Stage == "Consultation" || s.Reason is "Mandate changed" or "Treaty dissolved" or "Consultations expired"
                        ? null : s.Decisions.Select(d => new { d.Country, d.Approved, d.Votes, d.Seats })
                }).ToArray();
            if (!member && !former && sessions.Length == 0) continue;
            var active = OrganizationPolicy.Roster(scenario, world, bloc.Id);
            var signed = charter?.Signed <= world.Date;
            var schedule = scenario.History?.Organizations.FirstOrDefault(b => b.Id == bloc.Id && b.EffectiveSince <= world.Date);
            var duty = signed ? new TradePreference(charter!.IndustrialRelief, charter.PrimaryRelief) : schedule?.Preference;
            if (bloc.Id == "ASEAN" && schedule != null)
            {
                var reduction = OrganizationPolicy.AseanReduction(scenario.Start, world.Date.AddMonths(-1));
                duty = new(reduction, reduction / 2);
            }
            rows.Add(new
            {
                bloc.Id,
                Name = bloc.Label,
                bloc.Cohesion,
                bloc.FractureYears,
                Dissolved = bloc.Dissolved <= world.Date && (charter?.New != true || signed) ? bloc.Dissolved : null,
                Former = former,
                Member = member,
                Members = bloc.Members.Where(active.Contains),
                Suspended = bloc.Members.Where(m => !active.Contains(m)),
                Terms = duty == null ? null : new
                {
                    Effective = signed ? charter!.Signed : schedule?.EffectiveSince,
                    duty.IndustrialRelief,
                    duty.PrimaryRelief,
                    LabourAccess = charter?.LabourAccess == true || bloc.Id == "MERCOSUR"
                },
                Sessions = sessions
            });
        }
        return [.. rows];
    }

    internal static object Map(Scenario scenario, WorldState world, string country)
    {
        var economy = new HashSet<string>();
        var defense = new HashSet<string>();
        var talks = new HashSet<string>();
        foreach (var bloc in world.Blocs ?? [])
        {
            if (bloc.Dissolved != null) continue;
            if (bloc.Members.Contains(country))
            {
                var active = OrganizationPolicy.Roster(scenario, world, bloc.Id);
                if (active.Contains(country)) economy.UnionWith(active);
            }
            if (bloc.Treaty?.Pending is { } s && s.Reviewed <= world.Date &&
                s.Decisions.Any(d => d.Country == country)) talks.UnionWith(s.Decisions.Select(d => d.Country));
        }
        foreach (var pact in world.Security?.DefensePacts ?? [])
        {
            if (pact.Since > world.Date || !pact.Members.Contains(country)) continue;
            foreach (var other in pact.Members)
                if (pact.Owes(country, other) || pact.Owes(other, country)) defense.Add(other);
        }
        economy.Remove(country);
        talks.Remove(country);
        return new { world.Date, world.Revision, CountryId = country, Economy = economy, Defense = defense, Talks = talks };
    }
}
