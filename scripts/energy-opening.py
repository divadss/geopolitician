"""Build the offline year-2000 energy inputs from the OWID Energy Data CSV."""
import csv
import hashlib
import json
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[1]
source = Path(sys.argv[1])
rows = {r["iso_code"]: r for r in csv.DictReader(source.open(encoding="utf-8")) if r["year"] == "2000"}
atlas = json.loads((root / "web/public/maps/atlas.json").read_text())["countries"]
pilot = root / "data/research/inbox/m5-energy-balances/pilot-eu-energy-balances-and-electricity-flows-1999-2001/packet.json"
observed = {(r["subject"]["id"], r["metric"]): r["value"] for r in json.loads(pilot.read_text())["records"]
            if r["period"]["start"].startswith("2000") and r["unit"] == "GWh" and r["status"] == "documented"}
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
    if not row.get("electricity_generation") or demand <= 0:
        source_name = "Estimated"
        demand = country["population"] * min(8500, 320 + .26 * (country.get("gdpPerCapita") or 0)) / 1e9
        gross = demand * (.15 if code in ("AND","LIE","MCO","SMR","VAT","PSX") else .94)
        generation = [0,0,gross,0,0,0,0,0]
        if code == "KOS":
            generation = [.96*gross,0,0,0,.04*gross,0,0,0]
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
    if missing:
        other = max(.15*demand, primary - sum(inputs) - sum(generation[3:])*2.4)
        weights = [max(primary*.2,output[0]), .02*primary + generation[1] + .1*output[1], .01*primary + generation[0] + .1*output[2]]
        use = [a + other*b/max(1e-10,sum(weights)) for a,b in zip(inputs, weights)]
    # Scenario estimate for a coal-dependent economy. See data/research/ACCESS.md.
    if code == 'PRK' and missing:
        use = [10.5, 0.0, 153.0]
    catalog[code] = dict(source=source_name, estimatedFuels=missing, generation=generation, demand=demand,
                         extraction=output, use=[max(a,b) for a,b in zip(inputs,use)])
(root/"data/catalogs/energy-2000.json").write_text(json.dumps(dict(sorted(catalog.items())),indent=2)+"\n")
print(len(catalog),hashlib.sha256(source.read_bytes()).hexdigest())
print({key:sum(c['source']==key for c in catalog.values()) for key in ('Eurostat','OWID','Estimated')})
