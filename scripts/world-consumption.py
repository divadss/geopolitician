"""Rebuild the independent household consumption reference from UNSD table 6."""
import argparse
import csv
import json
from pathlib import Path

import openpyxl

DATA = Path(__file__).resolve().parents[1] / "docs/calibration"
SERIES = "Household consumption expenditure (including Non-profit institutions serving households)"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("workbook", type=Path)
    parser.add_argument("--iso", type=Path, default=Path("/usr/share/iso-codes/json/iso_3166-1.json"))
    parser.add_argument("--out", type=Path, default=DATA / "world-consumption.csv")
    args = parser.parse_args()
    codes = {int(row["numeric"]): row["alpha_3"] for row in json.loads(args.iso.read_text())["3166-1"]}
    codes.update({412: "KOS", 275: "PSX"})
    with (DATA / "world-reference.csv").open() as source:
        panel = {r["id"] for r in csv.DictReader(source)} - {"MNE", "SDS"}
    book = openpyxl.load_workbook(args.workbook, read_only=True, data_only=True)
    rows = book.worksheets[0].values
    if "constant 2020 prices in US Dollars" not in next(rows)[0]:
        raise ValueError("Expected UNSD constant 2020 USD")
    next(rows)
    years = next(rows)[3:]
    observations = {}
    for number, name, indicator, *values in rows:
        code = codes.get(number)
        if indicator != SERIES or code not in panel:
            continue
        for year, value in zip(years, values, strict=True):
            if year and 2000 <= year <= 2024 and value is not None and value > 0:
                if (code, year) in observations:
                    raise ValueError(f"Duplicate observation for {name} in {year}")
                observations[code, year] = value
    if not observations:
        raise ValueError("Missing household series")
    with args.out.open("w", newline="") as output:
        writer = csv.writer(output, lineterminator="\n")
        writer.writerow(["id", "year", "household_consumption_2020_usd"])
        for (code, year), value in sorted(observations.items()):
            writer.writerow([code, year, format(value, ".12g")])


if __name__ == "__main__":
    main()
