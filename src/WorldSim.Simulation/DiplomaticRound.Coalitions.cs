using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class DiplomaticRound
{
    // An ally leaving under a legal restriction and a government repudiating
    // a joint commitment have different political costs. Do not penalise a
    // coalition dissolving as part of the common settlement.
    private void ReviewCoalitions()
    {
        if (world.Security is not { } security) return;
        var since = date.AddMonths(-1);
        var assurances = security.WarRelations?.Assurances ?? [];
        foreach (var war in security.Disputes)
        {
            if (war.DomesticOpposition != null || war.WarSince is not { } start || start > date || war.PeaceOn <= since) continue;
            var episode = war.ActiveWarId ?? war.Id;
            foreach (var signatory in war.Partners ?? [])
            {
                if (signatory.LeftOn is not { } departure || departure <= since || departure > date ||
                    war.PeaceOn <= departure || signatory.ExitReason == null ||
                    !desks.TryGetValue(signatory.CountryId, out var partner) ||
                    !desks.TryGetValue(signatory.Ally, out var ally)) continue;
                var pledged = signatory.JointPeace || war.Councils?.Any(c => c.Activated &&
                    c.Decisions.Any(v => v.CountryId == signatory.CountryId && v.Decision == WarCoalition.Military)) == true ||
                    assurances.Any(a => a.Protected == signatory.Ally && a.Sponsor == signatory.CountryId &&
                        a.Against == war.Initiator && a.From <= start && a.Until >= departure);
                var forced = signatory.ConstrainedExit;
                var kind = forced ? "Mandate expired" : pledged ? "Joint defence abandoned" :
                    signatory.ExitReason == "Separate armistice" ? "Separate armistice" : "Coalition withdrawal";
                var cause = FormattableString.Invariant($"{departure:yyyyMMdd}/exit/{episode}/{signatory.CountryId}");
                Note(ally, signatory.CountryId, kind, "Collective defense", forced ? -2 : pledged ? -14 : -5,
                    forced ? 12 : pledged ? 72 : 30, cause, departure);
                partner.Record(forced ? -.5 : pledged ? -6 : -2, pledged && !forced ? false : null);
            }

            // Only a new attack by the named aggressor invokes a guarantee.
            // Silence is not a recorded refusal. A treaty vote already appears
            // in the council ledger and must not be counted a second time.
            foreach (var pledge in assurances)
            {
                if (pledge.From > start || pledge.Until < start || pledge.Against != war.Initiator ||
                    !(war.SideA == pledge.Protected && war.SideB == pledge.Against ||
                      war.SideB == pledge.Protected && war.SideA == pledge.Against) ||
                    !desks.TryGetValue(pledge.Sponsor, out var sponsor) || !desks.TryGetValue(pledge.Protected, out var client) ||
                    war.Councils?.Any(c => c.Activated && c.Decisions.Any(v => v.CountryId == pledge.Sponsor &&
                        v.Decision is WarCoalition.Military or CollectiveDefense.Declined)) == true) continue;

                var joined = war.Partners?.FirstOrDefault(p => p.CountryId == pledge.Sponsor && p.Ally == pledge.Protected);
                var refusal = war.Refusals?.FirstOrDefault(r => r.CountryId == pledge.Sponsor && r.Ally == pledge.Protected);
                var on = joined?.On ?? refusal?.On;
                if (on is not { } response || response <= since || response < start || response > date ||
                    response > pledge.Until || response > war.PeaceOn) continue;
                var constrained = refusal?.Reason is "Conflicting obligations" or "Deployment authorization denied";
                var status = joined != null ? "Guarantee honoured" : constrained ? "Guarantor constrained" : "Guarantee refused";
                var prior = client.Country.Society?.Relations.FirstOrDefault(m => m.Partner == pledge.Sponsor);
                if (prior?.Experiences?.Any(e => e.On >= start && e.Kind == status && e.Topic == "Postwar security assurance") == true)
                    continue;
                var id = FormattableString.Invariant($"{date:yyyyMMdd}/guarantee-response/{episode}/{pledge.Sponsor}");
                events.Add(new(id, "guarantee_response", date, pledge.Protected, null, status,
                    "Postwar security assurance", null, PartnerCountryId: pledge.Sponsor));
                if (joined != null)
                {
                    // Bilateral memory already records the date of entry.
                    sponsor.Record(4, true);
                    continue;
                }
                sponsor.Record(constrained ? -1 : -8, constrained ? null : false);
                Note(client, pledge.Sponsor, status, "Postwar security assurance", constrained ? -3 : -16,
                    constrained ? 12 : 84, id, response);
            }
        }
    }
}
