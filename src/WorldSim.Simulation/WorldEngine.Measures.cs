using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record CabinetOptions(Dictionary<string, string[]> Measures, string[] Partners, string[] Suppliers, int Capacity, double Effectiveness,
    Dictionary<string, string[]> Energy, string[] Restricted, double MonthlyOutput);

public sealed partial class WorldEngine
{
    public CabinetOptions CabinetChoices(WorldState world, PlayerState player)
    {
        var engine = For(world, cache: false);
        var index = engine._countryIndex[player.Id];
        var country = world.Countries[index];
        var districts = engine.OfficeRegions(world, index);
        var measures = new Dictionary<string, string[]>();
        if (country.Assembly?.Caretaker != true)
        {
            foreach (var key in new[] { "foodReserve", "powerReserve", "exchange", "creditors", "privatize", "nationalize",
                "warBonds", "platformMarket", "platformSocial", "platformSecurity", "media", "electionBias" })
                if ((key is not ("media" or "electionBias") || player.Charter.Chambers == 0) && engine.ValidMeasure(world, country, key, null))
                    measures[key] = [];
            foreach (var key in new[] { "industry", "rescue", "innovation", "road", "rail", "port", "priceCap", "evacuate" })
            {
                var eligible = districts.Select(i => world.Regions[i].Id).Where(id => engine.ValidMeasure(world, country, key, id, true)).ToArray();
                if (eligible.Length > 0) measures[key] = eligible;
            }
        }
        var partners = world.Countries.Where(c => c.Institutions is not { HasState: false } &&
            CivilPartner(world, player.Id, c.Id)).Select(c => c.Id).ToArray();
        var domestic = districts.ToHashSet();
        var suppliers = new HashSet<int>();
        for (var i = 0; i < Math.Min(engine._energyRoutes.Length, world.EnergyFlows.Length); i++)
            if (world.EnergyFlows[i] > 0 && domestic.Contains(engine._energyRoutes[i].To))
                suppliers.Add(engine._energyRoutes[i].From);
        var sources = new Dictionary<string, string[]>();
        foreach (var (fuel, carrier) in new[] { ("oil", 0), ("gas", 1), ("electricity", 4) })
            sources[fuel] = world.Power?.Countries.GetValueOrDefault(player.Id)?.Purchases
                .Where(x => x.Carrier == carrier && x.Volume > 0 && partners.Contains(x.Supplier))
                .Select(x => x.Supplier).Distinct().ToArray() ?? [];
        return new(measures, partners, suppliers.Count == 0 ? [] : partners.Where(p =>
            engine.OfficeRegions(world, engine._countryIndex[p]).Any(suppliers.Contains)).ToArray(),
            CapacityOf(country), Delivery(country), sources, player.Diplomacy?.Treaties.Where(t =>
                t.Kind == "sanctions" && t.InForce(world.Date)).Select(t => t.Partner).ToArray() ?? [], OutputOf(country));
    }

    private bool ValidMeasure(WorldState world, CountryState country, string key, string? target, bool domestic = false)
    {
        var index = _countryIndex[country.Id];
        var institutions = country.Institutions;
        if (country.Budget == null || institutions is { HasState: false } or { UsesMoney: false }) return false;
        if (target != null)
        {
            if (!_regionIndex.TryGetValue(target, out var i) || !domestic && !OfficeRegions(world, index).Contains(i)) return false;
            var region = world.Regions[i];
            if (region.Accounts == null) return false;
            return key switch
            {
                "road" or "rail" => region.Transport != null,
                "port" => region.Transport != null && _scenario.CivilTransport?.Terminals.Any(t => t.Mode == "port" && t.RegionId == target) == true,
                "evacuate" => world.Security?.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null &&
                    (d.SideA == country.Id || d.SideB == country.Id)) == true,
                "rescue" => region.Employment < 95 || country.Banking?.CapitalConstrained == true,
                "priceCap" => region.Accounts.NextPrices.Food > region.PriceIndex,
                "industry" or "innovation" => true,
                _ => false
            };
        }
        return key switch
        {
            "privatize" => institutions is { Transition: null } && institutions.Practice.Ownership.Industry.Public > .001,
            "nationalize" => institutions is { Transition: null } && institutions.Practice.Ownership.Industry.Private > .001,
            "creditors" => country.EconomyReport is { Treasury.ShortBonds: > 0 } && country.Debt > 0,
            "exchange" => country.EconomyReport?.External is { LiquidUsd: > 0, Independence: < .85 } &&
                _countryCurrencies.Count(i => i == _countryCurrencies[index]) == 1 &&
                _scenario.History?.Currencies.GetValueOrDefault(country.Id)?.HistoricalRegime != "Currency board",
            "foodReserve" or "powerReserve" => true,
            "media" or "electionBias" => institutions?.Government is { Suspended: false } && country.Politics != null,
            "platformSocial" or "platformSecurity" or "platformMarket" => country.Politics?.Parties.Any(
                p => p.Admitted && p.Id == world.PlayerStates!.Find(country.Id)?.Office?.Party) == true,
            "warBonds" => country.EconomyReport != null && world.Security?.Disputes.Any(d => d.WarSince != null &&
                d.PeaceOn == null && (d.SideA == country.Id || d.SideB == country.Id)) == true,
            _ => false
        };
    }

    private static CountryState BookInvestment(CountryState country, double amount, bool duringSettlement = false)
    {
        var revised = TransferCash(country, -amount, duringSettlement);
        var budget = revised.Budget! with { PublicInvestment = revised.Budget.PublicInvestment + amount };
        return revised with { Budget = budget, BudgetBalance = budget.Balance };
    }

    private static WorldState CapitalGrant(WorldState world, int target, double amount, double? appropriation = null)
    {
        var region = world.Regions[target];
        var accounts = region.Accounts!;
        var real = amount / Math.Max(.001, accounts.NextPrices.Industry);
        return world with
        {
            Regions = world.Regions.SetItem(target, region with
            {
                Accounts = accounts with
                {
                    ProductiveCapital = accounts.ProductiveCapital + real,
                    DirectCapital = accounts.DirectCapital + real,
                    DirectInvestment = accounts.DirectInvestment + (appropriation ?? amount)
                }
            })
        };
    }

    // Domestic subscriptions use the normal maturity calendar. They are not an
    // external loan, and consume the same issuance ceiling as the monthly budget.
    private static CountryState SubscribeBonds(CountryState state, double amount, bool duringSettlement = false)
    {
        var book = state.EconomyReport!.Treasury;
        var dates = BondMaturities.Reconcile(state.Maturities, book)!;
        var result = TransferCash(state, amount, duringSettlement);
        return result with
        {
            Debt = result.Debt + amount,
            Budget = result.Budget! with { NewBorrowing = result.Budget.NewBorrowing + amount },
            Maturities = dates with { MediumTerm = dates.MediumTerm.SetItem(59, dates.MediumTerm[59] + amount) },
            EconomyReport = result.EconomyReport! with { Treasury = book with { MediumBonds = book.MediumBonds + amount } }
        };
    }

    private (WorldState World, string Result, double Paid) SettleMeasure(WorldState world, PlayerState player, CabinetAssignment task)
    {
        var index = _countryIndex[player.Id];
        var state = world.Countries[index];
        var key = task.Key;
        var on = world.Date;
        var office = player.Office!;
        if (!ValidMeasure(world, state, key, task.Target) || state.Assembly?.Caretaker == true)
            return (world, "cancelled", 0);
        var works = CapitalWorks(key);
        var baseCost = task.Contract > 0 ? task.Contract / task.Stages : OutputOf(state) * task.Amount / 1000;
        var labour = task.Target == null ? 0 : Math.Clamp((world.Regions[_regionIndex[task.Target]].Employment - 95) / 5, 0, 1);
        var materials = Math.Clamp((world.Commodities?.MaterialCost ?? 1) - 1, 0, 1);
        var overrun = works ? .12 * labour + .15 * materials + .0015 * (state.Politics?.Power.Corruption ?? 0) : 0;
        var figure = baseCost * (1 + overrun);
        var political = key is "platformSecurity" or "platformSocial" or "platformMarket" or "electionBias" or "media";
        var expenditure = key is "road" or "rail" or "port" or "industry" or "rescue" or "innovation" or "nationalize" or "priceCap" or "evacuate";
        var cost = expenditure ? figure : 0;
        if (!political && (!CabinetConsent(world, player, task.Id, "budget", "Economy", task.Amount, cost) ||
            state.PublicAccounts?.Law.Status == "Shutdown")) return (world, "rejected", 0);
        if (key is "electionBias" or "media" && player.Charter.Chambers > 0) return (world, "cancelled", 0);
        var regionIndex = task.Target == null ? -1 : _regionIndex[task.Target];
        var local = regionIndex < 0 ? null : world.Regions[regionIndex];
        if (local != null) cost = Math.Min(cost, Math.Max(0, local.NominalOutput) * .05);
        if (key == "priceCap")
        {
            var prices = local!.Accounts!.NextPrices;
            var volume = local.Accounts.Food?.Demand ?? 0;
            cost = Math.Min(cost, volume * (prices.Food - local.PriceIndex));
        }
        if (expenditure && cost <= 0) return (world, "unfunded", 0);
        var cash = FreeCash(state, office);
        var debt = key == "warBonds" ? figure : task.Option switch
        {
            "fund/bonds" => cost,
            "fund/mixed" => Math.Max(0, cost - cash),
            _ => 0
        };
        if (debt > 0 && (state.EconomyReport == null || debt > AvailableCredit(state, office) || state.Budget!.PaymentArrears > 0) ||
            cost - debt > cash) return (world, "unfunded", 0);
        if (debt > 0) state = SubscribeBonds(state, debt);
        if (cost > 0)
        {
            if (key is "evacuate" or "priceCap")
            {
                state = TransferCash(state, -cost);
                var b = state.Budget! with { Transfers = state.Budget.Transfers + cost };
                state = state with { Budget = b, BudgetBalance = b.Balance };
            }
            else state = BookInvestment(state, cost);
        }
        if (local != null && key is not "evacuate")
        {
            var effective = works ? cost * Delivery(state) / (1 + overrun) : cost;
            var share = effective / Math.Max(.001, local.NominalOutput);
            var network = local.Transport;
            var accounts = local.Accounts!;
            var prices = accounts.NextPrices;
            var revised = key switch
            {
                "road" => local with { Transport = network! with { MotorwayQuality = Math.Min(100, network.MotorwayQuality + 30 * share) } },
                "rail" => local with { Transport = network! with { RailQuality = Math.Min(100, network.RailQuality + 30 * share) } },
                "port" => local with { Transport = network! with { PortImprovement = Math.Min(100, network.PortImprovement + 20 * share) } },
                "priceCap" => local with
                {
                    Accounts = accounts with
                    {
                        NextPrices = prices with
                        { Food = Math.Max(local.PriceIndex, prices.Food - cost / accounts.Food!.Demand) }
                    }
                },
                "innovation" => local with { Technology = local.Technology * (1 + .05 * share) },
                _ => local
            };
            world = world with { Regions = world.Regions.SetItem(regionIndex, revised) };
            if (key is "industry" or "rescue") world = CapitalGrant(world, regionIndex, effective, cost);
        }
        else if (key is "foodReserve" or "powerReserve" or "exchange" or "evacuate")
        {
            var orders = state.Directives?.Term == state.GovernmentTerm ? state.Directives : new DomesticOrders(state.GovernmentTerm);
            var rules = orders.Safeguards ?? new CabinetSafeguards();
            var until = LimitDate(on, key == "evacuate" ? 92 : 184);
            var protections = key switch
            {
                "foodReserve" => rules with { Food = until },
                "powerReserve" => rules with { Power = until },
                "exchange" => rules with { Exchange = until },
                _ => rules with { Evacuation = until, District = task.Target }
            };
            state = state with { Directives = orders with { Safeguards = protections } };
        }
        else if (key is "nationalize" or "privatize")
        {
            var rules = state.Institutions!;
            var selling = key == "privatize";
            var areas = OfficeRegions(world, index);
            var assets = areas.Sum(i => (world.Regions[i].Accounts?.ProductiveCapital ?? 0) * world.Regions[i].PriceIndex);
            var shares = rules.Practice.Ownership.Industry;
            var legal = rules.Laws.Ownership.Industry;
            var movement = figure / Math.Max(assets, .001);
            if (assets <= 0 || movement > .05 || movement > (selling ? Math.Min(shares.Public, legal.Public) : Math.Min(shares.Private, legal.Private)))
                return (world, "unfunded", 0);
            if (selling)
            {
                var savings = areas.Sum(i => Math.Max(0, world.Regions[i].Accounts?.HouseholdSavings ?? 0));
                if (savings < figure) return (world, "unfunded", 0);
                state = TransferCash(state, figure);
                movement = -movement;
            }
            var districts = world.Regions.ToBuilder();
            var total = areas.Sum(i => selling ? Math.Max(0, districts[i].Accounts?.HouseholdSavings ?? 0) :
                (districts[i].Accounts?.ProductiveCapital ?? 0) * districts[i].PriceIndex);
            foreach (var i in areas)
            {
                if (districts[i].Accounts is not { } account) continue;
                var share = selling ? -Math.Max(0, account.HouseholdSavings) : account.ProductiveCapital * districts[i].PriceIndex;
                districts[i] = districts[i] with { Accounts = account with { HouseholdSavings = account.HouseholdSavings + figure * share / total } };
            }
            world = world with { Regions = districts.ToImmutable() };
            InstitutionRules Transfer(InstitutionRules r)
            {
                var s = r.Ownership.Industry;
                return r with { Ownership = r.Ownership with { Industry = s with { Private = s.Private - movement, Public = s.Public + movement } } };
            }
            state = state with { Institutions = rules with { Practice = Transfer(rules.Practice), Laws = Transfer(rules.Laws) } };
        }
        else if (key == "creditors")
        {
            var book = state.EconomyReport!.Treasury;
            var dates = BondMaturities.Reconcile(state.Maturities, book)!;
            var amount = Math.Min(dates.ShortTerm[0], figure);
            if (amount <= 0 || state.Budget!.PaymentArrears > 0 || office.Leader.Standing < 40) return (world, "rejected", 0);
            state = state with
            {
                Maturities = dates with
                {
                    ShortTerm = dates.ShortTerm.SetItem(0, dates.ShortTerm[0] - amount),
                    MediumTerm = dates.MediumTerm.SetItem(59, dates.MediumTerm[59] + amount)
                },
                EconomyReport = state.EconomyReport with
                {
                    Treasury = book with
                    { ShortBonds = book.ShortBonds - amount, MediumBonds = book.MediumBonds + amount }
                }
            };
        }
        else if (political)
        {
            var life = state.Politics!;
            var power = life.Power;
            if (key is "media" or "electionBias")
            {
                var regime = state.Institutions!.Government!;
                if (key == "electionBias") regime = regime with { ElectoralBias = Math.Min(20, regime.ElectoralBias + 4) };
                else power = power with { MediaControl = Math.Min(100, power.MediaControl + 5) };
                state = state with
                {
                    Institutions = state.Institutions with { Government = regime },
                    Politics = life with { Power = power, Trust = Math.Max(0, life.Trust - 4) }
                };
            }
            else
            {
                var party = life.Parties.First(x => x.Id == office.Party);
                var program = party.Program;
                var platform = key switch
                {
                    "platformMarket" => program with { Market = Math.Min(100, program.Market + 8), Taxes = Math.Max(0, program.Taxes - 4) },
                    "platformSecurity" => program with { Defence = Math.Min(100, program.Defence + 8), Liberties = Math.Max(0, program.Liberties - 4) },
                    _ => program with { Welfare = Math.Min(100, program.Welfare + 8), Taxes = Math.Min(100, program.Taxes + 4) }
                };
                state = state with
                {
                    Politics = life with
                    {
                        Parties = life.Parties.Replace(party,
                    party with { Program = platform, Cohesion = Math.Max(0, party.Cohesion - 2) })
                    }
                };
            }
        }
        return (world with { Countries = world.Countries.SetItem(index, state) }, "implemented", key == "warBonds" ? debt : cost);
    }
}
