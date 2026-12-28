using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class TreatyBallots
{
    internal static TreatyDecision Decide(CountryState c, DateOnly date, string motion, double benefit, bool willing, bool binding)
    {
        var id = c.Id;
        var stance = c.Institutions?.Practice.Axes.InternationalOpenness ?? 50;
        var chamber = c.Assembly;
        if (!binding || chamber == null || c.Institutions?.Government?.Charter?.Executive is
            ExecutiveModel.Party or ExecutiveModel.Royal or ExecutiveModel.Council && c.Politics?.Power.Competition is not >= 30)
            return new(id, c.GovernmentTerm, willing, 0, 0);
        var total = PoliticalBallots.Occupied(chamber);
        var yes = 0;
        foreach (var (party, held) in chamber.Seats)
        {
            if (held <= 0 || AssemblyState.Vacant(party) || c.Institutions?.Government?.SuppressedParty == party) continue;
            var group = c.Politics?.Parties.FirstOrDefault(p => p.Id == party);
            if (group?.Admitted == false) continue;
            var line = group?.Program;
            var preferences = line == null ? stance : (line.Openness + line.Integration +
                (motion switch { "Mobility" => line.Migration, "Defense" => line.Defence, "Autonomy" => line.Devolution, _ => line.Market })) / 3;
            var cabinet = chamber.Cabinet?.Contains(party) == true || chamber.Confidence?.Backs(party, date) == true;
            var vote = .46 * (benefit - 50) + .54 * (preferences - 50) + (cabinet ? 9 : -3);
            yes += (int)Math.Round(held * Math.Clamp(.5 + vote / 50, 0, 1));
        }
        return new(id, c.GovernmentTerm, willing && yes > total / 2, Math.Min(yes, total), total);
    }
}
