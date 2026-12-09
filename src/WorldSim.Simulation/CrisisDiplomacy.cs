using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class CrisisDiplomacy(HistoricalWorld? history, SecurityDefinition definition)
{
    public static Dictionary<string, double> InvestmentRisk(SecurityState? security)
    {
        var risk = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var dispute in security?.Disputes ?? [])
        {
            if (dispute.PeaceOn is not null || dispute.Escalation is not { IsEmpty: false } reviews) continue;
            var latest = reviews[^1];
            Update(dispute.SideA, latest.ViewedByA.Risk);
            Update(dispute.SideB, latest.ViewedByB.Risk);
        }
        return risk;

        void Update(string country, double assessment)
        {
            var target = Math.Clamp((assessment - 60) / 40, 0, 1) * 0.2;
            if (target > risk.GetValueOrDefault(country)) risk[country] = target;
        }
    }

    public bool IsGuaranteeBoundary(DateOnly date) => (definition.Guarantees ?? [])
        .Any(guarantee => guarantee.Since == date || guarantee.Until == date);

    public DisputeState Review(DisputeState dispute, DateOnly date)
    {
        var reviews = dispute.Escalation ?? [];
        var previous = reviews.IsEmpty ? null : reviews[^1];
        var domestic = dispute.DomesticOpposition is not null;
        var first = Assess(dispute.SideA, dispute.SideB, dispute.AttitudeA, date, previous?.ViewedByA, domestic);
        var second = Assess(dispute.SideB, dispute.SideA, dispute.AttitudeB, date, previous?.ViewedByB, domestic);
        if (previous?.On == date) return dispute;
        if (first.Change == 0 && second.Change == 0 && first.Reason == previous?.ViewedByA.Reason &&
            second.Reason == previous?.ViewedByB.Reason) return dispute;
        return dispute with { Escalation = reviews.Add(new(date, first, second)) };
    }

    private EscalationAssessment Assess(string observer, string counterpart, double attitude, DateOnly date,
        EscalationAssessment? previous, bool domestic)
    {
        var status = domestic ? "Domestic political dispute" : history?.NuclearPolicies.GetValueOrDefault(counterpart)?.PublicStatus;
        var independent = status switch
        {
            "Declared nuclear-weapon state" or "Publicly demonstrated nuclear capability" => 50,
            "Public policy of ambiguity" or "Capability unconfirmed at the opening date" => 18,
            _ => 0
        };
        var guarantee = domestic ? null : (definition.Guarantees ?? []).Where(item => item.Recipient == counterpart &&
            item.Provider != observer && item.Since <= date && (item.Until is null || item.Until > date))
            .MaxBy(item => item.Credibility);
        var guaranteeCost = 50 * (guarantee?.Credibility ?? 0);
        var politicalCost = Math.Max(independent, guaranteeCost);
        var risk = Math.Round(Math.Clamp(-attitude * 0.4 + politicalCost, 0, 100), 2);
        var level = risk >= 82 ? "Critical" : risk >= 60 ? "Serious" : risk >= 30 ? "Elevated" : "Routine";
        var reason = guarantee is not null && guaranteeCost >= independent
            ? $"{guarantee.Title} · explicit assurance · credibility {guarantee.Credibility.ToString("P0", System.Globalization.CultureInfo.InvariantCulture)}"
            : status ?? "Public deterrence information unavailable";
        return new(risk, politicalCost, level, reason, previous is null ? null : Math.Round(risk - previous.Risk, 2));
    }
}
