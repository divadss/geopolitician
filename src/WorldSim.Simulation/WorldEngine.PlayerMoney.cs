using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Review only a completed close, after the handover and the partners' recognition decisions.
    private WorldState ReviewMoney(WorldState world, PlayerState player, out WorldEngine engine)
    {
        engine = this;
        if (world.Constitution?.Order?.Status(player.Id)?.Lost != false || player.Partition == null) return world;
        var money = player.Monetary ?? new(player.Partition.Currency,
            player.Charter.Money == "retain" ? "external" : "pending", player.Effective);
        if (money.Reviewed >= world.Date || money.Stage is "external" or "issued" or "joint") return world;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var separation = world.Constitution.States.First(s => s.Id == player.Id);
        var terms = separation.Terms!;
        var slot = _countryCurrencies[index];
        var unit = world.Currencies[slot];
        var partner = player.Parent;
        var date = world.Date;
        money = money with { Reviewed = date, Partner = null };
        WorldState Pending(string stage, string? who = null) =>
            ReplaceState(world, player with { Monetary = money with { Stage = stage, Partner = who } });

        var authority = world.Security?.Administration?.FirstOrDefault(a => a.RegionId == player.Region);
        if (authority != null && authority.Administrator != player.Id ||
            world.Security?.Occupations?.Any(o => o.RegionId == player.Region) == true ||
            country.Institutions is not { HasState: true, UsesMoney: true, Government: { Suspended: false } or { Military: true } })
            return Pending("suspended");
        var office = player.Diplomacy!;
        if (player.Charter.Money == "union")
        {
            // Existing members each ratify. A government already using another
            // authority's notes cannot confer membership on its own.
            if (_policyIssuers[slot] >= 0 || _countryCurrencies[_countryIndex[partner]] != slot)
                return Pending("issuer", partner);
            var members = false;
            for (int i = 0; i < _countryCurrencies.Length; i++)
            {
                if (_countryCurrencies[i] != slot || _externalMoney?[i] == true || i == index) continue;
                var issuer = world.Countries[i];
                if (issuer.Institutions?.HasState != true || world.Constitution.Order.Status(issuer.Id)?.Lost == true) continue;
                var position = office.Positions.FirstOrDefault(p => p.Country == issuer.Id);
                if (position is not { Recognition: true, Settlement: true } || player.Late > 0 ||
                    issuer.Institutions?.Government?.Suspended == true || world.PlayerStates!.Protected(issuer.Id))
                    return Pending("negotiating", issuer.Id);
                var affinity = AccessModel.Affinity(_scenario, world, player.Id, issuer.Id);
                var gain = 58 + .28 * affinity + (office.Active("banking", issuer.Id, date) ? 10 : 0);
                if (!TreatyBallots.Decide(issuer, date, "Trade", gain, gain >= 55, true).Approved)
                    return Pending("negotiating", issuer.Id);
                members = true;
            }
            if (!members) return Pending("issuer", partner);
            var agreement = new ForeignAgreement("currency", partner, date, Subject: unit.Id);
            player = player with { Diplomacy = office with { Treaties = office.Treaties.Add(agreement) } };
            money = money with { Stage = "joint", Partner = partner };
            terms = terms with { ExternalMoney = false };
        }
        else
        {
            // The issue desk uses a share of paid public administration.
            // Liquid backing must cover a month of imports and a deposit run.
            var accounts = country.EconomyReport?.External;
            var deposits = (country.Banking?.Balance.Deposits ?? 0) / unit.UnitsPerDollar;
            var required = Math.Max(.000001, (accounts?.ImportsUsd ?? 0) + .05 * deposits);
            money = money with
            {
                BackingUsd = accounts?.LiquidUsd ?? 0,
                RequiredUsd = required
            };
            if (accounts == null || country.PublicAccounts?.Months is not [.., var close] ||
                close.Last < player.Effective || AdministrationPaid(country) < .0001 * OutputOf(country))
                return Pending("administration");
            money = money with { Settlements = Math.Min(3, money.Settlements + 1) };
            if (money.Settlements < 3) return Pending("organizing");
            if (money.BackingUsd < required) return Pending("reserves");

            // Domestic contracts and the banking book redenominate at par.
            // External obligations and the compensation currency are unchanged.
            var code = NewUnit(world);
            var reference = _scenario.Currencies[slot];
            var issue = new CurrencyIssue(code, world.Currencies.Length, date, reference.ReferenceRate, reference.UnitsPerDollar);
            terms = terms with { Issue = issue, ExternalMoney = false };
            money = money with { Code = code, Stage = "issued" };
            world = world with { Currencies = world.Currencies.Add(unit with { Id = code, LiquidityFacility = null }) };
        }
        var joint = money.Stage == "joint";
        var revised = separation with { Terms = terms };
        var notice = new WorldEvent(player.Id + "/currency", "state_currency", date, player.Id, player.Region,
            joint ? "Vstup do měnové unie" : "Vydání vlastní měny",
            joint ? $"Členské vlády schválily přistoupení k měnové unii {money.Code}." :
                $"Domácí smlouvy přešly z {unit.Id} na {money.Code} v poměru 1 : 1. Zahraniční závazky si ponechaly sjednanou měnu.",
            player.PreviousEvent, PartnerCountryId: joint ? partner : null);
        var next = ReplaceState(world, player with { Monetary = money }) with
        {
            Constitution = world.Constitution with { States = world.Constitution.States.Replace(separation, revised) },
            Events = world.Events.Add(notice)
        };
        // A currency union also changes the catalog used by subsequent governments.
        engine = For(next, cache: false);
        if (joint) return next;
        // Transfer existing central bank claims instead of copying the parent's facility.
        return next with
        {
            Currencies = engine.CloseMonetaryFacilities(next.Currencies, next.Countries, date, engine.Conversions(next.Europe))
        };
    }

    private static string NewUnit(WorldState world)
    {
        var existing = world.Currencies.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        // Prefer the non-national X series. Avoid commodity, accounting and test codes.
        foreach (var prefix in "XQZYVW")
            for (var a = 'A'; a <= 'Z'; a++)
                for (var b = 'A'; b <= 'Z'; b++)
                {
                    var code = new string([prefix, a, b]);
                    if (!existing.Contains(code) && code is not ("XXX" or "XTS" or "XAU" or "XAG" or "XPT" or "XPD" or "XDR") &&
                        IslandEconomy.Issuer(code) == null)
                        return code;
                }
        throw new InvalidOperationException("The currency catalogue is full.");
    }
}
