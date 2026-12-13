using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MilitaryGovernance
{
    internal static bool ReviewDue(string country, DateOnly start, DateOnly appointed, DateOnly date)
    {
        // Initial terms are already in progress. Keep each country's review month stable after a reload.
        var offset = (int)(RandomEventCalendar.Sample(0, start, "office-cycle", country) * 48);
        var elapsed = (date.Year - start.Year) * 12 + date.Month - start.Month;
        return elapsed >= 12 + offset && (elapsed - offset) % 12 == 0 &&
            (appointed == start || date >= appointed.AddMonths(46));
    }

    public static DefenseState Advance(DefenseState force, DefenseDefinition definition, CountryState government, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null, bool processAppointments = true)
    {
        if (definition.Governance is not { } policy) return force;
        var prior = force.Governance;
        var (authority, canAuthorize, reason) = Evaluate(policy, prior, government, date);
        var officeholder = policy.Approver == DefenseApprover.Executive
            ? government.ParliamentaryOffices?.HeadOfGovernment.Name ?? government.ExecutiveCycle?.Officeholder.Name
                ?? government.NationalOffice?.Name
            : government.Assembly?.Chamber;
        var current = new MilitaryGovernanceState(authority, prior?.Authority == authority ? prior.Since : date,
            policy.Approver, officeholder, canAuthorize, reason, prior?.Commander ?? policy.OpeningCommander,
            prior?.CommanderSince ?? date, prior?.PendingAppointment);
        if (prior is not null && (prior.Authority != authority || prior.CanAuthorize != canAuthorize))
            Publish("military_authority_changed", "Military authority changes", reason);
        if (!processAppointments) return force with { Governance = current };

        if (current.PendingAppointment is { } pending && pending.EffectiveOn <= date)
        {
            if (canAuthorize)
            {
                current = current with { Commander = pending.Commander, CommanderSince = date, PendingAppointment = null };
                Publish("military_commander_appointed", "Military commander takes office", pending.Commander, pending.Id);
            }
            else
            {
                current = current with { PendingAppointment = null };
                Publish("military_appointment_blocked", "Military appointment does not take effect", reason, pending.Id);
            }
        }
        if (policy.Appointments?.FirstOrDefault(item => item.ProposedOn == date) is { } proposed)
        {
            if (canAuthorize)
            {
                current = current with { PendingAppointment = proposed };
                Publish("military_appointment_approved", "Civil authority approves a military appointment", proposed.Commander, proposed.Id);
            }
            else Publish("military_appointment_blocked", "Military appointment is not approved", reason, proposed.Id);
        }
        return force with { Governance = current };

        void Publish(string type, string title, string explanation, string? proposal = null)
        {
            var id = FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{force.CountryId}");
            events?.Add(new(proposal is null ? id : $"{id}-{proposal}", type, date, force.CountryId, null, title, explanation, null));
        }
    }

    private static (MilitaryAuthority Authority, bool CanAuthorize, string Reason) Evaluate(MilitaryGovernancePolicy policy,
        MilitaryGovernanceState? prior, CountryState government, DateOnly date)
    {
        if (government.Institutions?.HasState == false)
            return (MilitaryAuthority.NoAuthority, false, "No state authority can issue a military mandate.");

        var civilianControl = government.Institutions?.Practice.Axes.CivilianControl ?? 100;
        var supported = government.GovernmentSupport >= policy.MinimumGovernmentSupport;
        var ratified = policy.Approver == DefenseApprover.Executive || HasLegislativeSupport(government.Assembly, date);
        var caretaker = government.Assembly is { Caretaker: true } or { Provisional: true };
        if (policy.AllowTemporaryAdministration)
        {
            var recovering = prior?.Authority is MilitaryAuthority.MilitaryAdministration or MilitaryAuthority.Transition;
            if (recovering || civilianControl <= policy.CrisisCivilianControl && !supported)
            {
                if (civilianControl < policy.RestoredCivilianControl || !supported || !ratified || caretaker)
                    return (MilitaryAuthority.MilitaryAdministration, false, "Civilian authority is unavailable during the constitutional crisis.");
                if (prior?.Authority != MilitaryAuthority.Transition || date.DayNumber - prior.Since.DayNumber < policy.TransitionDays)
                    return (MilitaryAuthority.Transition, false, "A negotiated transition is restoring civilian authority.");
            }
        }
        if (caretaker)
            return (MilitaryAuthority.Caretaker, false, "The caretaker cabinet may maintain existing mandates.");
        if (!supported)
            return (MilitaryAuthority.Civilian, false, "The government lacks sufficient support for new mandates.");
        if (!ratified)
            return (MilitaryAuthority.Civilian, false, "The cabinet and its confidence partners lack a seated legislative majority.");
        return (MilitaryAuthority.Civilian, true, "Civilian institutions can approve new mandates and command appointments.");
    }

    private static bool HasLegislativeSupport(AssemblyState? assembly, DateOnly date)
    {
        if (assembly is not { Cabinet.Count: > 0 }) return false;
        var partners = assembly.Confidence is { } confidence && (confidence.EffectiveOn is null || confidence.EffectiveOn <= date)
            ? confidence.Parties : [];
        var supportingSeats = assembly.Cabinet.Concat(partners).Distinct(StringComparer.Ordinal)
            .Sum(party => assembly.Seats.GetValueOrDefault(party));
        return supportingSeats > assembly.Seats.Values.Sum() / 2;
    }
}
