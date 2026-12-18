"""Rebuild the World 2000 regional inputs from G-Econ, ILOSTAT and WRI."""
import argparse
import csv
import json
from collections import defaultdict
from pathlib import Path

import xlrd
from osgeo import ogr

ROOT = Path(__file__).resolve().parents[1]
# Countries still allocated output in proportion to population after the
# national and regional accounts have been loaded. The engine rechecks this.
GAPS = set("""
AND ARG ATG BHS BIH BLR BLZ BRB BRN BWA CHL COL CPV CRI DJI DMA DOM EST FSM GRD GUY HND HUN IRL ISL
ISR JAM JOR KIR KNA KOR LBN LBY LCA LIE LUX LVA MDV MHL MKD MLT MUS NOR NRU PAN PSX SMR SLV STP SUR
SVN SWZ SYC TTO TUN UKR URY VCT
""".split())
NAMES = {"BIH": "Bosnia&Herzegovina", "SWZ": "Swaziland", "FSM": "Federated State of Micronesia",
         "MKD": "Macedonia", "PSX": "West Bank and Gaza", "KNA": "St. Kitts and Nevis", "LCA": "St. Lucia",
         "VCT": "St. Vincent and the Grenadines", "STP": "Sao Tome and Principe", "BHS": "Bahamas"}


def shapes():
    features = json.loads((ROOT / "web/public/maps/regions.geojson").read_text())["features"]
    regions = defaultdict(dict)
    for feature in features:
        props = feature["properties"]
        geom = ogr.CreateGeometryFromJson(json.dumps(feature["geometry"]))
        if not geom.IsValid():
            geom = geom.MakeValid()
        regions[props["countryId"]][props["id"]] = geom
    return regions


def income(path, countries, regions):
    """Split each populated one-degree cell between intersecting domestic regions."""
    codes = {NAMES.get(k, countries[k]["name"]): k for k in GAPS}
    sheet = xlrd.open_workbook(str(path)).sheet_by_name("GEcon40")
    columns = sheet.row_values(0)
    indices = [columns.index(k) for k in ("COUNTRY", "LONGITUDE", "LAT", "POPGPW_2000_40", "MER2000_40")]
    totals = defaultdict(lambda: defaultdict(lambda: [0., 0., 0]))
    for row in range(1, sheet.nrows):
        name, x, y, population, product = (sheet.cell_value(row, j) for j in indices)
        if name not in codes or not population or population <= 200 or not product or product <= 0:
            continue
        code = codes[name]
        cell = ogr.CreateGeometryFromWkt(
            f"POLYGON (({x} {y},{x+1} {y},{x+1} {y+1},{x} {y+1},{x} {y}))")
        overlapping = {}
        for key, shape in regions[code].items():
            left, right, bottom, top = shape.GetEnvelope()
            if right <= x or left >= x + 1 or top <= y or bottom >= y + 1:
                continue
            part = shape.Intersection(cell)
            if part and part.GetDimension() == 2 and part.GetArea() > 0:
                overlapping[key] = part.GetArea()
        area = sum(overlapping.values())
        for key, weight in overlapping.items():
            value = totals[code][key]
            value[0] += population * weight / area
            value[1] += product * weight / area
            value[2] += 1
    result = {}
    for code, rows in sorted(totals.items()):
        mean = sum(v[1] for v in rows.values()) / sum(v[0] for v in rows.values())
        ratios = {k: v[1] / v[0] / mean for k, v in rows.items() if v[0] >= 100}
        # A shared cell is not evidence of regional differences.
        if len(ratios) > 1 and max(ratios.values()) > 1.01 * min(ratios.values()):
            for k, ratio in ratios.items():
                result[k] = {"relativeOutput": round(ratio, 7), "cells": rows[k][2]}
    print("G-Econ", len(result), "regions in", sum(bool(rows.keys() & result.keys()) for rows in totals.values()), "countries")
    return dict(sorted(result.items()))


def plants(path, countries, regions):
    # Undated plants cannot establish that a site was in use in January 2000.
    uniform = set()
    for code, country in countries.items():
        rates = [r["energyProduction"] / r["population"] for r in country["regions"]]
        if len(rates) > 1 and min(rates) >= .999 * max(rates) and max(rates) > 0:
            uniform.add(code)
    sites = defaultdict(list)
    with path.open(encoding="utf-8-sig") as file:
        for row in csv.DictReader(file):
            code = row["country"]
            if code not in uniform or not row["commissioning_year"] or not 1800 <= float(row["commissioning_year"]) < 2000:
                continue
            point = ogr.Geometry(ogr.wkbPoint)
            point.AddPoint_2D(float(row["longitude"]), float(row["latitude"]))
            hits = [k for k, geometry in regions[code].items() if geometry.Contains(point)]
            if len(hits) == 1 and float(row["capacity_mw"]) > 0:
                sites[hits[0]].append(float(row["capacity_mw"]))
    print("WRI", sum(map(len, sites.values())), "plants in", len(sites), "regions")
    return {k: {"plants": len(v), "capacityMW": round(sum(v), 4)} for k, v in sorted(sites.items())}


def hours(path, countries):
    observations = defaultdict(dict)
    with path.open() as file:
        for r in csv.DictReader(file):
            if (r["indicator"] == "HOW_TEMP_SEX_ECO_NB" and r["sex"] == "SEX_T" and "1995" <= r["time"] <= "2000"
                    and r["ref_area"] in countries and r["obs_status"] in {"", "B", "E"} and r["obs_value"]
                    and r["classif1"] in {"ECO_SECTOR_IND", "ECO_SECTOR_SER", "ECO_SECTOR_AGR"}):
                observations[r["ref_area"], int(r["time"]), r["source"]][r["classif1"][11:]] = float(r["obs_value"])
    result = {}
    for (code, year, source), h in sorted(observations.items()):
        if not {"IND", "SER"} <= h.keys() or not all(5 <= x <= 85 for x in h.values()):
            continue
        result[code] = {"year": year, "survey": source, "industry": h["IND"], "services": h["SER"],
                        **({"agriculture": h["AGR"]} if "AGR" in h else {})}
    print("ILOSTAT", len(result), "countries")
    return result


def rates(path, indicator, countries, *, working_time=False):
    observations = defaultdict(dict)
    with path.open() as file:
        for r in csv.DictReader(file):
            if working_time and r["classif1"] != "ECO_SECTOR_TOTAL":
                continue
            area = r["classif2" if working_time else "classif1"]
            if (r["indicator"] == indicator and r["sex"] == "SEX_T" and "1995" <= r["time"] <= "2000"
                    and r["ref_area"] in countries and r["obs_status"] in {"", "B", "E"} and r["obs_value"]
                    and area in {"GEO_COV_RUR", "GEO_COV_URB"}):
                observations[r["ref_area"], int(r["time"]), r["source"]][area] = float(r["obs_value"])
    result = {}
    scale = 1 if working_time else 100
    for (code, year, source), pair in sorted(observations.items()):
        if len(pair) == 2 and all((5 <= v <= 85 if working_time else 0 <= v <= 100) for v in pair.values()):
            result[code] = {"year": year, "survey": source,
                            "urban": pair["GEO_COV_URB"] / scale, "rural": pair["GEO_COV_RUR"] / scale}
    print(indicator, len(result), "countries")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--out", type=Path, default=ROOT / "data/catalogs/regional-economy-2000.json")
    args = parser.parse_args()
    ogr.UseExceptions()
    scenario = json.loads((ROOT / "data/scenarios/00-world.json").read_text())
    countries = {c["id"]: c for c in scenario["countries"] if c["id"] not in {"SDS", "MNE"}}
    regions = shapes()
    catalog = {"year": 2000, "output": income(args.folder / "gecon.xls", countries, regions),
               "power": plants(args.folder / "plants.csv", countries, regions),
               "hours": hours(args.folder / "hours.csv", countries),
               "areaHours": rates(args.folder / "hour-areas.csv", "HOW_TEMP_SEX_ECO_GEO_NB", countries, working_time=True),
               "activity": rates(args.folder / "activity.csv", "EAP_DWAP_SEX_GEO_RT", countries),
               "unemployment": rates(args.folder / "unemployment.csv", "UNE_DEAP_SEX_GEO_RT", countries)}
    if not all(catalog.values()):
        raise ValueError("Missing regional inputs")
    args.out.write_text(json.dumps(catalog, indent=2) + "\n")


if __name__ == "__main__":
    main()
