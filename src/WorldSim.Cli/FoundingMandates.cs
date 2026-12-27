using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Count each ratified charter once. Follow a new civilian opening until
// the first confirmed mandate, a further interruption or the last close.
internal sealed class FoundingMandates
{
    private readonly Dictionary<string, DateOnly> pending = new(StringComparer.Ordinal);
    private readonly List<double> days = [];
    private int noSettlement;
    private int continuing;
    private int openings;
    private int immediate;
    private int contested;
    private int interrupted;

    internal void Observe(WorldState before, CountryState c, RegimeState g, DateOnly on)
    {
        if (g.LastRatification is { Passed: true, Amendment: false } adopted && adopted.Date == on)
        {
            if (pending.Remove(c.Id)) interrupted++;
            if (g.Suspended || g.Elections == null) noSettlement++;
            else if (before.Countries.FirstOrDefault(prior => prior.Id == c.Id)?.Institutions?.Government?.Democracy == true)
                continuing++;
            else
            {
                openings++;
                if (g.Democracy) immediate++;
                pending.Add(c.Id, on);
            }
        }
        if (!pending.TryGetValue(c.Id, out var from)) return;
        if (g.Suspended || g.Elections == null || !g.NewConstitution)
        {
            pending.Remove(c.Id);
            interrupted++;
            return;
        }
        if (g.PartyTerms <= 0 ||
            c.Assembly is not { Provisional: false, Constituent: false, Ballots.Count: > 0 } chamber ||
            chamber.Election < from || chamber.Election > on || c.ElectionCycle is not
            { ReviewOn: null, SuspendedOn: null, RerunOrderedOn: null } cycle ||
            cycle.LastElection != chamber.Election) return;
        pending.Remove(c.Id);
        days.Add(on.DayNumber - from.DayNumber);
        if (RegimeCalendar.ContestedMandate(c, g, on)) contested++;
    }

    internal void CloseMonth(HashSet<string> states)
    {
        foreach (var id in pending.Keys)
            if (!states.Contains(id))
            {
                pending.Remove(id);
                interrupted++;
            }
    }

    internal object Report() => new
    {
        noSettlement,
        continuing,
        openings,
        immediate,
        confirmed = days.Count,
        contested,
        interrupted,
        pending = pending.Count,
        untilConfirmed = InstitutionAudit.Distribution(days)
    };
}
