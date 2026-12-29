using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CoalitionPolitics
{
    internal static ImmutableArray<CoalitionSeat> Partners(OfficialMotion motion) =>
        motion.Coalition?.Members ?? (motion.Target == null ? [] : [new(motion.Target)]);

    internal static bool InForce(CabinetAgreement agreement, CountryState country)
    {
        if (agreement.Term != country.GovernmentTerm || country.Institutions?.Government?.Suspended != false ||
            country.Assembly is not { Caretaker: false, Cabinet: [var lead, ..] cabinet } chamber ||
            agreement.Election != chamber.Election || lead != agreement.Lead) return false;
        var count = 1;
        foreach (var partner in agreement.Partners)
        {
            if (partner.Departed != null || partner.Seat.Outside) continue;
            if (!cabinet.Contains(partner.Seat.Party)) return false;
            count++;
        }
        return cabinet.Count == count;
    }

    internal static bool Valid(GovernmentOffice office, CountryState country, OfficialMotion motion)
    {
        if (country.Assembly is not { } chamber || country.Politics is not { } life ||
            office.Party is not { } lead || chamber.Seats.GetValueOrDefault(lead) <= 0 ||
            !life.Parties.Any(p => p.Admitted && p.Id == lead) || motion.Option != null ||
            motion.Coalition != null && motion.Target != null) return false;
        var partners = Partners(motion);
        if (partners.IsDefaultOrEmpty || partners.Length > Math.Min(life.Parties.Length - 1, 30)) return false;
        if (partners.Count(p => p is { Outside: false }) > life.Ministers.Length) return false;
        var signed = new HashSet<string>(StringComparer.Ordinal) { lead };
        var posts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in partners)
        {
            if (member == null || string.IsNullOrEmpty(member.Party) || !signed.Add(member.Party) ||
                chamber.Seats.GetValueOrDefault(member.Party) <= 0 ||
                !life.Parties.Any(p => p.Admitted && p.Id == member.Party) ||
                country.Institutions?.Government?.SuppressedParty == member.Party) return false;
            if (member.Portfolio is { } ministry && (member.Outside || !posts.Add(ministry) ||
                !life.Ministers.Any(m => m.Office == ministry))) return false;
            if (member.Pledge is { } goal && !office.Goals.Any(g => g.Metric == goal && g.Status == "open" &&
                g.Started <= motion.Filed && g.Deadline > motion.Review)) return false;
        }
        return true;
    }

    // Only the promised support is counted. An outside party can guarantee
    // confidence and the budget without taking a ministry or backing a war.
    internal static Division Vote(GovernmentOffice office, CountryState country, OfficialMotion motion)
    {
        if (!Valid(office, country, motion)) return new(false, "seats");
        var chamber = country.Assembly!;
        var life = country.Politics!;
        var lead = life.Parties.First(p => p.Id == office.Party);
        var partners = Partners(motion);
        var yes = chamber.Seats[lead.Id];
        var required = chamber.Seats.Values.Sum() / 2 + 1;
        var refused = false;
        foreach (var member in partners)
        {
            var party = life.Parties.First(p => p.Id == member.Party);
            var distance = party.Program.Distance(lead.Program);
            var trust = life.PartiesDetail?.Trust(party.Id, lead.Id) ?? 50;
            var breadth = partners.Where(m => m != member && !m.Outside)
                .Select(m => party.Program.Distance(life.Parties.First(p => p.Id == m.Party).Program))
                .DefaultIfEmpty(0).Max();
            var value = .38 * trust + .30 * (100 - distance) + .17 * office.Leader.Popularity +
                .15 * lead.Credibility - .16 * breadth + (member.Outside ? 2 : member.Portfolio != null ? 6 : 0) +
                (member.Pledge != null ? 5 : 0);
            if (motion.Lobby && value is >= 39 and < 48) value += 7;
            if (value < 48 || trust < 15 || distance > 65) refused = true;
            else yes += chamber.Seats[party.Id];
        }
        return new(!refused && yes >= required, refused ? "partyRefusal" : yes < required ? "seats" : "chamber",
            yes, required);
    }

    internal static Minister Appoint(Minister post, PoliticalParty partner, double corruption) => post with
    {
        Party = partner.Name,
        Name = "",
        Skill = Math.Clamp(.55 * partner.Credibility + .45 * partner.Leader.Experience, 0, 100),
        Integrity = Math.Clamp(.55 * partner.Cohesion + .45 * (100 - corruption), 0, 100)
    };

    internal static (CountryState Country, GovernmentOffice Office) Sign(CountryState country, GovernmentOffice office,
        OfficialMotion motion, DateOnly date)
    {
        var lead = office.Party!;
        var assembly = country.Assembly!;
        var life = country.Politics!;
        var partners = Partners(motion);
        var cabinet = partners.Where(m => !m.Outside).Select(m => m.Party).Prepend(lead).ToArray();
        var outside = partners.Where(m => m.Outside).Select(m => m.Party).ToArray();
        var pledged = partners.Select(m =>
        {
            var goal = office.Goals.FirstOrDefault(g => g.Status == "open" && g.Metric == m.Pledge);
            return new CoalitionCommitment(m, goal?.Started, goal?.Target, goal?.Deadline);
        });
        var term = country.GovernmentTerm + (office.Leader.Status == "opposition" ? 1 : 0);
        var agreement = new CabinetAgreement(date, assembly.Election, term, lead, [.. pledged]);
        var reserves = partners.Where(p => p.Portfolio != null).ToDictionary(p => p.Portfolio!, p => p.Party);
        var shares = cabinet.ToDictionary(id => id, id => reserves.Values.Count(p => p == id));
        var ministers = life.Ministers.ToBuilder();
        var remaining = ministers.Count - reserves.Count;
        var unrepresented = cabinet.Count(id => id != lead && shares[id] == 0);
        // Allocate unreserved ministries by highest averages, with stable
        // tie-breaking so a save and replay cannot change the government.
        foreach (var (i, post) in life.Ministers.Index())
        {
            if (!reserves.TryGetValue(post.Office, out var holder))
            {
                // The lead already holds the premiership. Every other cabinet
                // party must receive a post, unlike a confidence-only partner.
                holder = cabinet.Where(id => remaining > unrepresented || id != lead && shares[id] == 0)
                    .OrderByDescending(id => assembly.Seats[id] / (shares[id] + 1d))
                    .ThenBy(id => id, StringComparer.Ordinal).First();
                if (holder != lead && shares[holder] == 0) unrepresented--;
                shares[holder]++;
                remaining--;
            }
            if (life.MinistryParty(post)?.Id != holder)
                ministers[i] = Appoint(post, life.Parties.First(p => p.Id == holder), life.Power.Corruption);
        }
        var state = country with
        {
            Assembly = assembly with
            {
                Cabinet = cabinet,
                Confidence = outside.Length == 0 ? null : new(outside, "Confidence and supply", date),
                ConfidenceLostOn = null,
                Caretaker = false,
                Pending = null
            },
            GovernmentTerm = term,
            Institutions = country.Institutions! with
            {
                Government = country.Institutions.Government! with { GoverningParty = lead }
            },
            Politics = life with
            {
                Agreement = cabinet.Sum(p => assembly.Seats[p]) * 2 > assembly.Seats.Values.Sum() ? "Coalition" : "Minority",
                Term = term,
                Ministers = ministers.ToImmutable()
            }
        };
        return (state, office with { Agreement = agreement, PlatformSigned = date, Coalition = null });
    }

    internal static string? Breach(CoalitionCommitment partner, CountryState country, GovernmentOffice office, DateOnly date)
    {
        var member = partner.Seat;
        var board = country.Assembly!;
        var party = country.Politics!.Parties.FirstOrDefault(p => p.Id == member.Party);
        if (party?.Admitted != true || board.Seats.GetValueOrDefault(member.Party) <= 0 ||
            country.Institutions?.Government?.SuppressedParty == member.Party) return "seats";
        if (member.Outside ? board.Confidence?.Backs(member.Party, date) != true : board.Cabinet?.Contains(member.Party) != true)
            return "withdrawn";
        if (!member.Outside && !country.Politics.Ministers.Any(p =>
            (member.Portfolio == null || p.Office == member.Portfolio) &&
            country.Politics.MinistryParty(p)?.Id == member.Party)) return "portfolio";
        if (member.Pledge != null)
        {
            var goal = office.Goals.FirstOrDefault(g => g.Metric == member.Pledge && g.Started == partner.PromisedOn);
            if (goal?.Status is "withdrawn" or "missed" || goal != null && (goal.Metric == "debtRatio"
                ? goal.Target > partner.Target : goal.Target < partner.Target)) return "brokenPromise";
        }
        return null;
    }
}
