using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record OrganizationAction(string Body, string Country, DateOnly On, string Decision,
    int Yes = 0, int Total = 0, string? Partner = null);

public sealed record OrganizationPolicy(ImmutableArray<OrganizationAction> Actions,
    ImmutableArray<OrganizationAction> Suspensions, DateOnly? AfricanUnion,
    string? EftaPartner, DateOnly? AgreementOn)
{
    public static bool Negotiated(Scenario scenario, string body) =>
        scenario.Id == "world-2000" && !scenario.ReferenceExperiment && body is "WTO" or "IMF" or "IBRD";

    public static VotingBody OpeningSeats(Scenario scenario, VotingBody body) =>
        Negotiated(scenario, body.Id) && body.Seats.Any(s => !s.IsHeld(scenario.Start) || s.Until != null)
        ? body with { Seats = [.. body.Seats.Where(s => s.IsHeld(scenario.Start)).Select(s => s with { Until = null })] }
        : body;

    public static bool Active(string id) => id is not ("APEC" or "SAARC" or "OECD");

    public static HashSet<string> Roster(Scenario scenario, WorldState world, string body)
    {
        if (!Active(body)) return [];
        HashSet<string> ExcludeDissolved(HashSet<string> roster)
        {
            foreach (var government in world.Constitution?.Order?.Governments ?? [])
                if (government.Status == "Dissolved") roster.Remove(government.Id);
            return roster;
        }
        var votes = scenario.Security?.VotingBodies?.FirstOrDefault(b => b.Id == body);
        if (votes != null)
            return ExcludeDissolved([.. OpeningSeats(scenario, votes).EligibleSeats(world.Date,
                world.Security?.Memberships ?? []).Select(s => s.CountryId)]);
        var defense = scenario.History?.Assurances.FirstOrDefault(t => t.Procedure?.Body == body);
        if (defense != null && world.Security?.DefensePacts?.FirstOrDefault(p => p.Id == defense.Source) is { } pact)
            return pact.DissolvedOn != null || pact.Since > world.Date ? [] : ExcludeDissolved([.. pact.Members]);
        var bloc = world.Blocs?.FirstOrDefault(b => b.Id == body);
        if (bloc?.Dissolved != null) return [];
        if (bloc?.Treaty is { New: true } treaty)
            return treaty.SignedOn <= world.Date
                ? ExcludeDissolved([.. bloc.Members.Where(id => !Suspended(world, body, id))]) : [];
        var catalog = scenario.History?.Organizations.FirstOrDefault(o => o.Id == body);
        if (catalog == null || catalog.EffectiveSince > world.Date) return [];
        HashSet<string> members = bloc == null
            ? [.. catalog.Members.Where(id => (catalog.Preference == null ||
                world.Europe?.Countries.GetValueOrDefault(id) is not ({ Member: true } or { Stage: EuropeanStage.Former }))
                && !(catalog.MemberSince?.GetValueOrDefault(id) >
                (Negotiated(scenario, body) ? scenario.Start : world.Date))
                && !(catalog.Restrictions?.GetValueOrDefault(id)?.Since <= world.Date))]
            : [.. bloc.Members];
        foreach (var change in world.Security?.Memberships ?? [])
            if (change.BodyId == body && change.EffectiveOn <= world.Date)
            {
                if (change.Status == MembershipStatus.Member) members.Add(change.CountryId);
                else members.Remove(change.CountryId);
            }
        foreach (var action in world.Organizations?.Suspensions ?? [])
            if (action.Body == body && action.On <= world.Date) members.Remove(action.Country);
        return ExcludeDissolved(members);
    }

    public static double AseanReduction(DateOnly start, DateOnly month) =>
        Math.Clamp(.20 + .05 * (month.Year - start.Year), .20, .80);

    public static IEnumerable<OrganizationAction> Remedies(Scenario scenario, WorldState world)
    {
        if (world.Security?.TradeCases is not { Length: > 0 } cases) yield break;
        var members = Roster(scenario, world, "WTO");
        foreach (var dispute in cases)
        {
            if (dispute.SettledOn != null || dispute.Panel is not
                {
                    AdoptedOn: not null, ImplementationDueOn: { } due,
                    ClosedOn: null, ImplementedOn: null
                } panel || due >= world.Date) continue;
            var item = (scenario.Security?.TradeCases ?? []).Concat(world.Security.ModeledTradeCases ?? [])
                .FirstOrDefault(d => d.Id == dispute.CaseId && d.BodyId == "WTO");
            if (item == null || !members.Contains(item.Respondent) || !members.Contains(item.Complainant)) continue;
            yield return panel.Reviews?.LastOrDefault(r => r.ReportedOn <= world.Date)?.Compliant == false
                ? new("WTO", item.Complainant, world.Date, "Authorized retaliation", Partner: item.Respondent)
                : new("WTO", item.Respondent, world.Date, "Compensation", Partner: item.Complainant);
        }
    }

    public static bool LabourAccess(WorldState world, string a, string b) =>
        world.Europe?.LabourAccess(a, b) == true || IslandEconomy.LabourAccess(a, b)
        || Shared(world, "GCC", a, b) || Shared(world, "MERCOSUR", a, b) || RegionalAccess(world, a, b)
        || world.PlayerStates != null && CitizenshipAccess(world, a, b);

    // Rights are reciprocal. An interruption of cross-border work during
    // hostilities does not strip citizenship or terminate the agreement.
    public static bool CitizenshipAccess(WorldState world, string a, string b)
    {
        if (world.PlayerStates == null || a == b) return false;
        foreach (var state in world.PlayerStates.States)
        {
            if (!(state.Id == a && state.Parent == b || state.Id == b && state.Parent == a) ||
                state.Status != "Founded" || state.Diplomacy?.Active("citizenship", state.Parent, world.Date) != true) continue;
            return world.Security?.AtWar(a, b, world.Date) != true &&
                world.Constitution?.Order?.Status(a)?.Lost != true && world.Constitution?.Order?.Status(b)?.Lost != true;
        }
        return false;
    }

    private static bool RegionalAccess(WorldState world, string a, string b)
    {
        foreach (var bloc in world.Blocs ?? [])
            if (bloc is { Dissolved: null, Treaty: { LabourAccess: true } charter } && charter.SignedOn <= world.Date &&
                bloc.Members.Contains(a) && bloc.Members.Contains(b) && world.Security?.AtWar(a, b, world.Date) != true &&
                !Suspended(world, bloc.Id, a) && !Suspended(world, bloc.Id, b)) return true;
        return false;
    }

    private static bool Suspended(WorldState world, string body, string id)
    {
        foreach (var action in world.Organizations?.Suspensions ?? [])
            if (action.Body == body && action.Country == id && action.On <= world.Date) return true;
        return false;
    }

    public static bool Shared(WorldState world, string body, string a, string b)
    {
        foreach (var bloc in world.Blocs ?? [])
        {
            if (bloc.Id != body || bloc.Dissolved != null || !bloc.Members.Contains(a) || !bloc.Members.Contains(b)) continue;
            foreach (var suspension in world.Organizations?.Suspensions ?? [])
                if (suspension.Body == body && suspension.On <= world.Date && (suspension.Country == a || suspension.Country == b)) return false;
            return true;
        }
        return false;
    }
}
