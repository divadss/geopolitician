"""Build the offline World 2000 panel from World Bank indicator bulk ZIPs and OWID energy."""
import argparse
import csv
import io
import json
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
GAME_IDS = {"XKX": "KOS", "PSE": "PSX", "SSD": "SDS"}
CODES = {
    "population": "SP.POP.TOTL", "real": "NY.GDP.MKTP.KD", "unemployment": "SL.UEM.TOTL.ZS",
    "inflation": "FP.CPI.TOTL.ZG", "imports": "NE.IMP.GNFS.CD", "exports": "NE.EXP.GNFS.CD",
    "reserves": "FI.RES.XGLD.CD", "quote": "PA.NUS.FCRF",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("energy", type=Path)
    parser.add_argument("folders", type=Path, nargs="+")
    parser.add_argument("--out", type=Path, default=ROOT / "docs/calibration/world-reference.csv")
    args = parser.parse_args()
    ids = {c["id"] for c in json.loads((ROOT / "data/scenarios/00-world.json").read_text())["countries"]}
    data = {(c, y): {"id": c, "year": y} for c in sorted(ids) for y in range(2000, 2026)}
    for metric, code in CODES.items():
        path = next((f / (code + ".zip") for f in args.folders if (f / (code + ".zip")).exists()), None)
        if not path:
            raise FileNotFoundError(code + ".zip")
        with ZipFile(path) as file:
            csvfile = next(k for k in file.namelist() if k.startswith("API_" + code + "_") and k.endswith(".csv"))
            stream = io.StringIO(file.read(csvfile).decode("utf-8-sig"))
            for _ in range(4):
                stream.readline()
            for row in csv.DictReader(stream):
                country = GAME_IDS.get(row["Country Code"], row["Country Code"])
                if country not in ids:
                    continue
                for year in range(2000, 2026):
                    value = row.get(str(year))
                    if value:
                        number = float(value) / (1e6 if metric in {"imports", "exports", "reserves"} else 1)
                        data[country, year][metric] = format(number, ".12g")
    with args.energy.open(encoding="utf-8-sig", newline="") as file:
        for record in csv.DictReader(file):
            code = "KOS" if record["country"] == "Kosovo" else record["iso_code"]
            key = GAME_IDS.get(code, code), int(record["year"])
            if key in data:
                data[key]["generation"] = record["electricity_generation"]
    with args.out.open("w", newline="") as file:
        writer = csv.DictWriter(file, ["id", "year", *CODES, "generation"], lineterminator="\n")
        writer.writeheader()
        writer.writerows(data.values())


if __name__ == "__main__":
    main()
