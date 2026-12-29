using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private PresidentialPact? presidential;

    private PresidentialPact? Negotiate(ImmutableArray<PoliticalParty> parties, PowerBalance power)
    {
        var order = state.Institutions?.Government;
        if ((order?.Charter ?? country.Charter)?.Executive != ExecutiveModel.Presidential ||
            state.Assembly is not { Provisional: false, IndependentCaretaker: false } chamber || power.Competition < 32 ||
            order is { NewConstitution: true, PartyTerms: 0 }) return null;
        // A two-party separation of powers does not imply a coalition cabinet.
        var incumbent = Incumbent;
        if (incumbent == null || chamber.Seats.Count(p => p.Value > 0 && !PoliticalBallots.Vacant(p.Key)) < 3 ||
            parties.FirstOrDefault(p => p.Id == incumbent && p.Admitted) is not { } president) return null;
        var last = prior?.PresidentialPact;
        var mandate = chamber.Majority();
        var recession = Math.Clamp(-(state.EconomyReport?.AnnualGrowth ?? 0), 0, .18);
        var pressure = Math.Clamp(.65 * power.Corruption + .35 * (100 - power.Approval) +
            150 * recession + Math.Min(18, power.CrisisMonths * 3), 0, 100);
        double Affinity(PoliticalParty p) =>
            85 - .7 * Math.Abs(p.Program.Market - president.Program.Market)
            - .55 * Math.Abs(p.Program.Welfare - president.Program.Welfare)
            + .35 * ((prior?.PartiesDetail?.Trust(president.Id, p.Id) ?? 50) - 50)
            + (last?.Partners.Contains(p.Id) == true && last.President == president.Id ? 8 : 0);
        PresidentialPact Agreement(ImmutableArray<string> roster, int seats)
        {
            var stalled = seats < mandate ? 1 + (last?.President == president.Id ? last.MinorityMonths : 0) : 0;
            return new(president.Id, roster, seats, mandate, stalled, pressure, stalled >= 3 && pressure >= 55);
        }
        if (NegotiatedCabinet && chamber.Cabinet is [var first, ..] roster && first == president.Id)
            return Agreement([.. roster], roster.Sum(id => chamber.Seats.GetValueOrDefault(id)));
        // An established minority can govern without taking the largest
        // opposition party into the ministry. Reopen talks after a ballot,
        // loss of representation, a coalition rupture or a prolonged crisis.
        var opening = prior == null && chamber.OpeningExecutive?.Allies != null &&
            ExecutiveCaucus.Current(state, order) == president.Id;
        ImmutableArray<string> agreed = opening ? [president.Id, .. chamber.OpeningExecutive!.Allies!] :
            last is { Crisis: false, Partners.Length: > 1 } && last.President == president.Id &&
            prior!.Term == state.GovernmentTerm && chamber.Election <= prior.AsOf ? last.Partners : [];
        if (agreed.Length > 0)
        {
            var seats = 0;
            var valid = true;
            foreach (var id in agreed)
            {
                var count = chamber.Seats.GetValueOrDefault(id);
                var member = parties.FirstOrDefault(p => p.Id == id && p.Admitted);
                if (member == null || id != president.Id && (count == 0 || !opening &&
                    (PoliticalDirection.Incompatible(president, member) || Affinity(member) < pressure * .85)))
                {
                    valid = false;
                    break;
                }
                seats += count;
            }
            if (valid) return Agreement(agreed, seats);
        }
        var partners = new List<string> { president.Id };
        var votes = chamber.Seats.GetValueOrDefault(president.Id);
        foreach (var party in parties.Where(p => p.Admitted && p.Id != president.Id && chamber.Seats.GetValueOrDefault(p.Id) > 0 &&
            !PoliticalDirection.Incompatible(president, p))
            .OrderByDescending(p => Affinity(p) + Math.Sqrt(chamber.Seats[p.Id])))
        {
            if (votes >= mandate + Math.Max(1, (int)Math.Round(.08 * mandate))) break;
            if (Affinity(party) < 14 + pressure * .85) continue;
            partners.Add(party.Id);
            votes += chamber.Seats[party.Id];
        }
        return Agreement([.. partners], votes);
    }
}
