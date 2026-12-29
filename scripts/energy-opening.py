"""Build World 2000 energy inputs from OWID and the archived research packets."""
import csv
import hashlib
import json
import math
from pathlib import Path
from statistics import median
import sys

root = Path(__file__).resolve().parents[1]
source = Path(sys.argv[1])
with source.open(encoding="utf-8") as csv_file:
    # OWID reports Kosovo separately but leaves its ISO code empty.
    rows = {r["iso_code"] or "KOS": r for r in csv.DictReader(csv_file)
            if r["year"] == "2000" and (r["iso_code"] or r["country"] == "Kosovo")}
atlas = json.loads((root / "web/public/maps/atlas.json").read_text(encoding="utf-8"))["countries"]
research = root / "data/research/inbox/m5-energy-balances"
pilot = research / "pilot-eu-energy-balances-and-electricity-flows-1999-2001/packet.json"
observed = {(r["subject"]["id"], r["metric"]): r["value"] for r in json.loads(pilot.read_text(encoding="utf-8"))["records"]
            if r["period"]["start"].startswith("2000") and r["unit"] == "GWh" and r["status"] == "documented"}


def balances(batch, *, allow_partial=(), estimates=False, allow_broader=()):
    """Keep annual observations in TWh. Convert physical supplies only with their own heat values."""
    data = {}
    packet = json.loads((research / batch / "packet.json").read_text(encoding="utf-8"))
    per_twh = {"TWh": 1, "TJ": 3600, "billion_kWh": 1, "MWh": 1e6, "GWh": 1000, "kWh": 1e9,
               "ktoe": 3600 / 41.868, "toe": 3600 / .041868}
    quantities = {"PLW": ("L", 1, "MJ/L"), "TUV": ("kL", 1000, "MJ/L"), "MHL": ("t", 1000, "MJ/kg")}
    for r in packet["records"]:
        country = r["subject"]["id"]
        metric = r["metric"].removeprefix("energy.")
        period = r["period"]
        if not period["end"].startswith("2000") or period["kind"] == "as-of":
            continue  # Adjacent years and installed capacity only document estimates.
        dates = (period["start"], period["end"])
        annual = dates == ("2000-01-01", "2000-12-31") or (country == "PLW" and dates == ("1999-10-01", "2000-09-30"))
        mapped = r["subject"]["mapping"]
        status = r["status"]
        values = data.setdefault(country, {})
        if (not annual or (status not in ("published-estimate", "documented") and not (estimates and status == "qualified-estimate"))
                or not (mapped == "exact" or mapped == "source-narrower" and country in allow_partial
                        or mapped == "source-broader" and country in allow_broader) or metric in values
                or r["value"] < 0 or not math.isfinite(r["value"])):
            raise ValueError(f"Invalid energy observation {r['id']}")
        unit = r["unit"]
        if country == "FSM" and metric == "oil.diesel.generation":
            continue  # Subset of fuel use, already included in EIA's national series.
        if country in quantities and metric.startswith("oil."):
            qty, factor, heat = quantities[country]
            calorific = metric.startswith("oil.mj-per-")
            if unit != (heat if calorific else qty):
                raise ValueError(f"Unexpected unit in {r['id']}")
            values[metric] = r["value"] if calorific else r["value"] * factor
        else:
            values[metric] = r["value"] / per_twh[unit]
    return data


def opening_reserves():
    """Proved reserves at end-1999. Omit unpublished carriers rather than zeroing them."""
    directory = research.parent / "m5-strategic-resources"
    opec = "opec-proven-oil-gas-and-eia-heat-content-1999"
    annual = "eia-international-energy-annual-reserves-2000"
    us = "eia-historical-country-production-and-usa-proved-reserves-1999-2001"
    oil = "resources.crude-oil.reserves.proved"
    gas = "resources.natural-gas.reserves.proved"
    dry = "resources.natural-gas.reserves.expected-dry-output"
    volume = "resources.dry-gas.production.volume"
    energy = "resources.dry-gas.production.energy"
    units = {oil: "million_barrels", gas: "billion_standard_cubic_metres", dry: "billion_cubic_feet",
             volume: "billion_cubic_metres", energy: "TJ"}
    observations = {}
    for batch in (opec, us, annual):
        packet = json.loads((directory / batch / "packet.json").read_text(encoding="utf-8"))
        for r in packet["records"]:
            code, key = r["subject"]["id"], r["metric"]
            if batch == us and (code != "USA" or key not in (oil, dry) or r["period"]["end"] != "1999-12-31"):
                continue
            is_flow = key in (energy, volume)
            end = "2000-01-01" if batch == annual and not is_flow else "1999-12-31"
            start = "1999-01-01" if is_flow else end
            mapping = "source-broader" if batch == annual and code == "SRB" else "exact"
            unit, factor = units[key], 1
            if batch == annual and not is_flow:
                # Normalize to million barrels or billion cubic metres.
                unit, factor = {oil: ("billion_barrels", 1000), gas: ("trillion_cubic_feet", 28.316846592)}[key]
            values = observations.setdefault(code, {})
            if (r["period"]["start"] != start or r["period"]["end"] != end
                    or r["unit"] != unit or r["subject"]["mapping"] != mapping
                    or r["status"] not in ("published-estimate", "documented") or r["value"] <= 0
                    or not math.isfinite(r["value"])):
                raise ValueError(f"Invalid reserve input {r['id']}")
            if batch == opec and code == "USA" and key in (oil, gas):
                continue  # The dated US national account takes precedence.
            if key in values:
                raise ValueError(f"Duplicate reserve input {r['id']}")
            values[key] = r["value"] * factor

    heat = {code: v[energy] / v[volume] / 3600 for code, v in observations.items() if energy in v or volume in v}
    typical_heat = median(heat.values())
    reserves = {}
    for code, values in observations.items():
        fields = {}
        if oil in values:
            fields["oilReserves"] = values[oil] * 1.7  # million barrels at 1.7 MWh per barrel
        if gas in values or dry in values:
            bcm = values[dry] * .028316846592 if dry in values else values[gas]
            fields["gasReserves"] = bcm * heat.get(code, typical_heat)
        reserves[code] = fields
    return reserves


def reconcile(code, supply, use):
    if not math.isclose(supply, use, abs_tol=1e-10):
        raise ValueError(f"{code}: energy imbalance {supply} vs {use} TWh")


eia = balances("eia-world-fuel-and-electricity-2000", allow_broader=("SAH",))
# EIA and UN WPP cover Western Sahara as a whole. The separate administration
# represents only the part mapped to SAH. Keep a single population share for all flows.
ages = json.loads((root / "data/catalogs/age-profiles-2000.json").read_text(encoding="utf-8"))
fraction = next(c["population"] for c in atlas if c["id"] == "SAH") / sum(ages["SAH"])
if not 0 < fraction < 1:
    raise ValueError("Unexpected Western Sahara population coverage")
eia["SAH"] = {k: v * fraction for k, v in eia["SAH"].items()}
prk = balances("prk-coal-balance-and-trade-2000")["PRK"]
lie = balances("liechtenstein-energy-balance-2000")["LIE"]
balkans = balances("serbia-montenegro-kosovo-balances-2000", allow_partial=("SRB",))
small = balances("microstates-energy-2000", allow_partial=("TUV", "MHL"), estimates=True)
vatican = balances("vat-italian-power-and-gas-supply-1998-2000", estimates=True)["VAT"]
reserves = opening_reserves()


def small_grid(code):
    s = small[code]
    demand = s.get("electricity.consumption")
    generation = [0.] * 8
    if code == "SMR":
        # Imports balance all deliveries and losses without local generation.
        reconcile(code, s["electricity.imports"], demand + s["electricity.losses"])
    elif code == "MCO":
        generation[7] = s["electricity.delivered"]
        reconcile(code, s["electricity.generation.other"], s["electricity.own-use"] + generation[7])
    elif code == "AND":
        generation[4] = s["electricity.generation.all"]
        reconcile(code, generation[4] + s["electricity.imports.esp"] + s["electricity.imports.fra"], demand)
    elif code == "TUV":
        generation[2] = s["electricity.generation.funafuti"]
        demand = s["electricity.consumption.funafuti"]
    else:
        generation[2] = s["electricity.generation.all"]
        if code in ("FSM", "MHL"):
            # Approximate end use on isolated grids using the observed share in Funafuti.
            tuv = small["TUV"]
            demand = generation[2] * tuv["electricity.consumption.funafuti"] / tuv["electricity.generation.funafuti"]
    return generation, demand


def island_oil(code):
    # Imports in litres or domestic use in kg, times MJ per unit.
    s = small[code]
    if code == "MHL":
        return sum(s["oil.consumption." + k] * s["oil.mj-per-kg." + k]
                   for k in ("diesel", "petrol", "kerosene", "lpg")) / 3.6e9
    products = ("diesel", "petrol", "avgas" if code == "PLW" else "kerosene")
    return sum(s["oil.imports." + k] * s["oil.mj-per-litre." + k] for k in products) / 3.6e9


# Reconciled supplier statements. Keep captive generation on both sides
# of the balance. Simulated losses apply only once on delivery.
supplier_balances = {}
with (root/'data/research/grid-supply-2000.tsv').open(encoding='utf-8') as file:
    for row in csv.DictReader(file, delimiter='\t'):
        key = row['id']
        diesel, hydro, imports, sent, biomass = (
            int(row[f]) for f in ('dieselMWh','hydroMWh','importsMWh','sentOutMWh','captiveBiomassMWh'))
        loss = float(row['lossPct']) / 100
        if (key in supplier_balances or key not in rows or min(diesel, hydro, imports, biomass) < 0
                or sent != diesel + hydro + imports or sent <= 0 or not 0 <= loss < 1):
            raise ValueError(f"{key}: inconsistent electricity supply")
        generation = [0, 0, diesel/1e6, 0, hydro/1e6, 0, 0, biomass/1e6]
        supplier_balances[key] = (row['source'], generation, (sent*(1-loss) + biomass)/1e6)

catalog = {}
for country in atlas:
    code = country["id"]
    row = rows.get(code, {})
    def value(key):
        return float(row.get(key) or 0)
    gross = value("electricity_generation")
    demand = value("electricity_demand") or gross
    source_name = "OWID"
    generation = [value(k + "_electricity") for k in ("coal", "gas", "oil", "nuclear", "hydro", "wind", "solar", "other_renewable")]
    def eu(key):
        return observed.get((code, "energy.electricity.generation.gross." + key), 0) / 1000
    if eu("all") > 0:
        source_name = "Eurostat"
        generation = [eu(k) for k in ("solid-fossil", "natural-gas", "oil-and-petroleum", "nuclear-heat", "hydro", "wind", "solar-photovoltaic")]
        generation.append(max(0, eu("renewables-and-biofuels") - sum(generation[4:])))
        generation[2] += max(0, eu("all") - sum(generation))
        gross = eu("all")
    if "electricity.net-generation" in eia.get(code, {}):
        data = eia[code]
        source_name = "EIA" if code != "SAH" else "EIA (estimated share)"
        gross = data["electricity.net-generation"]
        demand = data["electricity.net-consumption"]
        reconcile(code, gross + data["electricity.imports"], demand + data["electricity.distribution-losses"] + data["electricity.exports"])
        reconcile(code, gross, data["electricity.net-generation.fossil"])
        # All three grids report zero coal and gas use. Allocate fossil output to liquids.
        reconcile(code, data["consumption.coal"] + data["consumption.dry-natural-gas"], 0)
        generation = [0, 0, gross, 0, 0, 0, 0, 0]
    elif code in supplier_balances:
        source_name, generation, demand = supplier_balances[code]
        gross = sum(generation)
    elif code == "LIE":
        source_name = "AVW"
        gross = lie["electricity.generation"]
        demand = lie["electricity.consumption"]
        hydro = sum(v for k, v in lie.items() if k.startswith("electricity.hydro."))
        generation = [0, lie["electricity.natural-gas"], 0, 0, hydro, 0, lie["electricity.solar"], lie["electricity.biogas"]]
        reconcile(code, gross, sum(generation))
        reconcile(code, gross + lie["electricity.imports"], demand)
    elif code == "SRB":
        # The opening government includes Montenegro. Kosovo has its own accounts.
        me = balkans[code]
        source_name = "OWID + UNECE"
        generation[0] += me["montenegro.electricity.thermal"]
        generation[4] += me["montenegro.electricity.hydro"]
        gross += me["montenegro.electricity.thermal"] + me["montenegro.electricity.hydro"]
        demand += me["montenegro.electricity.total"]
        reconcile(code, me["montenegro.electricity.thermal"] + me["montenegro.electricity.hydro"] +
                  me["montenegro.electricity.import"], me["montenegro.electricity.total"])
    elif code == "KOS":
        reconcile(code, gross, small[code]["electricity.generation.all"])
        reconcile(code, gross + small[code]["electricity.net-imports"], demand)
    elif code in small:
        generation, demand = small_grid(code)
        gross = sum(generation)
        source_name = {"AND": "BUR4", "MCO": "IMSEE", "SMR": "PEN", "FSM": "FSM Statistics",
                       "PLW": "Palau Statistics", "TUV": "PIREP (Funafuti)", "MHL": "RMI UNFCCC",
                       "TLS": "Estimated"}[code]
    elif not row.get("electricity_generation") or demand <= 0:
        source_name = "Estimated"
        demand = country["population"] * min(8500, 320 + .26 * (country.get("gdpPerCapita") or 0)) / 1e9
        # The Vatican imported its electricity from Italy. The reported zero
        # production in 1998 is a proxy for 2000, not a zero demand reading.
        gross = vatican["electricity.generation.all"] if code == "VAT" else demand * .94
        generation = [0,0,gross,0,0,0,0,0]
    if sum(generation) > 0:
        generation = [v*gross / sum(generation) for v in generation]
    elif gross:
        generation[2] = gross
    fuels = ("oil","gas","coal")
    output = [value(k + "_production") for k in fuels]
    use = [value(k + "_consumption") for k in fuels]
    primary = value("primary_energy_consumption") or max(demand, gross) * 3.2
    inputs = [generation[2]/.34,generation[1]/.45,generation[0]/.37]
    missing = any(not row.get(k + "_consumption") for k in fuels)
    fuel_source = None
    if code == "FSM":
        fuel_source = "EIA"
        use = [eia[code]["consumption.petroleum-and-liquids"], 0, eia[code]["consumption.coal"]]
    elif missing and code in eia:
        fuel_source = "EIA"
        use = [eia[code]["consumption." + fuel] for fuel in ("petroleum-and-liquids", "dry-natural-gas", "coal")]
        if code == "PRK":
            # Keep the co-reported national supply and production together. The
            # alternative EIA series has a 70 TWh discrepancy after net imports.
            fuel_source = "EIA + Nautilus"
            reconcile(code, use[2], prk["eia.coal.consumption"])
            output[2] = prk["coal-and-coke.production"]
            use[2] = prk["coal-and-coke.supply"]
            reconcile(code, output[2] + prk["coal-and-coke.imports"], use[2] + prk["coal-and-coke.exports"])
        missing = code == "SAH"
    elif code == "LIE":
        fuel_source = "AVW"
        oil = sum(lie["supply." + k] for k in ("heating-oil", "diesel", "petrol", "lpg"))
        use = [oil, lie["supply.natural-gas"], lie["supply.coal"]]
        missing = False
    elif code in balkans:
        national = balkans[code]
        fuel_source = "Eurostat"
        fuel_keys = ("oil", "gas", "solid-fossil")
        use = [national["consumption." + k] for k in fuel_keys]
        output = [national["production." + k] for k in fuel_keys]
        if code == "SRB":
            fuel_source = "Eurostat + Montenegro"
            use[0] += sum(national["montenegro.oil." + k] for k in ("heavy", "heating", "motor", "lpg"))
            use[2] += national["montenegro.coal.plant"] + national["montenegro.coal.other"]
            # Pljevlja uses local lignite. Approximate domestic mine output by power station demand.
            output[2] += national["montenegro.coal.plant"]
        missing = False
    elif code in ("AND", "MCO", "SMR", "PLW", "MHL", "TUV"):
        # Unreported coal and network gas are assumed negligible, so keep estimatedFuels set.
        s = small[code]
        fuel_source = source_name
        if code == "AND":
            fuel_source = "BTR"
            oil = sum(s["oil.imports." + k] for k in ("petrol", "diesel", "lpg", "jet"))
            use = [oil, s["gas.imports"], 0]
        elif code in ("MCO", "SMR"):
            use = [s["oil.consumption"], s["gas.consumption"], 0]
        else:
            fuel_source = "PIREP" if code != "MHL" else "RMI UNFCCC + PIREP"
            use = [island_oil(code), 0, 0]
    elif missing:
        other = max(.15*demand, primary - sum(inputs) - sum(generation[3:])*2.4)
        weights = [max(primary*.2,output[0]), .02*primary + generation[1] + .1*output[1], .01*primary + generation[0] + .1*output[2]]
        use = [a + other*b/max(1e-10,sum(weights)) for a,b in zip(inputs, weights)]
    if fuel_source and any(a > b + 1e-10 for a,b in zip(inputs, use)):
        raise ValueError(f"{code}: power plant inputs exceed recorded fuel consumption")
    catalog[code] = dict(source=source_name, estimatedFuels=missing, generation=generation, demand=demand,
                         extraction=output, use=[max(a,b) for a,b in zip(inputs,use)])
    if fuel_source:
        catalog[code]["fuelSource"] = fuel_source
    catalog[code].update(reserves.get(code, {}))
if not reserves.keys() <= catalog.keys():
    raise ValueError("Unmapped oil or gas reserves")
(root/"data/catalogs/energy-2000.json").write_text(json.dumps(dict(sorted(catalog.items())),indent=2)+"\n", encoding="utf-8")
print(len(catalog),hashlib.sha256(source.read_bytes()).hexdigest())
print({key:sum(c['source']==key for c in catalog.values()) for key in sorted({c['source'] for c in catalog.values()})})
print("Estimated fuels:", [k for k, c in catalog.items() if c['estimatedFuels']])
