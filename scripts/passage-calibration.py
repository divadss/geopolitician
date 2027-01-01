#!/usr/bin/env python3
"""Compare complete January–December 2000 trade-audit passages runs.

See docs/calibration/sea-passages.md for definitions and fiscal-year limits.
A port's throughput is not a measurement of traffic through a nearby strait.
"""
import argparse
import csv
import math
import sys
from collections import defaultdict
from pathlib import Path

CARGO_MT = {"Kiel": 57.857296, "Panama": 193.7 * 1.0160469088}
TOLLS_MUSD = {"Suez": 1940, "Panama": 574.2}
MONTHS = {f"2000-{i:02}" for i in range(1, 13)}


def read_run(path):
    loads = defaultdict(dict)
    seeds = set()
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            seeds.add(int(row["seed"]))
            gate, month = row["passage"], row["month"]
            if not gate or month not in MONTHS or month in loads[gate]:
                raise ValueError(f"{path}: unexpected or repeated {gate} {month}")
            tonnes, fuel, fees, used, available, capacity = (
                float(row[key]) for key in ("tonnes", "fuelTonnes", "feesUsd", "used", "available", "capacity"))
            if not (math.isfinite(tonnes + fuel + fees + used + available + capacity)
                    and 0 <= fuel <= tonnes and fees >= 0 and 0 <= used <= available <= capacity
                    and abs(tonnes - 20_000 * used) <= 100.01):
                raise ValueError(f"{path}: invalid weight, toll or capacity at {gate} {month}")
            loads[gate][month] = tonnes, fuel, fees, available == 0, used == available > 0
    if (len(seeds) != 1 or len(loads) != 19 or any(set(data) != MONTHS for data in loads.values())
            or not {"Kiel", "Korea", "Panama", "Suez"} <= loads.keys()):
        raise ValueError(f"{path}: expected one seed, 19 passages and 12 distinct months per passage")
    return seeds.pop(), loads


def deviation(actual, reference):
    return "" if reference is None else f"{100 * (actual / reference - 1):.2f}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", nargs="+", type=Path)
    args = parser.parse_args()
    runs = {}
    for path in args.files:
        try:
            seed, loads = read_run(path)
        except (KeyError, OSError, ValueError) as error:
            parser.error(f"Cannot read complete passage audit from {path}: {error}")
        if seed in runs:
            parser.error(f"repeated seed {seed}")
        if runs and next(iter(runs.values())).keys() != loads.keys():
            parser.error(f"{path}: inconsistent passage list")
        runs[seed] = loads

    out = csv.writer(sys.stdout, lineterminator="\n")
    out.writerow(["seed", "passage", "cargoMt", "cargoErrorPct", "fuelMt", "feesMUsd", "feesErrorPct",
                  "closedMonths", "fullMonths"])
    for seed, loads in runs.items():
        for gate, data in sorted(loads.items()):
            tonnes, fuel, fees, closed, full = map(sum, zip(*data.values()))
            out.writerow([seed, gate, f"{tonnes / 1e6:.3f}", deviation(tonnes / 1e6, CARGO_MT.get(gate)),
                          f"{fuel / 1e6:.3f}", f"{fees:.2f}", deviation(fees, TOLLS_MUSD.get(gate)), closed, full])


if __name__ == "__main__":
    main()
