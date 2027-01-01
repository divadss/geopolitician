using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CivilProtection
{
    internal static string Title(string kind) => kind switch
    {
        "quake" => "Earthquake",
        "aftershock" => "Aftershock",
        "tsunami" => "Tsunami",
        "eruption" => "Volcanic eruption",
        "ash" => "Volcanic ash",
        "fire" => "Wildfire",
        "smoke" => "Smoke",
        "flood" => "River flood",
        "flash" => "Flash flood",
        "thaw" => "Snowmelt flood",
        "breach" => "Dam failure",
        "cyclone" => "Tropical cyclone",
        "surge" => "Storm surge",
        "landslide" => "Landslide",
        "heat" => "Heatwave",
        "cold" => "Cold wave",
        "snow" => "Snowstorm",
        "hail" => "Hailstorm",
        "tornado" => "Tornado",
        "drought" => "Drought",
        _ => kind
    };

    internal static DisasterImpact Assess(CountryState country, RegionState r,
        RegionDefinition def, DisasterAtlas.Cell cell, HazardWave wave, long population, double usd, int seed, int available)
    {
        var orders = country.Directives?.Term == country.GovernmentTerm ? country.Directives : null;
        var response = orders?.DisasterResponse;
        var annual = 12e6 * Math.Max(0, r.NominalOutput) / Math.Max(1, population) / usd;
        var means = Math.Clamp(Math.Log(1 + annual / 450) / 4.2, 0, 1);
        var delivery = r.Community?.Delivery ?? .25 + .65 * means;
        var protection = r.District?.Insurance?.Protection ?? delivery;
        var regulation = Math.Clamp(.55 * means + .25 * protection + .2 * delivery, 0, 1);
        var priority = country.Budget is { Cash: > 0, PaymentArrears: <= 0 } ? orders?.Prevention : null;
        if (priority == "standards") regulation = Math.Min(1, regulation + .09 * protection);
        var strength = wave.Strength;
        var emergency = response == "emergency" || response != "local" && strength >= .62;
        var teams = emergency ? (int)Math.Min(available, Math.Ceiling(population * strength * strength * .004)) : 0;
        var military = Math.Min(.09, teams * 25d / population);
        var funded = country.Budget is { Cash: > 0 } budget ? Math.Clamp(budget.Cash / Math.Max(.001, budget.Revenue), 0, 1) : 0;
        var rescue = Math.Clamp(.39 * delivery + .29 * r.HealthCoverage + .16 * protection + military
            + (emergency ? .06 : 0) + (response is "reserves" || response == null && emergency ? .1 * funded : 0)
            - .25 * (r.Hazard?.Communications ?? 0), 0, 1);
        var warning = wave.Kind is "quake" or "aftershock" or "tornado" or "landslide" ? 0 :
            (wave.Kind is "flash" or "tsunami" or "breach" ? .48 : .88) * Math.Min(1, .5 * rescue + .5 * protection + (priority == "warning" ? .2 : 0));
        var severity = Math.Pow(strength, 3);
        var water = wave.Kind is "flood" or "thaw" or "flash" or "tsunami" or "breach" or "surge";
        var exposure = Math.Clamp(40000 / Math.Max(1, def.AreaKm2), .18, 1);
        var (lethality, destruction, displacement) = wave.Kind switch
        {
            "quake" or "aftershock" => (.145 * Math.Pow(1 - .93 * regulation, 4) * Math.Min(1, strength * 1.2), .42, .55),
            "tsunami" => (.065 * Math.Pow(1 - .85 * regulation, 2), .26, .08),
            "cyclone" => (.0021, .18, .24),
            "surge" or "breach" => (.003, .26, .31),
            "flood" or "thaw" => (.00009, .095, .22),
            "flash" => (.00048, .055, .074),
            "landslide" or "eruption" => (.003, .11, .13),
            "fire" => (.00009, .047, .035),
            "drought" => (0d, .004, .022),
            "heat" or "cold" => (.00032, 0d, 0d),
            "smoke" or "ash" => (.000025, 0d, .001),
            "tornado" => (.00014, .02, .014),
            _ => (.000018, .012, .007)
        };
        double Roll(string key) => RandomEventCalendar.Sample(seed, wave.Date, key, wave.Incident + "/" + r.Id + "/" + wave.Kind);
        var footprint = severity * (wave.Kind is "drought" or "heat" or "cold" ? 1 : Math.Sqrt(exposure))
            * (.8 + .4 * Roll("footprint"));
        var accident = destruction > .05 && strength > .64 && Roll("accident") < def.IndustrialShare * strength * (1 - regulation * .72);
        var mitigation = water && cell.Reservoir && wave.Kind != "breach" ? 1 - .3 * protection : 1;
        if (water && priority == "barriers") mitigation *= 1 - .3 * protection;
        var damage = Math.Min(.55, footprint * destruction * (1 - .67 * regulation) * mitigation + (accident ? .009 : 0));
        var affected = footprint * population;
        var cut = Math.Min(.84, (water ? .43 : wave.Kind == "drought" ? .75 : destruction > 0 ? .09 : 0) * footprint * (1 - .65 * delivery));
        var deaths = Math.Min(population - 1, (long)Math.Round(affected * (lethality + (accident ? .00002 : 0)) *
            (1 - .76 * rescue) * (1 - warning) * mitigation));
        var injured = Math.Min(population - deaths, (long)Math.Round(deaths * 2.4 + damage * population * .021));
        var homeless = Math.Min(Math.Max(0, population - deaths - (r.Hazard?.Homeless ?? 0)), (long)Math.Round(affected * displacement * (1 - .64 * regulation)));
        var evacuated = Math.Min(population - deaths, (long)Math.Round(affected * displacement * (.27 * rescue + warning * 2)));
        var assets = (r.Accounts?.ProductiveCapital ?? r.RealOutput * 30) * (1 - (r.Hazard?.Damage ?? 0)) * damage / usd;
        return new(wave.Incident, wave.Date, country.Id, r.Id, wave.Kind, strength, deaths, injured, evacuated,
            homeless, damage, assets, rescue, cut, emergency, accident, teams);
    }

    internal static RegionState Apply(RegionState region, DisasterImpact hit, long population)
    {
        var old = region.Hazard;
        var s = hit.Strength * hit.Strength;
        var drought = hit.Kind == "drought";
        var ash = hit.Kind == "ash";
        var fire = hit.Kind == "fire";
        var smoke = hit.Kind == "smoke";
        var snow = hit.Kind == "snow";
        var days = drought ? 155 : fire ? 35 : ash || smoke ? 6 : 8 + (int)(hit.Damage * 350);
        var end = hit.Date.AddDays(days);
        var harm = hit.Damage;
        var fumes = ash || smoke ? s * .23 : 0;
        var water = hit.WaterLoss;
        var illness = water * (1 - hit.Response) * .44 + fumes;
        var food = Math.Max(0, region.FoodStock) * Math.Min(.45, harm * 1.4);
        var acute = Math.Min(.8, (double)hit.Injured / population * 60 + illness);
        var shock = harm + (hit.IndustrialAccident ? .18 : 0);
        static double Add(double? existing, double addition) => Math.Clamp((existing ?? 0) + addition, 0, .95);
        var loss = new HazardLoss(hit.Incident, old != null && old.Until > end ? old.Until : end,
            Add(old?.Damage, harm * (1 - (old?.Damage ?? 0))), (old?.Deaths ?? 0) + hit.Deaths,
            Math.Min(population, (old?.Homeless ?? 0) + hit.Homeless),
            Add(old?.Power, shock * 3 + (hit.Kind is "heat" or "cold" ? .13 * s : 0)),
            Add(old?.Communications, shock * 2.2), Add(old?.Road, harm * 3.2 + (snow ? .43 * s : 0)),
            Add(old?.Rail, harm * 2.3 + (snow ? .19 * s : 0)),
            Add(old?.Port, harm * (hit.Kind is "tsunami" or "surge" ? 6 : 2)),
            Add(old?.Airport, harm * 2 + (ash ? .74 * s : snow ? .35 * s : 0)),
            Add(old?.Harvest, s * (drought ? .72 : fire || hit.Kind == "hail" ? .38 : smoke ? 0 : .11) + harm),
            Add(old?.Care, acute), Add(old?.Water, water), Add(old?.Disease, illness),
            Add(old?.Production, shock * 1.4 + fumes * .14 + water * .09 + (snow ? .08 * s : 0)),
            (old?.FoodLost ?? 0) + food, fire || old?.Fire == true);
        return region with { Hazard = loss, FoodStock = region.FoodStock - food };
    }

    internal static HazardLoss? Carry(HazardLoss old, DateOnly date)
    {
        if (old.Until < date) return null;
        var k = Math.Clamp((old.Until.DayNumber - date.DayNumber + 1) / 30d, .06, .82);
        return old with
        {
            Damage = 0,
            Deaths = 0,
            FoodLost = 0,
            Fire = false,
            Homeless = (long)(k * old.Homeless),
            Power = old.Power * k,
            Communications = old.Communications * k,
            Road = old.Road * k,
            Rail = old.Rail * k,
            Port = old.Port * k,
            Airport = old.Airport * k,
            Harvest = old.Harvest * k,
            Care = old.Care * k,
            Water = old.Water * k,
            Disease = old.Disease * k,
            Production = old.Production * k
        };
    }

    internal static DisasterCover Settle(DisasterCover? old, double savings, double output, double loss,
        double investment, double delivery, double business = 0, string? prevention = null)
    {
        var target = Math.Clamp(delivery * (.55 + investment) + (prevention switch
        {
            "standards" => .21,
            "warning" => .13,
            "barriers" => .16,
            _ => 0
        }), 0, .98);
        var protection = .98 * (old?.Protection ?? delivery) + .02 * target;
        var backing = Math.Max(0, savings) + .25 * Math.Max(0, business);
        var balance = Math.Max(0, Math.Min(backing, old?.Reserve ?? .06 * output));
        var premium = Math.Clamp(.002 * output * delivery, 0, Math.Max(0, Math.Min(backing, .3 * output) - balance));
        var paid = Math.Min(balance, loss * output * 2);
        return new(protection, balance + premium - paid, premium, paid);
    }
}
