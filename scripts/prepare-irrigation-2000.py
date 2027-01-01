"""Calibrate farm irrigation from FAOSTAT land use and WDI water withdrawals in 2000."""
import json
import sys
from collections import defaultdict
from pathlib import Path

import primary_land


def measures(raw):
    iso = set(primary_land.iso_codes().values()).union(primary_land.GAME_IDS)
    rows = defaultdict(dict)
    for code, land in primary_land.land_use(raw).items():
        if code == "SCG":
            if land.get("cropland") and "equipped" in land:
                for district in ("SRB", "MNE", "KOS"):
                    rows[district]["estimatedCoverage"] = round(land["equipped"] / land["cropland"], 8)
            continue
        for key in ("cropland", "equipped"):
            if key in land:
                rows[code][key] = land[key]
    meta, water = json.loads((raw / "ER.H2O.FWAG.ZS.json").read_text())
    if meta["pages"] != 1 or len(water) != meta["total"]:
        raise ValueError("Incomplete WDI response")
    for item in water:
        code = item["countryiso3code"]
        if item["date"] != "2000" or code not in iso or item["value"] is None:
            continue
        if item["indicator"]["id"] != "ER.H2O.FWAG.ZS" or not 0 <= item["value"] <= 100:
            raise ValueError(f"{code}: unexpected withdrawal share")
        rows[primary_land.GAME_IDS.get(code, code)]["farmWater"] = round(item["value"] / 100, 8)
    return {k: v for k, v in sorted(rows.items()) if "equipped" in v or "farmWater" in v or "estimatedCoverage" in v}


if __name__ == "__main__":
    data = measures(Path(sys.argv[1]))
    path = Path(__file__).resolve().parents[1] / "data/catalogs/irrigation-2000.json"
    lines = [f'  "{code}": ' + json.dumps(row, sort_keys=True, separators=(",", ":")) for code, row in data.items()]
    path.write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8")
    print({k: sum(k in v for v in data.values()) for k in ("cropland", "equipped", "farmWater", "estimatedCoverage")})
