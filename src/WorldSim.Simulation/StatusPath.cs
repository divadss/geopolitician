using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The anchor is the first opportunity to settle, never an effective date.
// The same annual transition is used by the game and by the conditional calibration.
internal sealed record StatusPath(string Id, string Name, string Parent, string Flag, string Kind,
    int FirstYear, double Center, double Spread, double Threshold, double Quorum, double Approval,
    int NegotiationYears = 1, int RatificationYears = 0)
{
    internal static readonly StatusPath[] All =
    [
        new("TLS", "Timor-Leste", "TLS", "tl", "Mandate handover", 2002, 78, 9, 50, 40, .984),
        new("MNE", "Montenegro", "SRB", "me", "Union withdrawal", 2006, 59, 6, 55, 50, .98),
        new("KOS", "Kosovo", "KOS", "xk", "Unilateral declaration", 2008, 84, 9, 50, 40, .84, 2),
        new("SDS", "South Sudan", "SDN", "ss", "Peace referendum", 2011, 89, 8, 50, 60, .70, 6),
        new("BOU", "Bougainville", "PNG", "sim-bou", "Consultative referendum", 2019, 86, 12, 50, 50, .10, 14, 6)
    ];

    // The historical catalogue describes the initial constituencies. In live play
    // negotiations accumulate only during viable years and resume after interruption.
    internal StatusPath Live(int year, ConstitutionalProcess? prior, double identity, double autonomy,
        double representation, double incomeGap, double capacity)
    {
        var years = prior?.Stage is "Suspended" or "Rejected" or "Autonomy" or "Monitoring" ? 0 : prior?.Years ?? 0;
        var support = 34 + .30 * identity + .12 * autonomy + .18 * (50 - representation) + 10 * incomeGap;
        var duration = Kind switch
        {
            "Mandate handover" => 1,
            "Union withdrawal" => 2,
            "Unilateral declaration" => 3,
            "Peace referendum" => 5,
            _ => 6
        };
        var approval = Kind switch
        {
            "Mandate handover" => .88,
            "Consultative referendum" => .24,
            "Peace referendum" => .55,
            "Union withdrawal" => .78,
            _ => .65
        };
        return this with
        {
            FirstYear = year + Math.Max(0, duration - years),
            NegotiationYears = duration,
            Center = Math.Clamp(support, 15, 92),
            Spread = 8,
            Approval = Math.Clamp(approval + capacity * .008 + .002 * (autonomy - 50), .05, .97)
        };
    }

    internal bool Split => Id != Parent;
    internal string? Observer => Kind switch
    {
        "Union withdrawal" => "OSCE",
        "Mandate handover" or "Peace referendum" or "Consultative referendum" or "Unilateral declaration" or "Negotiated settlement" => "UN",
        _ => null
    };

    internal ConstitutionalProcess Step(int seed, DateOnly date, ImmutableArray<string> regions,
        ConstitutionalProcess? prior, double pressure, double capacity, bool conflict, bool viable, bool observersAvailable = true)
    {
        if (prior is { Stage: "Independent" or "Declared" or "Transferred" } || prior?.Updated >= date) return prior!;
        int year = date.Year;
        int ballot = FirstYear;
        if (prior is { Stage: "Rejected" or "Autonomy" })
        {
            if (year < prior.Updated.Year + 8) return prior;
            ballot = year + 2;
        }
        else if (prior?.Stage == "Renewed talks") ballot = year + Math.Max(0, 3 - prior.Years);
        else if (prior?.Stage == "Suspended") ballot = Math.Max(FirstYear, year + 1);
        double Draw(string key) => RandomEventCalendar.Sample(seed, date, "treaty-" + key, Id);
        double support = Math.Clamp(Center + Spread * (2 * Draw("vote") - 1) + pressure, 0, 100);
        double turnout = Math.Clamp(76 + 20 * (Draw("turnout") - .5) + capacity, 0, 100);
        var years = (prior?.Years ?? 0) + 1;
        var consent = true;
        string stage, reason;
        var monitor = year >= FirstYear - NegotiationYears ? Observer : null;
        if (monitor != null && !observersAvailable)
        {
            stage = "Suspended";
            reason = "The monitoring mission could not certify the settlement.";
            consent = false;
            years = 0;
        }
        else if (prior?.Stage == "Consultation" && viable && !conflict)
        {
            var verdict = prior.Mandates[0];
            support = verdict.Support;
            turnout = verdict.Turnout;
            if (years < RatificationYears)
                return prior with { Updated = date, Years = years };
            (stage, reason) = Decide("The national parliament ratified the advisory vote.");
        }
        else if (!viable || conflict)
        {
            stage = "Suspended";
            reason = "Security or administrative conditions prevent the settlement.";
            consent = false;
            years = 0;
        }
        else if (year < ballot - NegotiationYears)
        {
            stage = "Monitoring";
            reason = "Local institutions are preparing for self-government.";
        }
        else if (year < ballot)
        {
            stage = ballot > FirstYear ? "Renewed talks" : Kind == "Peace referendum" ? "Peace agreement" : "Negotiations";
            if (prior?.Stage != stage) years = 1;
            reason = Kind == "Peace referendum" ? "A monitored peace settlement provides autonomy and a vote on status." :
                "Representatives are negotiating a transfer of powers.";
        }
        else if (support < Threshold || turnout < Quorum)
        {
            stage = "Rejected";
            reason = "The agreed majority or turnout was not reached.";
            years = 0;
        }
        else if (RatificationYears > 0)
        {
            stage = "Consultation";
            reason = "The advisory vote requires separate parliamentary ratification.";
            years = 0;
        }
        else (stage, reason) = Decide("The constitutional settlement took effect.");
        return new(Id, Name, Kind, [Parent], regions, stage, years, date,
            [new(Id, support, turnout, consent)], reason, prior?.EventId ?? "")
        { ObserverMission = observersAvailable ? monitor : null };

        (string, string) Decide(string approved)
        {
            var chance = Approval + Math.Clamp(capacity * .002, -.10, .01);
            if (year > FirstYear + RatificationYears) chance *= .13;
            consent = Draw("settlement") < chance;
            if (!consent)
            {
                years = 0;
                return ("Rejected", "The settlement did not secure final approval.");
            }
            return Kind == "Unilateral declaration" ? ("Declared", "The assembly declared independence. Recognition remains contested.")
                : (Split ? "Independent" : "Transferred", approved);
        }
    }
}
