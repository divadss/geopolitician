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


def household_accounts(path, transaction, entry):
    rows = {}
    with path.open(encoding="utf-8-sig") as file:
        for r in csv.DictReader(file):
            if (r["FREQ"], r["SECTOR"], r["TRANSACTION"], r["ACCOUNTING_ENTRY"],
                    r["PRICE_BASE"], r["UNIT_MEASURE"]) != ("A", "S1M", transaction, entry, "V", "XDC"):
                continue
            key = r["REF_AREA"], int(r["TIME_PERIOD"])
            if not r["OBS_VALUE"] or not 2000 <= key[1] <= 2024:
                continue
            value = float(r["OBS_VALUE"])
            if key in rows or not math.isfinite(value) or value <= 0:
                raise ValueError((transaction, key, value))
            rows[key] = (value, r["CURRENCY"], r["UNIT_MULT"])
    return rows


def real_income(folder, panel):
    # B6N and P3 cover the same sector, households including NPISH. Their
    # nominal ratio cancels the national currency and the spending deflator.
    income = household_accounts(folder / "balance.csv", "B6N", "B")
    expense = household_accounts(folder / "expense.csv", "P3", "D")
    with (DATA / "world-consumption.csv").open() as file:
        volume = {(r["id"], int(r["year"])): float(r["household_consumption_2020_usd"])
                  for r in csv.DictReader(file)}
    with (DATA / "world-reference.csv").open() as file:
        people = {(r["id"], int(r["year"])): float(r["population"]) for r in csv.DictReader(file) if r["population"]}
    keys = income.keys() & expense.keys() & volume.keys() & people.keys()
    for code, year in sorted(keys):
        if code not in panel or (code, 2000) not in keys:
            continue
        key = code, year
        if income[key][1:] != expense[key][1:]:
            raise ValueError(f"Inconsistent currency or scale for {key}")
        yield code, year, income[key][0] / expense[key][0] * volume[key] / people[key]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--oecd", type=Path, help="OECD annual accounts directory (default: folder)")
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
    # Never splice two differently defined income series, even to fill a missing year.
    existing = {code for code, _, metric in data if metric == "income"}
    for code, year, value in real_income(args.oecd or args.folder, panel - existing):
        add(code, year, "income", value, "OECD-UNSD")
    if {s for _, s in data.values()} != {"Eurostat", "BEA", "WDI", "OECD-UNSD"}:
        raise ValueError("Missing source")
    with args.out.open("w", newline="") as output:
        writer = csv.writer(output, lineterminator="\n")
        writer.writerow(["id", "year", "metric", "value", "source"])
        for key, entry in sorted(data.items()):
            writer.writerow([*key, *entry])


if __name__ == "__main__":
    main()
