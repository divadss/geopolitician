"""Shared codes and land areas for the 2000 rural surveys."""
import csv
import json
import math
import zipfile
from collections import defaultdict
from io import TextIOWrapper
from pathlib import Path

GAME_IDS = {"PSE": "PSX", "XKX": "KOS", "ESH": "SAH", "SSD": "SDS"}
LAND_ITEMS = {
    "6601": "area", "6610": "farms", "6620": "cropland", "6621": "arable",
    "6650": "perennials", "6646": "forest", "6690": "equipped",
}


def iso_codes():
    return {r["numeric"]: r["alpha_3"] for r in json.loads(
        Path("/usr/share/iso-codes/json/iso_3166-1.json").read_text())["3166-1"]}


def land_use(raw):
    """FAOSTAT areas are thousands of hectares. Preserve missing observations."""
    iso = iso_codes()
    # Sudan still includes the south at the opening. The union's irrigation
    # share can only be used as an estimate for its separate survey areas.
    iso.update({"736": "SDN", "891": "SCG"})
    rows = defaultdict(dict)
    with zipfile.ZipFile(next(raw.glob("Inputs_LandUse*.zip"))) as archive:
        file = next(n for n in archive.namelist() if "(Normalized)" in n)
        with archive.open(file) as stream:
            for r in csv.DictReader(TextIOWrapper(stream, encoding="utf-8-sig", errors="replace")):
                if r["Year"] != "2000" or r["Item Code"] not in LAND_ITEMS or r["Element Code"] != "5110":
                    continue
                code = iso.get(r["Area Code (M49)"].lstrip("'"))
                if not code or not r["Value"]:
                    continue
                value = float(r["Value"])
                if r["Unit"] != "1000 ha" or not math.isfinite(value) or value < 0:
                    raise ValueError(f"{code}: unexpected land area")
                rows[GAME_IDS.get(code, code)][LAND_ITEMS[r["Item Code"]]] = round(1000 * value, 2)
    return rows


def surface(row):
    """Convert each WDI area independently. Only the crop percentage needs a denominator."""
    if "area" in row and "perennials" in row:
        row["perennials"] = round(row["perennials"] * row["area"], 2)
    else:
        row.pop("perennials", None)
    for k in ("area", "farms", "forest"):
        if k in row:
            row[k] = round(row[k] * 100, 2)


def supplement(rows, raw, countries):
    result = {GAME_IDS.get(k, k): v for k, v in rows.items() if v}
    for code, land in land_use(raw).items():
        if code not in countries or not land.get("farms") or "farms" in result.get(code, {}):
            continue
        r = result.setdefault(code, {})
        for k in ("area", "farms", "arable", "perennials", "forest"):
            if k in land:
                r.setdefault(k, land[k])
    return dict(sorted(result.items()))
