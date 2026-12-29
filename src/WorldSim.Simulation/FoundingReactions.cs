using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FoundingReactions
{
    // The first survey closes a month after the scenario opens. Until then
    // use only registered parliamentary parties. Prefer actual district votes
    // to estimates based on the opening party footprint and national support.
    private static (string Name, PartyEstimate Platform)? Opening(CountryDefinition? country,
        CountryState state, string region, DateOnly on)
    {
        if (country?.Assembly is not { } house || state.Assembly is not { Provisional: false } chamber ||
            chamber.Election != house.Opening.Date || chamber.Election > on ||
            state.Institutions is not { Practice.Axes: var axes } || state.Institutions.Government?.NewConstitution == true)
            return null;
        var ballot = chamber.Ballots?.FirstOrDefault(b => b.RegionId == region);
        var votes = ballot?.ListVotes ?? ballot?.Votes;
        var best = 0d;
        (string Name, PartyEstimate Platform)? first = null;
        foreach (var (id, name) in ElectionField.Groups(country, state, on, false).OrderBy(g => g.Id, StringComparer.Ordinal))
        {
            var estimate = country.PoliticalBaseline?.Parties.GetValueOrDefault(id);
            var weight = country.PoliticalBaseline?.Landscape?.Bases?.GetValueOrDefault(id);
            var strength = votes != null ? votes.GetValueOrDefault(id) :
                (estimate?.Votes ?? chamber.Seats.GetValueOrDefault(id) * 100d / Math.Max(1, house.Opening.Size)) *
                (weight?.Regions.GetValueOrDefault(region, weight.Elsewhere) ?? 1);
            if (strength <= best) continue;
            best = strength;
            var position = PartyPlatform.ForParty(house.Parties[id], on);
            first = (name, new(Market: estimate?.Market ?? position.EconomicFreedom,
                Devolution: estimate?.Devolution ?? axes.Decentralization,
                Liberties: estimate?.Liberties ?? .55 * position.SocialProgress + .45 * axes.CivilLiberties,
                Secularism: estimate?.Secularism ?? (position.SocialProgress + axes.Secularity) / 2));
        }
        return first;
    }

    // One representative local organisation. Prefer the council majority,
    // otherwise use the strongest admitted party in the local electorate.
    internal static FoundingReaction Local(CountryState parent, StateDraft draft, GovernmentForm model, DateOnly on,
        CountryDefinition? definition = null)
    {
        var life = parent.Politics is { } politics ?
            ElectionField.AtPoll(politics, parent.Institutions?.Government, definition?.Charter, on) : null;
        var district = life?.Regions.FirstOrDefault(r => r.Id == draft.Region);
        PoliticalParty? party = null;
        if (life != null && district != null)
        {
            double best = 0;
            for (var i = 0; i < life.Parties.Length; i++)
            {
                var candidate = life.Parties[i];
                if (!candidate.Admitted || candidate.Id == "civic-forum" ||
                    definition?.Assembly?.Parties.GetValueOrDefault(candidate.Id) is { Unaffiliated: true } or { Appointed: true })
                    continue;
                if (candidate.Name == district.Council && !district.SharedCouncil)
                {
                    party = candidate;
                    break;
                }
                if (i >= district.Support.Length || district.Support[i] <= best) continue;
                best = district.Support[i];
                party = candidate;
            }
        }
        var opening = life == null ? Opening(definition, parent, draft.Region, on) : null;
        if (party == null && opening == null)
            return new(on, "Obyvatelé předali místním úřadům žádost o zveřejnění pravidel předání správy.", 0);
        var charter = draft.Charter!;
        var platform = party is { Program: var p } ? new PartyEstimate(Market: p.Market, Devolution: p.Devolution,
            Liberties: p.Liberties, Secularism: p.Secularism) : opening!.Value.Platform;
        var (text, capital) = charter switch
        {
            _ when draft.Route is "coup" or "uprising" && platform.Liberties > 45 =>
                ("Místní organizace žádá civilní dohled nad posádkou a záruky pro opozici.", -3),
            { Autonomy: "central" } when platform.Devolution >= 55 =>
                ("Místní organizace odmítla převod obecních pravomocí na ústřední úřady.", -2),
            { Religion: "established" } when platform.Secularism >= 65 =>
                ("Místní organizace žádá záruky pro občany mimo státní církev.", -2),
            { Economy: "planned" } when platform.Market >= 60 =>
                ("Místní organizace požaduje zachování soukromých smluv při přechodu na státní řízení ekonomiky.", -2),
            _ when platform.Liberties - model.Liberties > 25 ||
                charter.Assent == "qualified" && platform.Liberties > 70 =>
                ("Místní organizace spojila podporu nové vlády s omezením pravomocí hlavy státu.", -2),
            { Autonomy: "regional" } when platform.Devolution >= 55 =>
                ("Místní organizace podpořila zachování regionální samosprávy.", 2),
            _ when draft.Route == "vote" =>
                ("Místní organizace přijala výsledek hlasování a nabídla součinnost při předání úřadů.", 1),
            _ => ("Místní organizace požádala o zastoupení ve výboru pro předání správy.", 0)
        };
        return new(on, text, capital, party?.Name ?? opening!.Value.Name);
    }

    internal static FoundingReaction Garrison(WorldState world, PlayerState player, FoundingRoute route)
    {
        var parent = world.Countries.FirstOrDefault(c => c.Id == player.Parent);
        var troops = world.Security == null ? 0 : FoundingMarket.LocalTroops(world.Security, player.Parent, player.Region);
        var (text, capital) = troops switch
        {
            0 => ("V regionu nezůstala volná pozemní jednotka. Místní úřady převzaly přípravu ostrahy budov.", player.Terms.Volunteers > 0 ? -3 : 0),
            _ when player.Terms.Volunteers > troops =>
                ("Po přesunu jednotek se výbor pro převrat musel obejít bez části původně přislíbené podpory.", -2),
            _ when player.Terms.Volunteers > 0 =>
                ("Část posádky podpořila převrat. Zástupci důstojníků jednají o velení ostatním jednotkám.", 1),
            _ when parent?.Budget?.PaymentArrears > 0 =>
                ("Kvůli nedoplatkům státní pokladny požádala posádka o záruky včasné výplaty žoldu.", -2),
            _ when !route.Consensual && parent?.Institutions?.Government?.ArmyLoyalty >= 70 =>
                ("Posádka trvá na rozkazech původního velení. Předávací výbor jedná o odchodu jednotek.", -2),
            _ when player.Charter.Service == "compulsory" =>
                ("Posádka si vyžádala pravidla pro odvedence s bydlištěm za novou hranicí.", 0),
            _ when route.Consensual =>
                ("Obě správy se s posádkou dohodly na společné inventuře zařízení.", 1),
            _ => ("Velení ověřuje, které jednotky přijmou přísahu nové vládě.", 0)
        };
        return new(world.Date, text, capital);
    }

    internal static FoundingReaction Trade(WorldState world, CountryState parent, PlayerState player, PartitionReport report)
    {
        // Use the last closed flows, not a forecast or a future list of
        // recognised states. A firm asking for access never signs a treaty.
        var links = parent.EconomyReport?.Links;
        var partner = links?.Partners.Where(p => p.Country != parent.Id && p.ExportsUsd + p.ImportsUsd > 0)
            .OrderByDescending(p => p.ExportsUsd + p.ImportsUsd).ThenBy(p => p.Country, StringComparer.Ordinal)
            .FirstOrDefault(p => world.Countries.Any(c => c.Id == p.Country && c.Institutions?.HasState == true) &&
                world.Constitution?.Order?.Status(p.Country)?.Lost != true);
        var (text, capital) = partner switch
        {
            { Reliability: < .6 } =>
                ("Po výpadcích dodávek požádaly obchodní firmy o zajištění plateb před další expedicí.", -2),
            not null when player.Charter.Money == "own" =>
                ("Obchodní firmy požádaly o potvrzení měny pro vypořádání starších faktur.", -1),
            _ when player.Terms.Isolated && report.Transit == null =>
                ("Dopravci požádali o průjezd novou hranicí. Bez dohody nelze počítat s volným tranzitem.", -2),
            _ when report.Transit != null =>
                ("Dopravci využili dohodu o tranzitu k přípravě přepravních dokladů.", 1),
            not null when partner.ImportsUsd > partner.ExportsUsd =>
                ("Dodavatelé žádají jednotné celní doklady pro příští dodávky do regionu.", 0),
            not null => ("Odběratelé si vyžádali potvrzení původu zboží z nového státu.", 0),
            _ when player.Terms.Port is "landing" or "ocean" =>
                ("Přístavní správa zveřejnila pravidla odbavení pro místní přepravce.", 0),
            _ => ("Místní úřady otevřely registraci podniků podle nových pravidel.", 0)
        };
        return new(world.Date, text, capital, Country: partner?.Country);
    }

    internal static string Describe(FoundingReaction reaction)
        => reaction.Party == null ? reaction.Text : $"{reaction.Party} · {reaction.Text}";
}
