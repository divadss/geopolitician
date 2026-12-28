using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class CrisisDiplomacy(HistoricalWorld? history, SecurityDefinition definition)
{
    public static Dictionary<string, double> InvestmentRisk(SecurityState? security)
    {
        var risk = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var dispute in security?.Disputes ?? [])
        {
            if (dispute.PeaceOn is not null) continue;
            if (dispute.WarSince != null)
            {
                var days = dispute.Chronicle?.Days ?? 0;
                var quiet = dispute.Chronicle?.QuietDays ?? 0;
                var stress = Math.Clamp(.025 + .0007 * days - .0006 * quiet, .005, .15);
                foreach (var member in dispute.Members())
                {
                    var direct = dispute.Chronicle?.Participants?.Contains(member.CountryId) == true;
                    Update(member.CountryId, stress * (direct ? .8 : .25));
                }
            }
            if (dispute.Escalation is not { IsEmpty: false } reviews) continue;
            var latest = reviews[^1];
            if (dispute.Campaign != null)
            {
                var history = dispute.Chronicle;
                var pressure = history?.FirstContact == null ? .025 :
                    Math.Clamp(.06 + .001 * (history?.Days ?? 0) - .001 * (history?.QuietDays ?? 0), .025, .16);
                Update(dispute.SideA, pressure);
                Update(dispute.SideB, pressure);
                continue;
            }
            if (dispute is { WarSince: not null, DomesticOpposition: null, Battles.IsEmpty: true } &&
                dispute.Chronicle?.FirstContact == null)
            {
                // Both economies share uncertainty about the declaration. No physical
                // losses are implied. Scale down the shock over the quiet review period.
                var quiet = dispute.Chronicle?.QuietDays ?? 0;
                var remaining = Math.Clamp(1 - quiet / (double)ConflictEvolution.QuietPeriod, 0, 1);
                var stress = Math.Max(Exposure(latest.ViewedByA.Risk), Exposure(latest.ViewedByB.Risk));
                var common = Math.Min(.05, stress) * remaining;
                Update(dispute.SideA, common);
                Update(dispute.SideB, common);
                continue;
            }
            Update(dispute.SideA, Exposure(latest.ViewedByA.Risk));
            Update(dispute.SideB, Exposure(latest.ViewedByB.Risk));
        }
        return risk;

        static double Exposure(double assessment) => Math.Clamp((assessment - 60) / 40, 0, 1) * 0.2;

        void Update(string country, double target)
        {
            if (target > risk.GetValueOrDefault(country)) risk[country] = target;
        }
    }

    public bool IsGuaranteeBoundary(DateOnly date) => (definition.Guarantees ?? [])
        .Any(guarantee => guarantee.Since == date || guarantee.Until == date);

    public DisputeState ReactToNuclearIncident(DisputeState dispute, string actor, DateOnly date,
        NuclearAffairs? affairs = null, bool breach = false)
    {
        var relationshipLoss = breach ? 40 : 25;
        var updated = dispute.SideA == actor
            ? dispute with { AttitudeB = Math.Max(-100, dispute.AttitudeB - relationshipLoss) }
            : dispute with { AttitudeA = Math.Max(-100, dispute.AttitudeA - relationshipLoss) };
        return Review(updated, date, refreshToday: true, affairs: affairs);
    }

    public DisputeState Review(DisputeState dispute, DateOnly date, bool refreshToday = false, NuclearAffairs? affairs = null)
    {
        var reviews = dispute.Escalation ?? [];
        var previous = reviews.IsEmpty ? null : reviews[^1];
        var domestic = dispute.DomesticOpposition is not null;
        var first = Assess(dispute.SideA, dispute.SideB, dispute.AttitudeA, date, previous?.ViewedByA, domestic, affairs);
        var second = Assess(dispute.SideB, dispute.SideA, dispute.AttitudeB, date, previous?.ViewedByB, domestic, affairs);
        if (previous?.On == date)
            return !refreshToday ? dispute : dispute with
            {
                Escalation = reviews.SetItem(reviews.Length - 1, new(date,
                first with { Change = Difference(first, previous.ViewedByA) },
                second with { Change = Difference(second, previous.ViewedByB) }))
            };
        if (first.Change == 0 && second.Change == 0 && first.Reason == previous?.ViewedByA.Reason &&
            second.Reason == previous?.ViewedByB.Reason) return dispute;
        return dispute with { Escalation = reviews.Add(new(date, first, second)) };

        static double? Difference(EscalationAssessment updated, EscalationAssessment earlier) =>
            earlier.Change is { } change ? Math.Round(change + updated.Risk - earlier.Risk, 2) : null;
    }

    private EscalationAssessment Assess(string observer, string counterpart, double attitude, DateOnly date,
        EscalationAssessment? previous, bool domestic, NuclearAffairs? affairs)
    {
        var status = domestic ? "Domestic political dispute" : history?.NuclearPolicies.GetValueOrDefault(counterpart)?.PublicStatus;
        var independent = status switch
        {
            "Declared nuclear-weapon state" or "Publicly demonstrated nuclear capability" => 50,
            "Public policy of ambiguity" or "Capability unconfirmed at the opening date" => 18,
            _ => 0
        };
        if (!domestic && affairs?.Countries.GetValueOrDefault(counterpart)?.Doctrine is { } policy)
        {
            if (policy.Available == 0) independent = 0;
            else if (independent == 0) independent = 50;
            if (independent == 0) status = policy.Posture == "Disarmed" ? "Disarmed" : "No available reserve";
            else status ??= policy.Posture;
        }
        DeterrenceGuarantee? guarantee = null;
        double confidence = 0;
        if (!domestic)
            foreach (var item in definition.Guarantees ?? [])
            {
                if (item.Recipient != counterpart || item.Provider == observer || item.Since > date || item.Until <= date) continue;
                var weight = item.Credibility * NuclearDiplomacy.AssuranceWeight(affairs, item.Provider);
                if (weight <= confidence) continue;
                confidence = weight;
                guarantee = item;
            }
        var guaranteeCost = 50 * confidence;
        var politicalCost = Math.Max(independent, guaranteeCost);
        var risk = Math.Round(Math.Clamp(-attitude * 0.4 + politicalCost, 0, 100), 2);
        var level = risk >= 82 ? "Critical" : risk >= 60 ? "Serious" : risk >= 30 ? "Elevated" : "Routine";
        var reason = guarantee is not null && guaranteeCost >= independent
            ? $"{guarantee.Title} · explicit assurance · credibility {confidence.ToString("P0", System.Globalization.CultureInfo.InvariantCulture)}"
            : status ?? "Public deterrence information unavailable";
        return new(risk, politicalCost, level, reason, previous is null ? null : Math.Round(risk - previous.Risk, 2));
    }
}
