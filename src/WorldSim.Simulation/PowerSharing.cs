using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PowerSharing
{
    internal static PowerSharingRules? Rules(ConstitutionalRules? charter) =>
        charter?.Sharing ?? (charter?.Head == HeadSelection.Collective ? Standard : null);
    private static readonly PowerSharingRules Standard = new(Members: 7, RotationMonths: 12);

    internal static CollectivePresidency Elect(PowerSharingRules law, CollectivePresidency? prior,
        PoliticalLife life, AssemblyState? chamber, bool directory, DateOnly date)
    {
        var elected = prior?.Elected ?? law.Since ?? date;
        var due = prior?.Vote ?? elected.AddMonths(law.TermMonths);
        if (date >= due) elected = date;
        var rotation = law.RotationMonths;
        var appoint = prior == null || date >= due || prior.Delegates.Length != law.Members ||
            chamber?.Election > prior.Elected && !law.Direct && directory;
        var delegates = prior?.Delegates ?? [];
        if (appoint)
        {
            if (prior != null) elected = date;
            due = elected.AddMonths(law.TermMonths);
            var active = life.Parties.Where(p => p.Admitted).OrderByDescending(p =>
                law.Direct ? p.Support : chamber?.Seats.GetValueOrDefault(p.Id) ?? 0)
                .ThenByDescending(p => p.Credibility).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
            var seats = ImmutableArray.CreateBuilder<CollectiveSeat>(law.Members);
            for (var i = 0; i < law.Members; i++)
            {
                var group = law.Groups is { } constituencies ? constituencies[i] : null;
                var list = group != null ? active.FirstOrDefault(p => group.Lists.Contains(p.Id)) :
                    directory && i < life.Ministers.Length ? active.FirstOrDefault(p => p.Name == life.Ministers[i].Party) :
                    active.Length == 0 ? null : active[i % active.Length];
                seats.Add(new(list?.Id, group?.Id));
            }
            delegates = seats.MoveToImmutable();
        }
        var chairSince = prior?.ChairSince ?? elected;
        var chair = (prior?.Chair ?? 0) % law.Members;
        if (rotation > 0)
        {
            var elapsed = (date.Year - chairSince.Year) * 12 + date.Month - chairSince.Month;
            if (date.Day < chairSince.Day) elapsed--;
            var count = Math.Max(0, elapsed / rotation);
            chair = (chair + count) % law.Members;
            chairSince = chairSince.AddMonths(count * rotation);
        }
        else chairSince = elected;
        var consensus = prior?.Consensus ?? 65;
        if (appoint || date.Month == 1)
        {
            double gap = 0;
            var pairs = 0;
            for (var i = 0; i < delegates.Length; i++)
            {
                var a = life.Parties.FirstOrDefault(p => p.Id == delegates[i].Party);
                if (a == null) continue;
                for (var j = 0; j < i; j++)
                {
                    var b = life.Parties.FirstOrDefault(p => p.Id == delegates[j].Party);
                    if (b == null) continue;
                    gap += a.Program.Distance(b.Program);
                    pairs++;
                }
            }
            consensus = Math.Clamp(.5 * life.Trust + 47 - gap / Math.Max(1, pairs), 0, 100);
        }
        if (!appoint && prior != null && prior.ChairSince == chairSince && prior.Consensus == consensus) return prior;
        return new(elected, due, chairSince, chair, delegates, consensus);
    }

    internal static CandidateReview Screen(ImmutableArray<PoliticalParty> parties, DateOnly on,
        DateOnly vote, PoliticalAxes axes, PowerBalance power, Func<string, double> draw)
    {
        var excluded = ImmutableArray.CreateBuilder<string>();
        var strongest = default(PoliticalParty);
        var eligible = 0;
        var leastContested = double.MaxValue;
        foreach (var list in parties)
        {
            if (!list.Admitted) continue;
            eligible++;
            var distance = Math.Max(0, list.Program.Secularism - axes.Secularity) +
                .65 * Math.Max(0, list.Program.Liberties - axes.CivilLiberties);
            var challenge = distance * .009 + (power.Loyalty - list.Loyalty) * .0035 +
                (50 - axes.ExecutiveChecks) * .001;
            if (challenge < leastContested)
            {
                strongest = list;
                leastContested = challenge;
            }
            if (draw("vetting/" + list.Id) < Math.Clamp(challenge, 0, .92))
                excluded.Add(list.Id);
        }
        // A heavily screened election can be uncontested, but it still
        // requires a valid list. Existing representatives keep their seats.
        if (eligible == excluded.Count && strongest != null) excluded.Remove(strongest.Id);
        return new(on, vote.AddMonths(2), excluded.ToImmutable());
    }

    internal static string? Alliance(ConstitutionalRules? law, string? ticket)
    {
        if (ticket == null || law?.Sharing?.Alliances is not { } alliances) return ticket;
        foreach (var group in alliances)
            if (group.Lists.Contains(ticket)) return group.Id;
        return ticket;
    }

    internal static bool Protected(string title) => title is "Constitution" or "Executive powers" or "Electoral safeguards" or
        "Regional powers" or "Regional autonomy" or "Collective defence mandate";

    internal static string? ObjectingGroup(PowerSharingRules law, AssemblyState chamber, Bill bill,
        IReadOnlyDictionary<string, int> votes)
    {
        if (!law.VitalInterest || law.Groups is not { } groups || !Protected(bill.Title)) return null;
        foreach (var group in groups)
        {
            var represented = 0;
            var yes = 0;
            foreach (var id in group.Lists)
            {
                represented += chamber.Seats.GetValueOrDefault(id);
                yes += votes.GetValueOrDefault(id);
            }
            // A qualified objection needs an actual mandate. An unfilled
            // seat or an affiliation without representation cannot block a bill.
            if (represented > 0 && 3 * yes <= represented) return group.Id;
        }
        return null;
    }

    internal static bool ConsultChiefs(PowerSharingRules rules, string title) =>
        rules.Chiefs != ChiefsRole.None &&
        (Protected(title) || title is "Housing" or "Education" or "Public investment");

    internal static ImmutableArray<Minister> Distribute(PowerSharingRules law, ImmutableArray<Minister> ministers,
        AssemblyState? chamber, ImmutableArray<PoliticalParty> parties)
    {
        if (ministers.IsEmpty) return ministers;
        ImmutableArray<GuaranteedGroup> groups = law.BalancedCabinet ? law.Groups ?? [] : [];
        var minimum = law.CabinetThreshold;
        if (groups.IsEmpty && (minimum <= 0 || chamber == null)) return ministers;
        var occupied = chamber == null ? 0 : PoliticalBallots.Occupied(chamber);
        PoliticalParty[] guaranteed = minimum == 0 || occupied == 0 ? [] : parties.Where(p => p.Admitted &&
            100 * chamber!.Seats.GetValueOrDefault(p.Id) >= minimum * occupied)
            .OrderByDescending(p => chamber!.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        var count = Math.Max(5, Math.Max(ministers.Length, guaranteed.Length));
        if (!groups.IsEmpty) count = (count + groups.Length - 1) / groups.Length * groups.Length;
        if (count == ministers.Length)
        {
            var valid = true;
            for (var i = 0; i < count; i++)
            {
                if (ministers[i].Community != (groups.IsEmpty ? null : groups[i % groups.Length].Id) ||
                    i < guaranteed.Length && ministers[i].Party != guaranteed[i].Name)
                {
                    valid = false;
                    break;
                }
            }
            if (valid) return ministers;
        }
        var slots = ministers.ToBuilder();
        while (slots.Count < count)
            slots.Add(new(slots.Count == 5 ? "Justice" : FormattableString.Invariant($"Minister {slots.Count + 1}"),
                "Independent", "", 45, 50));
        for (var i = 0; i < count; i++)
        {
            var current = slots[i];
            var group = groups.IsEmpty ? null : groups[i % groups.Length].Id;
            var label = i < guaranteed.Length ? guaranteed[i].Name : current.Party;
            if (current.Community != group || label != current.Party)
                slots[i] = current with { Community = group, Party = label, Name = "" };
        }
        return slots.ToImmutable();
    }
}
