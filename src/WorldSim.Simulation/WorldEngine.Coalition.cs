using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState ReviewCoalition(WorldState world, PlayerState player)
    {
        if (player.Office is not { Agreement: { } agreement } office) return world;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        if (country.Assembly is not { } chamber || country.Politics is not { } life ||
            country.GovernmentTerm != agreement.Term || chamber.Election != agreement.Election ||
            office.Party != agreement.Lead || office.Leader.Status is not ("office" or "leave"))
            return ReplaceState(world, player with { Office = office with { Agreement = null, PlatformSigned = null } });
        var date = world.Date;
        var required = chamber.Seats.Values.Sum() / 2 + 1;
        var votes = chamber.Seats.GetValueOrDefault(agreement.Lead);
        var members = agreement.Partners;
        var original = office;
        foreach (var (i, p) in agreement.Partners.Index())
        {
            if (p.Departed != null) continue;
            var cause = CoalitionPolitics.Breach(p, country, office, date);
            var id = p.Seat.Party;
            if (cause == null)
            {
                votes += chamber.Seats.GetValueOrDefault(id);
                continue;
            }
            members = members.SetItem(i, p with { Departed = date, Cause = cause });
            chamber = chamber with
            {
                Cabinet = chamber.Cabinet?.Where(party => party != id).ToArray(),
                Confidence = chamber.Confidence?.Without(id),
                LastConfidenceWithdrawal = date
            };
            var lead = life.Parties.FirstOrDefault(x => x.Id == agreement.Lead && x.Admitted);
            if (lead != null && life.Ministers.Any(m => life.MinistryParty(m)?.Id == id))
                life = life with
                {
                    Ministers = [.. life.Ministers.Select(m => life.MinistryParty(m)?.Id == id ?
                        CoalitionPolitics.Appoint(m, lead, life.Power.Corruption) : m)]
                };
            var penalty = cause is "portfolio" or "brokenPromise" ? 6 : 2;
            office = Minuted(office with
            {
                Leader = office.Leader with
                {
                    Standing = Math.Max(0, office.Leader.Standing - penalty),
                    Capital = Math.Max(0, office.Leader.Capital - penalty)
                }
            }, new(date, "coalition", "departure", cause, "chamber", "parties", id));
        }

        var dependsOnConfidence = country.Institutions?.Government?.Charter?.Executive is
            ExecutiveModel.Parliamentary or ExecutiveModel.Dual;
        var review = agreement.ConfidenceOn;
        if (votes >= required) review = null;
        else if (review == null && (members != agreement.Partners || dependsOnConfidence))
        {
            review = dependsOnConfidence ? LimitDate(date, ResponseDays(office)) : null;
            office = Minuted(office, new(date, "coalition", "minority", review.HasValue ? "confidenceReview" : "seats",
                "chamber", "parties", Votes: votes, Required: required));
            var notice = new WorldEvent($"{player.Id}/coalition/{agreement.SignedOn:yyyyMMdd}/{date:yyyyMMdd}",
                "coalition_minority", date, player.Id, null, player.Name + " · Ztráta většiny",
                review.HasValue ? $"Sněmovna přezkoumá důvěru vládě dne {review:dd.MM.yyyy}." :
                    "Vláda ztratila většinu pro svůj program.", player.PreviousEvent);
            world = world with { Events = world.Events.Add(notice) };
            player = player with { PreviousEvent = notice.Id };
        }
        if (ReferenceEquals(original, office) && review == agreement.ConfidenceOn && !(review <= date)) return world;
        var lost = dependsOnConfidence && review <= date && votes < required;
        if (lost)
        {
            chamber = chamber with { ConfidenceLostOn = date, Caretaker = true, Confidence = null };
            office = Minuted(office, new(date, "coalition", "rejected", "confidence", "chamber", "parties",
                Votes: votes, Required: required));
        }
        if (votes < required && life.Agreement == "Coalition") life = life with { Agreement = "Minority" };
        office = office with
        {
            Agreement = lost ? null : agreement with { Partners = members, ConfidenceOn = review }
        };
        country = country with { Assembly = chamber, Politics = life };
        world = world with { Countries = world.Countries.SetItem(index, country) };
        player = player with { Office = office };
        return lost ? EndTenure(world, player, "opposition", "confidence", null) : ReplaceState(world, player);
    }
}
