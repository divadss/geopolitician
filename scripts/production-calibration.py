"""Summarise production-audit outputs. Keep historical targets outside the game.

Expected filenames: SEED-base.csv, SEED-CZE.csv, SEED-CUB.csv, SEED-ESP.csv.
Pass --references for optional World Bank v2 JSON files named by indicator.
"""
import argparse
import csv
import json
import math
import statistics
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--references", type=Path)
    parser.add_argument("--months", type=int, default=312)
    parser.add_argument("--seeds", nargs="+", default=["193", "827"])
    parser.add_argument("--baseline-only", action="store_true",
                        help="Check isolated control runs without comparing reforms across revisions.")
    args = parser.parse_args()
    if args.months < 12 or args.months % 12:
        parser.error("Use complete calendar years.")
    observations = ["USA", "SWE", "CHN", "VNM", "CUB", "PRK", "BLR", "RUS", "VEN"]
    experiments = [] if args.baseline_only else ["CZE", "CUB", "ESP"]
    series = {}
    for seed in args.seeds:
        for case in ["base", *experiments]:
            with (args.directory / f"{seed}-{case}.csv").open() as stream:
                for row in csv.DictReader(stream):
                    key = (seed, case, row["id"])
                    if row["seed"] != seed or row["case"] != case:
                        raise ValueError(f"Mismatched run {key}")
                    data = series.setdefault(key, [])
                    if int(row["month"]) != len(data) + 1:
                        raise ValueError(f"Non-consecutive month in {key}")
                    for field in ("plan", "prices", "public", "coop", "foreign", "fulfilment", "scarcity",
                                  "idle", "flight", "wealth", "mobility", "opposition", "gini", "employment",
                                  "poverty", "control"):
                        if not 0 <= float(row[field]) <= 1:
                            raise ValueError(f"Invalid {field} in {key}")
                    if float(row["public"]) + float(row["coop"]) > 1.00001:
                        raise ValueError(f"Invalid industrial ownership in {key}")
                    for field in ("rescue", "queue"):
                        if not math.isfinite(float(row[field])) or float(row[field]) < 0:
                            raise ValueError(f"Invalid {field} in {key}")
                    if row["inflation"] and not math.isfinite(float(row["inflation"])):
                        raise ValueError(f"Invalid inflation in {key}")
                    if not math.isfinite(float(row["realPC"])) or float(row["realPC"]) <= 0:
                        raise ValueError(f"Invalid output in {key}")
                    data.append(row)
            for country in observations + ["CZE", "ESP"] if case == "base" else [case]:
                if len(series[seed, case, country]) != args.months:
                    raise ValueError(f"Incomplete run {seed} {case} {country}")

    def average(data, metric):
        return statistics.fmean(float(r[metric]) for r in data)

    for seed in args.seeds:
        for case, country in [("base", c) for c in observations] + [(c, c) for c in experiments]:
            rows = series[seed, case, country]
            tail = rows[-12:]
            control = series[seed, "base", country][-12:]
            difference = 100 * (average(tail, "realPC") / average(control, "realPC") - 1)
            print(seed, case, country, rows[-1]["system"],
                  *(f"{m}={average(tail, m):.4f}" for m in ("plan", "public", "coop", "fulfilment", "gini")),
                  f"realPC vs base={difference:+.2f}%", "reversals=" + str(sum(r["reversed"] == "True" for r in rows)))
    if not args.references:
        return

    for metric, code in (("gini", "SI.POV.GINI"), ("employment", "SL.UEM.TOTL.ZS"),
                         ("realPC", "NY.GDP.PCAP.KD"), ("inflation", "FP.CPI.TOTL.ZG")):
        results = json.loads((args.references / (code + ".json")).read_text())[1]
        targets = {(r["countryiso3code"], int(r["date"])): r["value"] for r in results if r["value"] is not None}
        errors = []
        for seed in args.seeds:
            for country in observations:
                rows = series[seed, "base", country]
                for index in range(0, args.months, 12):
                    year = 2000 + index // 12
                    target = targets.get((country, year))
                    batch = rows[index:index + 12]
                    if target is None or any(not r[metric] for r in batch):
                        continue
                    value = average(batch, metric)
                    if metric == "realPC":
                        prior = targets.get((country, year - 1))
                        if not prior or index == 0:
                            continue
                        value = value / average(rows[index - 12:index], metric) - 1
                        target = 100 * (target / prior - 1)
                    if metric == "employment":
                        value = 1 - value
                    errors.append((abs(value * 100 - target), seed, country, year, value * 100, target))
        if errors:
            absolute = [row[0] for row in errors]
            _, seed, country, year, simulated, observed = max(errors)
            print(code, "pairs", len(errors), "MAE (pp)", round(statistics.fmean(absolute), 2),
                  "median (pp)", round(statistics.median(absolute), 2),
                  f"largest gap: {seed} {country} {year} simulated={simulated:.2f} observed={observed:.2f}")


if __name__ == "__main__":
    main()
