using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record OfficeOffer(string Role, string? Party, int Percent, int Credits, bool Occupied);
public sealed record GovernmentOffer(string Country, string Name, int Term, string Form, string Title, int Credits,
    int Regions, ImmutableArray<OfficeOffer> Offices, ImmutableArray<TransitionOffer> Transitions = default);

public static class GovernmentMarket
{
    // One executive seat, regardless of its constitutional title. Ministers
    // must actually sit in this cabinet. The seat belongs to a single term.
    public const string Executive = "executive";
    public const string President = "presidency";

    public static bool SeparatePresident(CountryState country) =>
        country.Institutions?.Government is
        {
            Military: false, Suspended: false, Charter:
            { Crown: null, Head: HeadSelection.Parliament or HeadSelection.Popular } charter
        } &&
        (charter.Executive == ExecutiveModel.Parliamentary ||
            charter is { Executive: ExecutiveModel.Dual, Articles.PresidentialCommand: true } or
            { Executive: ExecutiveModel.Dual, CommandLaw.Commander: CommandOffice.President });

    internal static GovernmentForm? Model(WorldState world, CountryState country, CountryDefinition definition)
    {
        if (country.Institutions is not { HasState: true, Government: { } government } ||
            government.Authority is RegimeState.Collapse or RegimeState.Occupation ||
            (government.Suspended && !government.Military) ||
            world.Constitution?.Order?.Status(country.Id)?.Lost == true) return null;
        if (government.Charter == null && (government.NewConstitution || definition.Charter == null)) return null;
        return FoundingCatalog.Current(definition, country.Institutions);
    }

    internal static string? Party(CountryState country, string role)
    {
        var politics = country.Politics;
        if (role == President)
        {
            if (!SeparatePresident(country)) return null;
            var presidency = country.Institutions!.Government!.Presidency;
            return PartyDisplay.PartyLabel(politics?.Parties.FirstOrDefault(p => p.Id == presidency?.Party)?.Name
                ?? PartyDisplay.Nonpartisan);
        }
        if (role != Executive)
            return politics?.Ministers.FirstOrDefault(m => m.Office == role) is { } member
                ? PartyDisplay.PartyLabel(politics.MinistryParty(member)?.Name ?? PartyDisplay.Nonpartisan) : null;
        if (country.Assembly?.IndependentCaretaker == true) return PartyDisplay.Nonpartisan;
        var id = country.Institutions?.Government?.GoverningParty ?? (country.Assembly?.Cabinet is [var first, ..] ? first : null);
        return PartyDisplay.PartyLabel(politics?.Parties.FirstOrDefault(p => p.Id == id)?.Name ?? PartyDisplay.Nonpartisan);
    }

    internal static bool Valid(GovernmentSeat seat, CountryState country, GovernmentForm? model) =>
        seat.Term == country.GovernmentTerm && model?.Id == seat.Form &&
        (seat.Role != President || SeparatePresident(country) &&
            !(country.Institutions?.Government?.Presidency?.Since > seat.Since)) &&
        Party(country, seat.Role) == seat.Party && (seat.Role == Executive || seat.Party != null);

    public static bool Valid(GovernmentSeat seat, WorldState world, CountryState country, CountryDefinition definition) =>
        Valid(seat, country, Model(world, country, definition));

    public static IEnumerable<GovernmentOffer> Offers(Scenario scenario, WorldState world,
        IReadOnlyDictionary<string, RegionPrice> tariff, string? only = null)
    {
        if (scenario.StatePriceReference is not { } reference || !tariff.TryGetValue(reference, out var basis))
            yield break;
        var current = scenario.At(world);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var titles = (world.Security?.Administration ?? []).Where(a => a.EffectiveOn <= world.Date && a.Sovereign != null)
            .ToDictionary(a => a.RegionId, a => a.Sovereign!);
        var regions = current.Countries.SelectMany(c => c.Regions.Select(r =>
            (Country: titles.GetValueOrDefault(r.Id, c.Id), Region: r.Id))).ToLookup(x => x.Country, x => x.Region);
        foreach (var c in current.Countries)
        {
            if (only != null && c.Id != only || !countries.TryGetValue(c.Id, out var country) ||
                Model(world, country, c) is not { } model || world.PlayerStates?.Reserved(c.Id) == true) continue;
            var existing = world.PlayerStates?.Find(c.Id);
            if (existing is { Status: "Founded", Retired: false, InOffice: false }) continue;
            var land = regions[c.Id].ToArray();
            if (land.Length == 0 || !land.All(tariff.ContainsKey)) continue;
            var cost = StatePrices.National(land.Select(id => tariff[id]).ToArray(), basis);
            var offices = ImmutableArray.CreateBuilder<OfficeOffer>();
            void Offer(string role)
            {
                var portfolio = Portfolio.For(role);
                if (role != Executive && (portfolio == null ||
                    role == "Defence" && world.Security?.Defense.Any(f => f.CountryId == c.Id && f.ActivePersonnel > 0) != true ||
                    role != "Foreign affairs" && country.PublicAccounts == null)) return;
                var share = portfolio?.Share(model.Powers, existing?.HasExecutive == true) ?? 100;
                var busy = role == Executive && existing?.HasExecutive == true ||
                    existing?.Seats?.Any(s => s.Role == role) == true;
                // Five-credit steps preserve distinct portfolios even at the 250-credit national floor.
                var price = 5 * (int)Math.Round(cost * share / 500d, MidpointRounding.AwayFromZero);
                offices.Add(new(role, Party(country, role), share, price, busy));
            }
            Offer(Executive);
            if (SeparatePresident(country))
                offices.Add(new(President, Party(country, President), 52, 5 * (int)Math.Round(cost * 52 / 500d,
                    MidpointRounding.AwayFromZero), existing?.Seats?.Any(s => s.Role == President) == true));
            foreach (var name in (country.Politics?.Ministers ?? []).Select(m => m.Office).Distinct())
                Offer(name);
            yield return new(c.Id, c.Name, country.GovernmentTerm, model.Id, model.Role, cost, land.Length,
                [.. offices.OrderByDescending(o => o.Credits)], NationalTransition.Offers(world, country, model, cost));
        }
    }

    public static bool Allows(string role, string action) => role switch
    {
        President => action is "signature" or "mobilization" or "staff" or "posture" or "peace",
        Executive => action is "standing" or "tax" or "budget" or "prioritize" or "minister" or "audit" or "war" or "peace"
            or "treaty" or "intelligence" or "emergency" or "delegation" or "assent" or "clearance"
            or "plan" or "pledge" or "acknowledge" or "answer" or "reform" or "resign" or "coalition"
            or "admission" or "party" or "succession" || NationalDecisions.IsAction(action),
        _ => Portfolio.For(role)?.Allows(action) == true
    };

    internal static bool Permitted(string role, PlayerOrder order, Delegation policy)
    {
        if (!Allows(role, order.Action)) return false;
        if (role == Executive) return true;
        if (role == President) return !order.Lobby && order.Policy == null && order.Talks == null &&
            (order.Action != "peace" || order.Option is "truce" or "fortnight" or "week");
        if (order.Lobby || order.Coalition != null ||
            order.Talks != null && (order.Action != "peace" || order.Talks is not { Offer: not null, Response: "accept" }) ||
            order.Plan != null || order.Action == "treaty" && order.Option is not ("sanctions" or "embargo" or "lift") ||
            order.Action == "peace" && order.Option is not ("truce" or "fortnight" or "week")) return false;
        if (role == "Finance") return true;
        var office = Portfolio.For(role)!;
        return order.Action switch
        {
            "budget" => office.Chapters.Contains(order.Target) && order.Value <= office.TransferLimit,
            "prioritize" => office.Chapters.Contains(order.Target),
            "emergency" => order.Option == office.Emergency && order.Value <= office.ReliefLimit,
            "intelligence" => order.Value <= 25,
            "delegation" => order.Policy is { } next && next == (policy with { Defence = next.Defence }),
            _ => true
        };
    }
}
