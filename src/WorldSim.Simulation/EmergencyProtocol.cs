using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class EmergencyProtocol
{
    internal static EmergencyCause? Threat(PoliticalSignals input, RegimeState g, PowerBalance power)
    {
        if (input.Occupied >= .04 || input.Fighting && input.Invader != null) return EmergencyCause.Invasion;
        if (input.Rebellion && input.RebelProgress >= 22) return EmergencyCause.CivilConflict;
        // A censored report may initially mask a local emergency. Persistent
        // starvation or a large affected population eventually breaks through.
        if (input.FoodEmergency >= .10 || input.FoodEmergency > 0 &&
            (input.FoodReported || g.Influence?.Distortion is not > .55))
            return EmergencyCause.FoodShortage;
        if (input.Disaster) return EmergencyCause.Disaster;
        return g.StrikeMonths >= 2 && g.Protest >= 72 && g.SecurityLoyalty < 38 && power.Stability < 32
            ? EmergencyCause.PublicOrder : null;
    }

    internal static EmergencyDeclaration? Review(CountryState c, RegimeState g, PoliticalSignals input,
        DateOnly date, double chance)
    {
        var old = g.Emergency;
        if (g.Suspended || g.Charter == null || c.Politics == null)
            return old is { Ended: null } ? old with { Ended = date, Outcome = EmergencyOutcome.Superseded } : old;
        var life = c.Politics;
        var threat = Threat(input, g, life.Power);
        var instruction = c.Directives?.Term == c.GovernmentTerm ? c.Directives?.Emergency : null;
        if (instruction == "noEmergency")
        {
            if (old is { Ended: null }) return old with { Ended = date, Outcome = EmergencyOutcome.Lifted };
            if (old == null) return null;
            if (threat != null && old.Cause != threat) return null;
        }
        if (old?.Ended is { } ended)
        {
            // A failed renewal cannot be evaded by filing the same declaration
            // again the following month. A distinct threat can still be met.
            if (threat == old.Cause) return old;
            if (threat == null) return ended.AddMonths(3) <= date ? null : old;
            old = null;
        }
        var procedure = g.Charter.Procedure;
        if (old == null)
            return threat == null ? null : new(threat.Value, date, date.AddMonths(procedure.EmergencyTerm));
        if (date < old.Declared) return old;
        if (threat == null)
            return old with { Ended = date, Outcome = EmergencyOutcome.Lifted };
        if (old.Applies(date))
        {
            if (old.Outcome == EmergencyOutcome.Overridden && g.Influence is { Actual.Courts: >= 6, Trust.Courts: >= 50 })
                return old with { Ended = date, Outcome = EmergencyOutcome.Annulled };
            return old.Cause == threat ? old : old with { Cause = threat.Value };
        }
        var expires = date.AddMonths(procedure.EmergencyTerm);
        var exhausted = old.Renewals >= procedure.Renewals || old.Outcome == EmergencyOutcome.Overridden;
        var (votes, seats) = exhausted ? (0, 0) : Renewal(c, g, threat.Value, old.Renewals);
        if (!exhausted && votes > seats / 2)
            return old with
            {
                Cause = threat.Value,
                Expires = expires,
                Renewals = old.Renewals + 1,
                Outcome = EmergencyOutcome.Renewed,
                Votes = votes,
                Seats = seats
            };
        var abuse = life.Direction is { Veto: false } d ? .68 * d.Pressure + .32 * d.Capture : 0;
        var checks = c.Institutions!.Practice.Axes.ExecutiveChecks;
        if (instruction != "lawful" && old.Outcome != EmergencyOutcome.Overridden && checks < 48 && g.SecurityLoyalty > 38 &&
            c.Assembly?.Caretaker != true && Math.Max(abuse, (life.Power.MediaControl - 65) / 75) *
                (1 - checks / 55) > chance)
            return old with
            {
                Cause = threat.Value,
                Expires = expires,
                Outcome = EmergencyOutcome.Overridden,
                Votes = votes,
                Seats = seats
            };
        return old with
        {
            Ended = date,
            Outcome = exhausted ? EmergencyOutcome.TermLimit : EmergencyOutcome.Refused,
            Votes = votes,
            Seats = seats
        };
    }

    private static (int Votes, int Seats) Renewal(CountryState c, RegimeState g, EmergencyCause threat, int count)
    {
        var power = c.Politics!.Power;
        var support = threat switch
        {
            EmergencyCause.Invasion => 73,
            EmergencyCause.FoodShortage or EmergencyCause.Disaster => 69,
            EmergencyCause.CivilConflict => 58,
            _ => 41
        };
        var value = support + .26 * (c.GovernmentSupport - 50) - 6 * count;
        if (g.College is { } college)
            return ((int)Math.Round(college.Delegates.Length * Math.Clamp(.6 * value + .4 * college.Consensus, 0, 100) / 100), college.Delegates.Length);
        if (g.Committee is { } bureau)
            return ((int)Math.Round(bureau.Seats * Math.Clamp(.56 * value + .44 * power.Loyalty, 0, 100) / 100), bureau.Seats);
        if (c.Assembly is not { Provisional: false } chamber)
            return g.Charter!.SovereignExecutive && power.Loyalty > 40 ? (1, 1) : (0, 0);
        var seats = chamber.VotingSize();
        var yes = 0;
        foreach (var (id, number) in chamber.Seats)
        {
            if (PoliticalBallots.Vacant(id)) continue;
            var allied = chamber.Cabinet?.Contains(id) == true || g.GoverningParty == id;
            var party = c.Politics.Parties.FirstOrDefault(p => p.Id == id);
            var position = value + (allied ? 12 : -5) - (threat == EmergencyCause.PublicOrder ?
                .22 * ((party?.Program.Liberties ?? 50) - 40) : 0);
            yes += (int)Math.Round(number * Math.Clamp(.5 + (position - 50) / 43, 0, 1));
        }
        return (yes, seats);
    }

    // Only the requested allocation changes. Appropriation limits, debt, credit,
    // service delivery and actual disbursements still go through normal accounts.
    internal static FiscalPolicy Relief(FiscalPolicy plan, RegimeState? g, DateOnly month)
    {
        if (g is not { Suspended: false, Emergency: { } order } || !order.Applies(month)) return plan;
        if (order.Cause == EmergencyCause.PublicOrder) return plan;
        var food = order.Cause == EmergencyCause.FoodShortage;
        var delivery = 1 - .5 * (g.Influence?.Distortion ?? 0);
        return plan with
        {
            CivilFunding = plan.CivilFunding * (1 + delivery * (food ? .012 : .022)),
            FlexibleTransfers = plan.FlexibleTransfers * (1 + delivery * (food ? .045 : .015))
        };
    }

    internal static bool AwaitBriefing(RegimeState? g, Bill bill, DateOnly date)
    {
        if (g?.Influence == null || bill.Proposed.AddMonths(2) <= date) return false;
        if (g.Emergency?.Applies(date) == true && bill.Title is "Healthcare" or "Social insurance" or "Public investment") return false;
        var authority = g.Influence;
        return authority.Friction > .56 && authority.Capacity < .57 ||
            authority.Distortion > .62 && authority.Capacity < .48;
    }
}
