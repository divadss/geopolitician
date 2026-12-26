using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FloatingVoters
{
    // New voters and people with weak partisan attachments consider a
    // broader field. Retain the incumbent advantage where media are closed
    // or an opposition voter has little practical choice.
    internal static double Reach(IReadOnlyList<PoliticalParty> parties, double[] bases, double competition,
        double young, string method)
    {
        if (competition <= 42 || parties.Count < 3 || method is "Internal appointment" or "Non-competitive selection"
            or "Appointed commission") return 0;
        var count = 0;
        double total = 0, loyalty = 0;
        for (var i = 0; i < parties.Count; i++)
        {
            if (!parties[i].Admitted || bases[i] <= 0) continue;
            count++;
            total += bases[i];
            loyalty += parties[i].Loyalty * bases[i];
        }
        if (count < 3) return 0;
        var unattached = 1 - Math.Clamp(loyalty / (100 * total), 0, 1);
        var access = Math.Min(1, (competition - 42) / 35);
        if (method == "Plurality") access *= .75;
        return access * (.5 * young + .16 * unattached);
    }

    // Only the movable fraction has diminishing returns to the size of
    // the party. Geographic reach multiplies both components equally,
    // so a regional party gains no artificial national ballot access.
    internal static void Distribute((double Base, double Home, double Share)[] pressure,
        double[] contacts, double reach, double undecided, double competition)
    {
        if (reach <= 0) return;
        double local = 0, offered = 0;
        for (var i = 0; i < contacts.Length; i++)
        {
            if (contacts[i] <= 0) continue;
            local += pressure[i].Share;
            offered += contacts[i];
        }
        if (offered <= 0 || local <= 0) return;
        var share = Math.Min(.34, reach + .006 * Math.Clamp(undecided, 0, 40) * Math.Min(1, (competition - 42) / 35));
        var scale = local / offered;
        for (var i = 0; i < contacts.Length; i++)
        {
            if (contacts[i] <= 0) continue;
            ref var w = ref pressure[i].Share;
            w += (contacts[i] * scale - w) * share;
        }
    }
}
