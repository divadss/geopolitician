using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PrimarySector
{
    internal static RuralPolicy? Active(WorldState world, CountryState c)
    {
        if (c.LandPolicy is not { } p) return null;
        var player = world.PlayerStates?.Find(c.Id);
        if (player is { HasExecutive: true, InOffice: true } && player.Office?.Leader.Mandate == p.Mandate &&
            p.Term == c.GovernmentTerm) return p;
        return p.Grants.IsDefaultOrEmpty ? null : new(0, 0, Grants: p.Grants);
    }

    private readonly record struct Inputs(double Oil, double Gas, double Pressure, double Technology, double Investment,
        double Finance, double Callups, double Labour, double Port, double Price, double DieselPrice, double NitrogenPrice, double AmmoniaUse,
        double Fertiliser, double N, double Feed, double Governance, double Migrants, double Mechanisation,
        double Seeds, double Irrigation, double Barns, double Support, double Diesel, double Mill, double Plant,
        RuralPolicy? Policy, bool Emergency);

    // Gas accounts for an estimated 70% of the variable cost of ammonia.
    // The last settled product price can cover that bill. Physical gas and
    // power shortages still reduce output even if sales are profitable.
    internal static double AmmoniaUtilisation(double gasPrice, double nitrogenPrice)
    {
        const double gasShare = .70;
        var cost = 1 + gasShare * (gasPrice - 1);
        return Math.Clamp(1 + .22 * (nitrogenPrice - cost) / gasShare, .42, 1.05);
    }

    // Farm protests also follow low producer prices during a glut. They affect
    // approval and hiring, but do not by themselves justify withholding food.
    internal static bool SupplyEmergency(CountryState country) =>
        country.Primary is { Balance: < .93, Stock: < 1.8 } || country.Development?.Observation.Shortfall >= .10;

    private static Inputs Factors(WorldState world, CountryState c, DefenseState? force, RuralPolicy? policy)
    {
        var energy = world.Power?.Countries.GetValueOrDefault(c.Id);
        double Supply(int k) => energy?.Fuels[k] is { Demand: > 0 } b ? Unit(b.Used / b.Demand) : 1;
        double Price(int k) => world.Power is { } p ? Math.Clamp(p.Prices[k], .3, 5) : 1;
        var d = c.Development;
        var e = c.EconomyReport;
        var a = c.Primary;
        var workers = e?.Labour.Workforce ?? 0;
        var service = Unit(Share(force?.MobilizedPersonnel ?? 0, workers));
        var turnover = Unit(Share(e?.Labour.Vacancies ?? 0, workers));
        var exposure = e?.Funding?.Stress ?? 0;
        var incoming = d?.Observation.Population ?? 0;
        var migrants = world.Migration?.Flows.Where(f => f.ToCountryId == c.Id && f.FromCountryId != c.Id)
            .Sum(f => (double)f.Moved) ?? 0;
        var auto = world.PlayerStates?.Find(c.Id) is not { HasExecutive: true, InOffice: true };
        var emergency = (auto || policy?.Emergency == true) && SupplyEmergency(c);
        double Paid(string key) => policy is { Grants.IsDefaultOrEmpty: false }
            ? (policy.Grants.FirstOrDefault(g => g.Name == key)?.Level ?? 0) / 5d : 0;
        var rights = c.Institutions?.Practice.Axes.Economic.PropertyRights ?? 62;
        return new(Supply(3), Supply(1), turnover, Unit(d?.Education ?? .55), Unit((d?.InvestmentShare ?? .2) * 3.5),
            Unit(1 - exposure), service, Math.Clamp(1 - .38 * turnover - 1.6 * service, .25, 1),
            force?.Approaches is { } sea ? (1 - sea.Interdiction) * (1 - .35 * sea.Mines) : 1,
            a?.Timber.Price ?? 1, Price(3), a?.Nitrogen.Price ?? 1,
            AmmoniaUtilisation(Price(1), a?.Nitrogen.Price ?? 1),
            c.Progress?.Chains.FirstOrDefault(s => s.Sector == "Fertiliser")?.MaterialCoverage ?? 1,
            a?.Nitrogen.Coverage ?? 1, a?.Feed.Coverage ?? 1, Unit(rights / 100),
            Unit(Share(migrants * 110, incoming)), Paid("machinery"), Paid("seeds"), Paid("irrigation"),
            Paid("storage"), Paid("subsidy"), Paid("diesel"), Paid("mills"), Paid("plant"), policy, emergency);
    }

    // A distribution hub also supplies customers outside the district. Net
    // out deliveries from elsewhere so reselling a shipment in transit cannot
    // improve the local farmers' terms. Private pantries are off the market.
    internal static double FarmGate(double stock, FoodAccounts? food, double expenses)
    {
        var available = Math.Max(0, stock - (food?.HouseholdStock ?? 0));
        var demand = food == null ? 0 : food.Demand +
            Math.Max(0, food.Exports - food.Imports - food.AidReceived);
        var months = Share(available, demand);
        return Math.Clamp(1 + .21 * (1 - Unit(months / 4)) - .12 * Unit(months / 10) +
            .24 * (expenses - 1), .78, 2);
    }

    // Costs and farm-gate prices are indices, not cash flows. Use the same
    // cost share for farm income, planting, financial stress and protests.
    internal static double NetFarmReturn(double gate, double expenses) =>
        Math.Clamp(gate - .44 * (expenses - 1), .5, 1.4);

    private static RuralDistrict Landscape(RuralDistrict previous, Basis baseline, RegionState r, RegionDefinition def,
        Inputs input, DateOnly month, int seed, bool occupation, double harvestShock, bool fire)
    {
        var old = previous.Farm;
        var start = baseline.District;
        var land = previous.Land;
        var c = r.Community;
        var stress = Unit(c?.Stress ?? 0);
        var dry = Unit(c?.DroughtStress ?? 0);
        var irrigation = Unit(land.Irrigation + .04 * input.Irrigation);
        var drought = Unit(.6 * dry + .4 * stress);
        var rain = c?.Rainfall ?? 1;
        var pumping = (.3 + .7 * Unit(r.EnergyCoverage)) * (1 - (c?.Resilience?.IrrigationShortage ?? 0));
        var needed = (land.Fields * (300 + 350 * dry) * irrigation + land.Pasture * old.Herd * 2.6);
        var municipal = .5 * (c?.Urban ?? def.OpeningUrban ?? .3) + .5 * def.IndustrialShare;
        var waterStress = Unit(drought * (.55 + .38 * municipal) + .32 * (1 - pumping) * irrigation);
        var drawn = needed * pumping * (1 - .5 * waterStress);
        var cost = drawn * (.34 + .4 * (1 - (c?.Resilience?.Groundwater ?? 1))) / 1e9;
        var deforested = land.BaseWoods > 0 ? Unit(1 - land.Woods / land.BaseWoods) : 0;
        var fallow = Unit(1 - Share(land.Fields, land.BaseFields));
        var intensive = Unit(Share(land.Fields, land.Area) + .28 * old.Machinery);
        var salt = Unit(land.Salt + .0013 * irrigation * stress - .001 * land.Salt * rain);
        var erosion = Unit(land.Erosion + .0012 * (deforested + dry + Math.Max(0, rain - 1.1)) * intensive -
            land.Erosion * (.003 + .008 * fallow));
        var fertility = Math.Clamp(land.Fertility + .007 * (start.Land.Fertility - land.Fertility) +
            .001 * fallow - .00032 * intensive * intensive - .0006 * (salt + erosion), .39, 1.12);
        var area = land.Area;
        var free = Math.Max(0, area - land.Built - land.Pasture - land.Woods - land.Fields);
        var expansion = Math.Min(.00006 * area * Unit((c?.Urban ?? 0) - .25), free + land.Fields);
        var fields = land.Fields - Math.Max(0, expansion - free);
        var pasture = land.Pasture;
        var cleared = 0d;
        if (month.Month == 1)
        {
            var pressure = (r.Accounts?.Food?.Cultivation ?? 1) - Share(fields, Math.Max(.001, land.BaseFields));
            var change = fields * Math.Clamp(.16 * pressure + .007 * (NetFarmReturn(old.Gate, old.Cost) - 1) -
                .035 * old.Failures + .015 * input.Seeds, -.025, .02);
            var unused = Math.Max(0, free - expansion);
            if (change > 0)
            {
                var grass = Math.Min(.012 * pasture, Math.Max(0, change - unused));
                pasture -= grass;
                var protectedWoods = land.Woods * ((input.Policy?.Protected ?? 10) / 100d);
                cleared = Math.Min(Math.Max(0, land.Woods - protectedWoods - land.Young) * .007,
                    Math.Max(0, change - unused - grass));
                fields += Math.Min(change, unused + grass + cleared);
            }
            else fields += change;
        }
        land = land with
        {
            Built = land.Built + expansion,
            Fields = fields,
            Pasture = pasture,
            Permanent = Math.Min(land.Permanent, fields),
            Irrigation = IrrigationModel.AfterPlanting(land.Fields * irrigation, fields),
            Salt = salt,
            Erosion = erosion,
            Fertility = fertility,
            FarmWaterStress = waterStress,
            Water = drawn,
            Pumping = cost
        };
        var forest = Forest(previous.Forest, ref land, cleared, input, r, def, month, seed, occupation, fire);
        var logistics = 1 - InfrastructureLedger.Transport(r);
        var damage = Math.Max(occupation ? .58 : 0, Math.Max(InfrastructureLedger.Industry(r),
            Math.Max(.45 * (1 - logistics), old.Damage * (.975 - .06 * input.Investment))));
        var small = 1 - start.Farm.Machinery;
        var credit = Unit(.65 * input.Finance + .35 * input.Governance - .32 * old.Debt - .13 * small);
        var adoption = Unit(credit * input.Investment * (.4 + input.Technology));
        var age = Unit(old.Age + .0012 * (.6 + input.Pressure) - .0025 * (adoption + .3 * input.Support));
        var machinery = Unit(old.Machinery + .0018 * adoption * (1 - old.Machinery) + .055 * input.Mechanisation -
            .001 * old.Machinery * (1 - credit));
        var skills = Unit(old.Skills + .004 * (input.Technology - old.Skills) + adoption * .0028);
        var quality = Unit(old.Seed + .024 * adoption * (1 - old.Seed) + .032 * input.Seeds);
        var season = .26 * Math.Cos((month.Month - (def.Latitude > 0 ? 8 : 2)) * Math.PI / 6);
        var visiting = (.012 + .05 * input.Migrants) * input.Labour * (1 + season);
        var labour = Unit(input.Labour + visiting - .23 * Math.Max(0, age - .42) - .22 * old.Failures - damage * .4);
        var nutrient = Math.Min(input.Fertiliser, input.N);
        var expenses = Math.Clamp(1 + .14 * machinery * (input.DieselPrice - 1) + .09 * (input.NitrogenPrice - 1) +
            .17 * (1 - nutrient) + .28 * (1 - labour) + .12 * (1 - logistics) + .12 * waterStress + .1 * small -
            .18 * input.Diesel - .18 * input.Support, .64, 2.6);
        var food = r.Accounts?.Food;
        var gate = FarmGate(r.FoodStock, food, expenses);
        var gap = 1 - NetFarmReturn(gate, expenses);
        var debt = Unit(old.Debt * .996 + .032 * gap + .013 * damage - .01 * input.Support);
        var failures = Unit(.88 * old.Failures + .08 * Math.Max(0, debt - .45) + .045 * Math.Max(0, .35 - credit));
        var protest = Unit(.925 * old.Protest + .13 * Math.Max(0, gap - .09) + .12 * failures);
        var disease = RandomEventCalendar.Sample(seed, month, def.Id, "herd-disease") < .0012 * (1.4 - r.HealthCoverage);
        var grazing = land.BasePasture > 0 ? Math.Min(1, pasture / land.BasePasture) : 1;
        var herd = Math.Clamp(old.Herd + (.012 + .013 * adoption) * (1 - old.Herd) - .045 * (1 - input.Feed) -
            .016 * (1 - grazing) - .01 * damage - (disease ? .23 : 0), .15, 1.18);
        var available = (1 - previous.Aquaculture - previous.Marine) * (1 - .14 * dry) +
            previous.Marine * input.Port * (.25 + .75 * input.Oil) * logistics +
            previous.Aquaculture * (.72 + .28 * input.Feed) * (.8 + .2 * pumping);
        var effort = Math.Clamp(1 + .21 * (1 - Unit(Share(r.FoodStock, 2 * (food?.Demand ?? 0)))) -
            .13 * (input.DieselPrice - 1) + .09 * (input.Investment - .65), .7, 1.28);
        available = Math.Max(0, available);
        var fish = previous.AnnualCatch / 12 * available * (previous.Aquaculture +
            (1 - previous.Aquaculture) * previous.FishingStock * effort);
        var stock = Math.Clamp(previous.FishingStock + .063 * (1 - previous.FishingStock) +
            .067 * (1 - previous.Aquaculture) * (1 - available * effort) -
            .0012 * previous.Marine * (1.2 - input.Governance) * available, .38, 1.05);
        var panic = Unit(.7 * old.Panic + .22 * (food?.Nutrition?.Deficit ?? 0) + .16 * Math.Max(0, harvestShock) + .18 * damage);
        var farm = old with
        {
            Machinery = machinery,
            Skills = skills,
            Age = age,
            Seed = quality,
            Credit = credit,
            Labour = labour,
            Debt = debt,
            Failures = failures,
            Protest = protest,
            Herd = herd,
            Damage = damage,
            Recovery = disease ? .6 : Math.Min(1, old.Recovery + .036),
            Gate = gate,
            Cost = expenses,
            Panic = panic,
            SeasonalWorkers = visiting,
            NitrogenCoverage = input.N,
            Storage = old.Storage * (1 + .035 * input.Barns),
            StorageQuality = Unit(old.StorageQuality + .02 * input.Barns),
            TargetStock = input.Policy?.Days ?? 30,
            Feed = input.Feed
        };
        return previous with { Land = land, Farm = farm, Forest = forest, FishingStock = stock, FishTonnes = fish };
    }
}
