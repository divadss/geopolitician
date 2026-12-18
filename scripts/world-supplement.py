"""Rebuild sparse external audit data. Requires openpyxl only for this import."""
import argparse
import csv
import gzip
import json
from pathlib import Path

import openpyxl

DATA = Path(__file__).resolve().parents[1] / "docs/calibration"
UN = {184: "COK", 262: "DJI", 408: "PRK", 412: "KOS"}
IMF = {"KOS": "UVK", "PSX": "WBG"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("debt", type=Path)
    parser.add_argument("--out", type=Path, default=DATA / "world-supplement.csv")
    args = parser.parse_args()
    with (DATA / "world-reference.csv").open() as file:
        base = {(r["id"], int(r["year"])): r for r in csv.DictReader(file)}
    extra = {}

    def add(code, year, metric, value, source):
        if value is None or value == "" or (code, year) not in base or base[code, year].get(metric):
            return
        extra.setdefault((code, year, metric), (format(float(value), ".12g"), source))

    with (DATA / "reference-doplneni-2000.csv").open() as file:
        for r in csv.DictReader(file):
            metric = {"cpi": "inflation", "unemp": "unemployment", "pop": "population"}.get(r["field"][:-2])
            if metric:
                add(r["id"], 2000 + int(r["field"][-2:]), metric, r["value"], r["source"])
    with gzip.open(args.folder / "wpp.gz", "rt", encoding="utf-8-sig") as file:
        for r in csv.DictReader(file):
            if r["ISO3_code"] in {"COK", "NIU", "TWN", "VAT"} and r["Variant"] == "Medium" and int(r["Time"]) <= 2023:
                add(r["ISO3_code"], int(r["Time"]), "population", round(1000 * float(r["TPopulation1July"])), "WPP")
    # Keep both ends of a constant-price ratio in the same statistical series.
    book = openpyxl.load_workbook(args.folder / "un6.xlsx", read_only=True, data_only=True)
    rows = book.worksheets[0].iter_rows(min_row=3, values_only=True)
    years = next(rows)
    for row in rows:
        if row[0] in UN and row[2] == "Gross Domestic Product (GDP)":
            for year, value in zip(years[3:], row[3:]):
                if year and year >= 2000 and value is not None:
                    add(UN[row[0]], year, "growth", 100 * (value / row[years.index(2000)] - 1), "UNSD")
    book.close()
    rates = json.loads((args.folder / "tw.json").read_text())["values"]["NGDP_RPCH"]["TWN"]
    index = 1
    for year in range(2000, 2025):
        if year > 2000:
            index *= 1 + rates[str(year)] / 100
        add("TWN", year, "growth", 100 * (index - 1), "WEO")
    for path, key, metric in [(args.debt, "GGXWDG_NGDP", "debt"), (args.folder / "imf-job.json", "LUR", "unemployment"),
                              (args.folder / "imf-cpi.json", "PCPIPCH", "inflation")]:
        series = json.loads(path.read_text())["values"][key]
        for code, year in base:
            if year <= 2024 and code not in {"SDS", "MNE"}:
                add(code, year, metric, series.get(IMF.get(code, code), {}).get(str(year)), "WEO")
    with args.out.open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["id", "year", "metric", "value", "source"])
        for key, values in sorted(extra.items()):
            writer.writerow([*key, *values])


if __name__ == "__main__":
    main()
