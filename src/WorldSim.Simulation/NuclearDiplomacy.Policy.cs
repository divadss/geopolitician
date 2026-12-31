using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // Foreign policy commitments and the ability to uphold them are different facts.
    // The historical catalogue is read only at opening or for a pre-doctrine save.
    private NuclearDoctrine? OpeningDoctrine(string id, CountryState? country = null)
    {
        if (!scenario.GlobalCalibration || !_participants.Contains(id)) return null;
        var historical = scenario.History?.NuclearPolicies.GetValueOrDefault(id);
        if (historical?.Warheads is not { Count: > 0 } estimate) return null;
        var pledge = historical.NoFirstUse;
        var order = country?.Institutions;
        return Distribute(id, new(pledge == null ? "Last resort" : "No first use", pledge?.On ?? scenario.Start,
            estimate.Count, pledge == null ? .65 : .92, pledge?.On,
            Regime: order == null ? null : GovernmentSignature(order), ReviewedOn: order == null ? null : scenario.Start),
            estimate.Count, false);
    }

    private static DoctrineRegime GovernmentSignature(RegimeState regime) =>
        new(regime.Authority, regime.Level, regime.Form, regime.System, regime.Since);

    private static DoctrineRegime GovernmentSignature(InstitutionState institutions) =>
        institutions.Government is { } regime ? GovernmentSignature(regime) :
            new(institutions.Practice.Authority, null, null, null, institutions.Since);

    internal NuclearAffairs Restore(NuclearAffairs? affairs, ImmutableArray<CountryState> countries)
    {
        if (affairs != null && (!scenario.GlobalCalibration || !_participants.Any(id =>
            affairs.Countries.TryGetValue(id, out var item) && item.Doctrine?.Inventory == null))) return affairs;
        var governments = countries.ToDictionary(c => c.Id, StringComparer.Ordinal);
        return affairs == null ? Open(governments) : EnsurePolicies(affairs, governments);
    }

    private NuclearAffairs EnsurePolicies(NuclearAffairs affairs, IReadOnlyDictionary<string, CountryState> governments)
    {
        if (!scenario.GlobalCalibration) return affairs;
        var countries = affairs.Countries;
        foreach (var id in _participants)
        {
            if (!countries.TryGetValue(id, out var item) || item.Doctrine?.Inventory != null ||
                scenario.History?.NuclearPolicies.GetValueOrDefault(id)?.Warheads is not { } estimate) continue;
            var policy = item.Doctrine == null ? OpeningDoctrine(id, governments.GetValueOrDefault(id)) :
                Distribute(id, item.Doctrine, estimate.Count, true);
            countries = countries.SetItem(id, item with { Doctrine = policy });
        }
        return countries == affairs.Countries ? affairs : affairs with { Countries = countries };
    }

    internal static bool HoldsReserve(NuclearAffairs? affairs, string id, bool opening) =>
        affairs?.Countries.GetValueOrDefault(id)?.Doctrine is { } policy ? policy.Available > 0 : opening;

    // Apply each change once, including a change during a long war. A new cabinet
    // alone does not supersede a treaty or amount to a change in political regime.
    internal static (NuclearDoctrine Policy, string? Decision) ReviewDoctrine(NuclearDoctrine prior,
        NuclearPosition position, CountryState government, DateOnly date, bool atWar, double draw, bool changeOnly = false)
    {
        if (government.Institutions is not { HasState: true } institutions) return (prior, null);
        var regime = institutions.Government;
        var signature = GovernmentSignature(institutions);
        var change = prior.Regime != null && prior.Regime != signature;
        var firstReview = prior.Regime == null;
        if (!change && !firstReview && (changeOnly || prior.ReviewedOn >= date)) return (prior, null);
        if (firstReview && changeOnly) return (prior with { Regime = signature }, null);

        var axes = institutions.Practice.Axes;
        var safeguards = Math.Clamp((axes.CivilianControl + axes.ExecutiveChecks + axes.InternationalOpenness) / 300, 0, 1);
        var disrupted = regime?.Authority is RegimeState.Junta or RegimeState.Interim or RegimeState.Occupation or RegimeState.Collapse;
        var adverse = Math.Clamp(.55 * (1 - safeguards) + (disrupted ? .25 : 0) +
            (position.Posture == "Review commitments" ? .16 : 0) + (atWar ? .12 : 0), 0, 1);
        var target = Math.Clamp(.55 + .4 * safeguards + .10 * position.AssuranceConfidence -
            (disrupted ? .24 : 0) - (atWar ? .08 : 0) - (prior.BreachOn != null ? .32 : 0), .1, .97);
        var credibility = prior.Credibility + (changeOnly ? 0 : .035 * (target - prior.Credibility));
        var next = prior with
        {
            Regime = signature,
            RegimeChangedOn = change ? date : prior.RegimeChangedOn,
            Credibility = credibility,
            ReviewedOn = date,
            Memory = changeOnly ? prior.Memory : prior.Memory * .991
        };
        string? decision = null;
        var caretaker = government.Assembly?.Caretaker == true;
        // A public review keeps the pledge in force. Only a government with
        // a mandate may close it, at a later monthly decision, without daily rerolls.
        var completing = !caretaker && prior.ReviewStarted is { } began && date.DayNumber - began.DayNumber >= 90;
        var review = change || !firstReview && (completing || prior.ReviewStarted == null &&
            (position.GovernmentTerm != government.GovernmentTerm || date.Month == 1));
        if (review && government.DeploymentMandate == null && (prior.Reserve > 0 || prior.ReviewStarted != null))
        {
            if (prior.Pledged)
            {
                var revoke = change ? .04 + .36 * adverse : completing ? .04 + .30 * adverse : .001 * adverse;
                var weaken = change ? .22 + .58 * adverse : .008 * adverse;
                if (!caretaker && draw < revoke)
                {
                    decision = "Pledge withdrawn";
                    next = next with
                    {
                        PledgeOn = null,
                        ReviewStarted = null,
                        Credibility = Math.Max(.05, credibility * .45),
                        Posture = "Last resort",
                        Since = date
                    };
                }
                else if (change && caretaker || (change || !completing) && draw < weaken)
                {
                    decision = "Pledge under review";
                    next = next with { ReviewStarted = date, Credibility = Math.Max(.05, credibility * (change ? .53 : .86)) };
                }
                else if (change || completing)
                {
                    decision = "Pledge reaffirmed";
                    next = next with { ReviewStarted = null, Credibility = Math.Min(.97, credibility + .04) };
                }
            }
            else if (!caretaker && !atWar && position.Posture == "Seek agreements" &&
                position.DisarmamentSupport >= 55 && draw < .08 * safeguards)
            {
                decision = "Pledge adopted";
                next = next with { Posture = "No first use", PledgeOn = date, Since = date, Credibility = Math.Max(.6, credibility) };
            }
            else if (change)
            {
                decision = "Doctrine reviewed";
                next = next with { Credibility = disrupted ? credibility * .75 : credibility };
            }
        }

        if (decision is "Pledge adopted" or "Pledge withdrawn" or "Pledge reaffirmed")
            next = next with { Statement = new(date, decision) };
        if (changeOnly) return (next with { InspectionMonths = 0 }, decision);

        // A reciprocal agreement and a sustained domestic mandate are required.
        // An election does not sign it or remove a single reserve unit on its own.
        var inspecting = !atWar && !caretaker && next.Reserve > 0 && next.Inventory is { } stock &&
            stock.Stores.Any(s => !s.Blocked && (s.Available > 0 || s.Sealed > 0 && s.Custody == null)) &&
            next.Pledged && next.ReviewStarted == null &&
            position.Posture == "Seek agreements" && position.DisarmamentSupport >= 65 &&
            position.Treaties.Any(t => t.Id.StartsWith("accord-", StringComparison.Ordinal) && t.Status == "In force");
        var months = inspecting ? prior.InspectionMonths + 1 : 0;
        if (months >= 36)
        {
            var inventory = next.Inventory!;
            var accessible = inventory.Stores.Sum(s => s.Blocked ? 0 : s.Available + (s.Custody == null ? s.Sealed : 0));
            var reduction = Math.Min(accessible, (int)Math.Ceiling(Math.Max(inventory.Opening, next.Reserve) * .05));
            next = Withdraw(next, reduction, date, dismantle: true);
            if (next.Reserve == 0) next = next with { Posture = "Disarmed", Since = date };
            months = 0;
            decision = next.Reserve == 0 ? "Verified disarmament" : "Verified reduction";
        }
        else if (months == 1 && decision == null) decision = "Inspections opened";
        if (next.Sealed > 0 && !atWar && !disrupted && !caretaker && decision == null)
        {
            var released = ReleaseChecked(next, date);
            if (released.Sealed < next.Sealed) decision = "Reserve cleared";
            next = released;
        }
        return (next with { InspectionMonths = months }, decision);
    }

    private static ImmutableArray<NuclearMinute> Record(ImmutableArray<NuclearMinute>? prior, NuclearMinute item)
    {
        // The permanent archive is the event log. Bound the working timeline in every checkpoint.
        var recent = prior ?? [];
        return recent.Length >= 192 ? recent.RemoveRange(0, recent.Length - 191).Add(item) : recent.Add(item);
    }

    internal NuclearAffairs ReviewPolicies(NuclearAffairs affairs, SecurityState state, DateOnly date,
        IEnumerable<CountryState> governments, ImmutableArray<WorldEvent>.Builder events,
        bool changeOnly = false)
    {
        var countries = affairs.Countries;
        var minutes = affairs.Minutes;
        // The current roster may include successors that were absent at opening.
        foreach (var government in governments)
        {
            var id = government.Id;
            if (!countries.TryGetValue(id, out var position) || position.Doctrine is not { } old) continue;
            if (changeOnly && (government.Institutions is not { HasState: true } current ||
                old.Regime == GovernmentSignature(current))) continue;
            // The political calendar first materializes the full regime at the
            // first close. Compare it with the same opening record, so filling
            // in a form of government cannot itself trigger a policy decision.
            if (old.Regime is { Level: null } && government.Institutions?.Government is { } regime &&
                _countries.TryGetValue(id, out var definition))
                old = old with { Regime = GovernmentSignature(RegimeCalendar.Opening(definition, regime.Since)) };
            var atWar = state.Disputes.Any(w => w.WarSince <= date && w.PeaceOn == null && w.Involves(id));
            var (policy, decision) = ReviewDoctrine(old, position, government, date, atWar, Roll(id, "doctrine", date), changeOnly);
            if (ReferenceEquals(position.Doctrine, policy)) continue;
            if (decision != null)
            {
                var key = FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_policy/{id}");
                if (old.Regime != null && old.Regime != policy.Regime) key += "/regime";
                var reason = decision switch
                {
                    "Inspections opened" or "Verified reduction" or "Verified disarmament" => "Arms limitation agreement",
                    _ when old.Regime != null && old.Regime != policy.Regime => "Change of regime",
                    _ => "Government review"
                };
                minutes = Record(minutes, new(key, date, id, null, null, decision, reason));
                events.Add(new(key, "nuclear_policy", date, id, null, decision, reason, null));
            }
            countries = countries.SetItem(id, position with { Doctrine = policy });
        }
        return countries == affairs.Countries ? affairs : affairs with { Countries = countries, Minutes = minutes };
    }
}
