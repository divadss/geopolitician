using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void Legislature()
        {
            if (g.Suspended || g.Charter == null || result.Assembly == null ||
                g.NewConstitution && g.PartyTerms == 0)
            {
                if (g.Legislature != null) g = g with { Legislature = null };
                return;
            }
            var previous = g.Legislature;
            var current = LegislativeConsent.Track(result, g, date, Draw("budget compromise"));
            g = g with { Legislature = current };
            if (current.Appropriations != (previous?.Appropriations ?? "Funded"))
                Record(current.Appropriations switch
                {
                    "Funded" => "Regular budget restored",
                    "Shutdown" => "Nonessential services suspended",
                    _ => "Temporary budget in force"
                }, "budget_decision");
            if (current.StalledMonths >= 3 && previous?.StalledMonths < 3)
                Record("Legislative deadlock");
            if (current.StalledMonths == 0 && previous?.StalledMonths >= 3)
                Record("Legislative deadlock ended", "constitutional_change");
            if (current.BudgetMonths > 1 || current.StalledMonths > 3)
            {
                var cost = current.Appropriations == "Shutdown" ? .85 : .22;
                result = result with { GovernmentSupport = Clamp(result.GovernmentSupport - cost) };
                g = g with { Protest = Clamp(g.Protest + cost), Organization = Clamp(g.Organization + .3 * cost) };
            }
            if (g.Charter.Representation?.Presidency?.ConfidenceDissolves == true &&
                LinkedElectionCalendar.ConfidenceLost(result, g, date, Draw("presidential confidence")))
            {
                CallElection(2);
                // The executive and chamber lose their mandates together. A
                // caretaker authority continues until the new popular vote.
                var interim = new IndirectMandate(null, date, result.NextElection, 0, 0, true) { Terms = 0 };
                g = g with { GoverningParty = null, Indirect = interim };
                result = result with
                {
                    NationalOffice = new(null, date),
                    Assembly = result.Assembly! with
                    {
                        Cabinet = [],
                        Confidence = null,
                        ConfidenceLostOn = date,
                        Caretaker = true,
                        OutgoingSince = null
                    }
                };
                Record("Presidency vacated after loss of confidence", "government_lost_confidence");
                return;
            }
            ReviewCharges(current);
            if (decision || current.StalledMonths < 6 || current.Case is { Decided: null } ||
                result.Assembly.Pending != null || result.Assembly.Premier != null || result.Assembly.Nomination != null || result.ElectionCycle?.EarlyElectionCalledOn != null ||
                !LegislativeConsent.MayDissolve(result, date, result.Assembly.ConfidenceLostOn != null) ||
                Draw("dissolution") >= Math.Min(.45, .05 * (current.StalledMonths - 5))) return;
            if (CallElection(2)) Record("Chamber dissolved after deadlock", "constitutional_change");
        }

        private bool CallElection(int months)
        {
            var poll = LegislativeConsent.ElectionDate(date, g.Charter, months);
            if (poll >= result.NextElection) return false;
            events.Add(new(ElectionCalendar.EventId(date, "early_election_called", country.Id),
                "early_election_called", date, country.Id, null, "Early legislative election called",
                FormattableString.Invariant($"The chamber set a poll for {poll:yyyy-MM-dd}."), null));
            result = result with
            {
                NextElection = poll,
                Assembly = g.Charter?.Confidence == true && result.Assembly != null
                    ? CaretakerMandate.Continue(result.Assembly, date) : result.Assembly,
                ElectionCycle = result.ElectionCycle!.Call(date, result.NextElection, g.Charter)
            };
            g = g with
            {
                Legislature = (g.Legislature ?? new(0, 0, "Funded")) with { Dissolved = date },
                Cooldown = Math.Max(9, g.Cooldown)
            };
            return true;
        }

        private void ReviewCharges(LegislativeCrisis current)
        {
            var proc = g.Charter!.Procedure;
            var prior = current.Case;
            if (!proc.Impeachment || g.Level == RegimeState.Closed ||
                prior?.Decided >= date.AddMonths(-18)) return;
            var election = result.ExecutiveCycle;
            var incumbent = g.Presidency?.Since ?? election?.Officeholder.TermStarted ?? g.Indirect?.Since;
            var party = g.Charter.Executive == ExecutiveModel.Presidential
                ? InstitutionalReview.Cabinet(result, g) : InstitutionalReview.President(result, g);
            var active = prior is { Decided: null };
            void Publish(ImpeachmentCase motion, string label)
            {
                g = g with { Legislature = current with { Case = motion } };
                Record(label, "constitutional_change");
            }
            if (active && (incumbent == null || prior!.Party != party || incumbent > prior.Filed))
            {
                Publish(prior! with { Status = "Lapsed", Decided = date }, "Proceedings lapsed after change of office");
                return;
            }
            if (incumbent == null || election?.Officeholder.Acting == true || g.Presidency?.Acting == true ||
                election is { Runoff: not null } or { PendingTransition: not null }) return;
            var recent = g.LastFraud >= date.AddMonths(-9);
            var capture = country.Politics!.Direction?.Capture ?? 0;
            var severity = Math.Clamp((power.Corruption - 60) / 40 + (recent ? .5 : 0) + .6 * capture +
                (g.Emergency is { Outcome: EmergencyOutcome.Overridden, Ended: null } ? .64 : 0) +
                Math.Max(0, g.Protest - 50) / 80, 0, 1);
            if (!active && (severity < .35 || Axes.ExecutiveChecks < 25 ||
                Draw("constitutional complaint") >= .012 * severity + .002 * Math.Min(6, current.StalledMonths))) return;

            var chamber = result.Assembly!;
            var upper = country.Politics.Senate;
            var trial = active && prior!.Status == "Indicted";
            var chamberVotes = trial && upper?.Count > 0 ? upper : chamber.Seats;
            var size = 0;
            var yes = 0;
            foreach (var (id, seats) in chamberVotes)
            {
                if (PoliticalBallots.Vacant(id)) continue;
                size += seats;
                var ally = id == party || country.Politics.PresidentialPact?.Partners.Contains(id) == true;
                var loyalty = ally ? .05 : .55;
                var share = Math.Clamp(loyalty + .38 * severity + .27 * (50 - power.Approval) / 50 +
                    .25 * (Draw("defection/" + id) - .5), 0, 1);
                yes += (int)Math.Round(seats * share);
            }
            if (size == 0) return;
            if (!active)
            {
                if (yes * 3 >= size)
                    Publish(new(date, party, (int)Math.Round(100 * severity), yes, size / 2 + 1, "Filed"),
                        "Impeachment motion filed");
                return;
            }
            var required = trial ? (2 * size + 2) / 3 : size / 2 + 1;
            var convicted = trial && yes >= required && Draw("constitutional court") <
                Math.Clamp(.25 + .44 * prior!.Charges / 100 + .31 * Axes.ExecutiveChecks / 100, .15, .95);
            var outcome = prior! with
            {
                Votes = yes,
                Required = required,
                Status = convicted ? "Removed" : trial ? "Acquitted" : yes >= required ? "Indicted" : "Rejected",
                Decided = trial || yes < required ? date : null
            };
            Publish(outcome, outcome.Status switch
            {
                "Indicted" => "Impeachment charges approved",
                "Removed" => "Head of state removed from office",
                "Acquitted" => "Impeachment trial ended in acquittal",
                _ => "Impeachment motion rejected"
            });
            if (!convicted) return;
            // Do not invoke the death path. A former holder can remain politically active.
            var directlyRules = g.Charter.Executive == ExecutiveModel.Presidential;
            if (election != null)
                result = result with
                {
                    ExecutiveCycle = election with
                    {
                        Officeholder = new(null, date, 0, Acting: true),
                        NextElection = election.NextElection < date.AddMonths(3) ? election.NextElection : date.AddMonths(3)
                    }
                };
            if (g.Presidency is { } office)
                g = g with
                {
                    Presidency = office with
                    {
                        Since = date,
                        Terms = 0,
                        Acting = true,
                        Next = office.Next < date.AddMonths(3) ? office.Next : date.AddMonths(3)
                    }
                };
            if (g.Indirect is { } former)
            {
                var next = g.Charter.Representation?.Presidency == null ? date.AddMonths(1) :
                    result.Assembly?.Nomination?.Due ?? result.NextElection;
                g = g with { Indirect = former with { Party = null, Since = date, Next = next, Acting = true, Terms = 0 } };
                if (g.Charter.Representation?.Presidency != null && result.Assembly != null)
                    result = result with { Assembly = result.Assembly with { Cabinet = [], Confidence = null } };
            }
            if (directlyRules || g.Charter.Executive == ExecutiveModel.AssemblyPresident)
            {
                g = g with { GoverningParty = null };
                result = result with { GovernmentTerm = result.GovernmentTerm + 1, NationalOffice = new(null, date) };
            }
            g = g with { Cooldown = 6, Resilience = Clamp(g.Resilience + 2) };
            decision = true;
        }
    }
}
