"""Rebuild independent productivity and real household income series from local extracts."""
import argparse
import csv
import json
import math
from pathlib import Path

DATA = Path(__file__).resolve().parents[1] / "docs/calibration"


def read_eurostat(table):
    indices = {k: table["dimension"][k]["category"]["index"] for k in table["id"]}
    selection = dict(freq="A", sector="S14_S15", na_item="B7G_R_HAB_2010", unit="PC")
    for geo in indices["geo"]:
        for year in indices["time"]:
            selection.update(geo=geo, time=year)
            key = 0
            for dimension, size in zip(table["id"], table["size"], strict=True):
                key = key * size + indices[dimension][selection[dimension]]
            value = table["value"].get(str(key))
            if value is not None:
                yield geo, int(year), value


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--out", type=Path, default=DATA / "world-living.csv")
    parser.add_argument("--iso", type=Path, default=Path("/usr/share/iso-codes/json/iso_3166-1.json"))
    args = parser.parse_args()
    codes = {r["alpha_2"]: r["alpha_3"] for r in json.loads(args.iso.read_text())["3166-1"]}
    codes["EL"] = "GRC"
    with (DATA / "world-reference.csv").open() as source:
        panel = {r["id"] for r in csv.DictReader(source)} - {"MNE", "SDS"}
    data = {}

    def add(code, year, metric, value, source):
        if code not in panel or not 2000 <= year <= 2025 or value is None:
            return
        if not math.isfinite(value) or value <= 0 or (code, year, metric) in data:
            raise ValueError((code, year, metric, value))
        data[code, year, metric] = (format(value, ".12g"), source)

    meta, rows = json.loads((args.folder / "SL.GDP.PCAP.EM.KD.json").read_text())
    if meta["pages"] != 1 or len(rows) != meta["total"]:
        raise ValueError("Incomplete WDI extract")
    for row in rows:
        if row["indicator"]["id"] != "SL.GDP.PCAP.EM.KD":
            raise ValueError(row["indicator"])
        code = {"XKX": "KOS", "PSE": "PSX"}.get(row["countryiso3code"], row["countryiso3code"])
        add(code, int(row["date"]), "productivity", row["value"], "WDI")
    for geo, year, value in read_eurostat(json.loads((args.folder / "eu.json").read_text())):
        add(codes.get(geo), year, "income", value, "Eurostat")
    with (args.folder / "usa.csv").open() as file:
        for row in csv.DictReader(file):
            value = row["A229RX0A048NBEA"]
            if value and value != ".":
                add("USA", int(row["observation_date"][:4]), "income", float(value), "BEA")
    if {s for _, s in data.values()} != {"Eurostat", "BEA", "WDI"}:
        raise ValueError("Missing source")
    with args.out.open("w", newline="") as output:
        writer = csv.writer(output, lineterminator="\n")
        writer.writerow(["id", "year", "metric", "value", "source"])
        for key, entry in sorted(data.items()):
            writer.writerow([*key, *entry])


if __name__ == "__main__":
    main()
