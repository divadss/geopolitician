"""Rebuild the external calibration panel. No data here enter a simulation."""
import argparse
import csv
import json
import math
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PANEL = ROOT / "docs/calibration/world-domains.csv"
WDI = dict(researchShare="GB.XPD.RSDV.GD.ZS", battleDeaths="VC.BTL.DETH", birthRate="SP.DYN.CBRT.IN", deathRate="SP.DYN.CDRT.IN", migrationRate="SM.POP.NETM",
           urban="SP.URB.TOTL.IN.ZS", lifeExpectancy="SP.DYN.LE00.IN", inequality="SI.POV.GINI",
           electricityAccess="EG.ELC.ACCS.ZS", drinkingWater="SH.H2O.BASW.ZS",
           militaryShare="MS.MIL.XPND.GD.ZS", activePersonnel="MS.MIL.TOTL.P1",
           homicideRate="VC.IHR.PSRC.P5", annualGdp="NY.GDP.MKTP.CD", investment="NE.GDI.FTOT.ZS")
ENERGY = dict(powerDemand="electricity_demand", powerNet="net_elec_imports",
              oilProduction="oil_production", gasProduction="gas_production",
              coalProduction="coal_production", cleanPower="low_carbon_share_elec")
URLS = {"energy.csv": "https://raw.githubusercontent.com/owid/energy-data/master/owid-energy-data.csv",
        "regimes.csv": "https://ourworldindata.org/grapher/political-regime.csv",
        "coups.csv": "https://raw.githubusercontent.com/datasets/coups/main/data/coups.csv"}
LEVELS = ["Closed autocracy", "Electoral autocracy", "Electoral democracy", "Liberal democracy"]
YEARS = range(2000, 2026)
GAME_IDS = {"XKX": "KOS", "PSE": "PSX", "ESH": "SAH", "SSD": "SDS"}


def read(path):
    with path.open(encoding="utf-8-sig") as file:
        yield from csv.DictReader(file)


def prepare(raw, output):
    codes = {c["id"] for c in json.loads((ROOT / "data/scenarios/00-world.json").read_text())["countries"]}
    codes -= {"SDS", "MNE"}
    panel = {(code, y): {} for code in codes for y in YEARS}
    population = {(r["id"], int(r["year"])): float(r["population"])
                  for r in read(PANEL.with_name("world-reference.csv")) if r["population"]}

    def add(pair, key, value):
        pair = GAME_IDS.get(pair[0], pair[0]), pair[1]
        if pair not in panel or value in (None, ""):
            return
        value = float(value)
        if key == "annualGdp":
            value /= 1e6
        if key == "migrationRate":
            if not population.get(pair):
                return
            value *= 1000 / population[pair]
        if not math.isfinite(value) or key in panel[pair]:
            raise ValueError((pair, key))
        panel[pair][key] = format(value, ".10g")

    for key, series in WDI.items():
        meta, rows = json.loads((raw / (series + ".json")).read_bytes())
        if int(meta["pages"]) != 1 or len(rows) != int(meta["total"]):
            raise ValueError("Incomplete WDI series " + series)
        for row in rows:
            if row["indicator"]["id"] != series:
                raise ValueError(series)
            add((row["countryiso3code"], int(row["date"])), key, row["value"])
    for row in read(raw / "energy.csv"):
        code = "KOS" if row["country"] == "Kosovo" else row["iso_code"]
        for key, column in ENERGY.items():
            add((code, int(row["year"])), key, row[column])
    for row in read(raw / "regimes.csv"):
        if row["Code"] not in ("KOS", "TLS") and int(row["Year"]) in YEARS:
            add((row["Code"], int(row["Year"])), "politicalRights", LEVELS.index(row["Political regime"]))
    events = list(read(raw / "coups.csv"))
    if max(int(e["year"]) for e in events) < max(YEARS):
        raise ValueError("Incomplete coup history")
    for year in YEARS:
        counts = panel["WLD", year] = dict(coups=0, failedCoups=0)
        for e in events:
            if int(e["year"]) == year:
                counts[{"successful": "coups", "failed": "failedCoups"}[e["outcome"]]] += 1
    columns = [*WDI, *ENERGY, "politicalRights", "coups", "failedCoups"]
    with output.open("w", newline="") as file:
        writer = csv.DictWriter(file, ["id", "year", *columns], lineterminator="\n")
        writer.writeheader()
        for (code, year), data in sorted(panel.items()):
            writer.writerow(dict(id=code, year=year, **data))
    print({key: sum(key in d for d in panel.values()) for key in columns})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("raw", type=Path)
    parser.add_argument("--download", action="store_true")
    parser.add_argument("--out", type=Path, default=PANEL)
    args = parser.parse_args()
    if args.download:
        args.raw.mkdir(parents=True, exist_ok=True)
        urls = {k + ".json": f"https://api.worldbank.org/v2/country/all/indicator/{k}?date=2000:2025&format=json&per_page=20000"
                for k in WDI.values()}
        for name, url in {**urls, **URLS}.items():
            urllib.request.urlretrieve(url, args.raw / name)
    prepare(args.raw, args.out)
