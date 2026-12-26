using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Consent to independence is evidence about the provisional cabinet, not a
// permanent bonus to the country or a new party's vote share.
internal readonly record struct FoundingMandate(double Approval, double Alignment)
{
    internal static FoundingMandate From(ImmutableArray<Mandate> ballots, ImmutableArray<Constituency> local,
        double satisfaction, RegionalMovement? movement, int joined, int personnel)
    {
        double support = 0, represented = 0, eligible = 0;
        var localTrust = 0d;
        foreach (var district in local)
        {
            eligible += district.Eligible;
            localTrust += district.Eligible * (district.LocalSupport ?? district.Authority);
        }
        var services = Math.Clamp(satisfaction - 8, 0, 100);
        var trust = eligible > 0 ? localTrust / eligible : services;
        var approval = .55 * services + .45 * trust;
        if (!ballots.IsDefaultOrEmpty)
        {
            var potential = 0d;
            foreach (var ballot in ballots)
            {
                var constituency = local.FirstOrDefault(c => c.Id == ballot.Member);
                var population = constituency?.Eligible ?? Math.Max(1, eligible / ballots.Length);
                var votes = population * Math.Clamp(ballot.Turnout / 100, 0, 1);
                support += votes * ballot.Support;
                represented += votes;
                potential += population;
            }
            if (represented > 0)
                approval += .75 * (represented / potential) * (support / represented - approval);
        }
        else if (movement != null)
        {
            // Territorial control by itself does not confer public support.
            var confidence = movement.Phase == "Insurgency" ? .32 : movement.PeaceYear > 0 ? .62 : .48;
            approval += confidence * (movement.Support - approval);
        }
        return new(Math.Clamp(approval, 0, 100), personnel > 0 ? Math.Clamp((double)joined / personnel, 0, 1) : 0);
    }

    internal static double ApprovalTarget(double normal, double founding, DateOnly since, DateOnly date)
    {
        var months = (date.Year - since.Year) * 12 + date.Month - since.Month;
        return normal + .65 * Math.Clamp(1 - months / 24d, 0, 1) * (founding - normal);
    }
}
