#!/usr/bin/env python3
"""Summarize complete World 2000 plant-audit cohorts without pooling imposed shocks."""
import argparse
import csv
import math
from collections import Counter
from pathlib import Path


def read_run(path, months, branch):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    if len(rows) != months:
        raise ValueError(f"{path}: expected {months} months, got {len(rows)}")
    seed = int(rows[0]["seed"])
    for month, row in enumerate(rows, 1):
        if None in row or None in row.values() or row.pop("branch") != branch or int(row.pop("seed")) != seed:
            raise ValueError(f"{path}: invalid cohort at month {month}")
        row.update({name: float(value) for name, value in row.items()})
        if row["month"] != month or not all(math.isfinite(x) for x in row.values()):
            raise ValueError(f"{path}: missing, duplicate or invalid month {month}")
        if (not 0 < row["eligible"] <= row["sites"] or
                not 0 <= row["routine"] <= row["accidents"] or
                not 0 <= row["releases"] <= row["accidents"] or
                not 0 <= row["landRegions"] <= row["regions"] or
                not 0 < row["expected"] <= -row["logSurvival"] + 1e-12 or
                sum(row[f"gen{i}"] for i in range(1, 4)) != row["eligible"] or
                not math.isclose(sum(row[f"expected{i}"] for i in range(1, 4)), row["expected"])):
            raise ValueError(f"{path}: exposure imbalance at month {month}")
    return seed, rows


def poisson_mean_at_cdf(count, target):
    """Invert the lower Poisson tail for sparse event counts."""
    if count < 0:
        return 0
    low, high = 0, 10 * (count + 1)
    for _ in range(60):
        mean = (low + high) / 2
        term = cumulative = math.exp(-mean)
        for k in range(1, count + 1):
            term *= mean / k
            cumulative += term
        if cumulative < target:
            high = mean
        else:
            low = mean
    return (low + high) / 2


def report(runs, branch):
    total = Counter()
    for seed, rows in runs.items():
        counts = Counter()
        for row in rows:
            counts.update(row)
        total.update(counts)
        print(f"{seed}: {len(rows)} months, {counts['eligible']:.0f} eligible site-months, "
              f"routine {counts['routine']:.0f} (expected {counts['expected']:.4f}, "
              f"legacy on same exposure {counts['legacyExpected']:.4f}), "
              f"other {counts['accidents'] - counts['routine']:.0f}, new releases {counts['releases']:.0f}, "
              f"site-months in recovery {counts['repair']:.0f}, emergency spending {counts['worldCleanup']:.3f} M USD")
        if branch != "natural":
            first, last = rows[0], rows[-1]
            print("  opening close / peak / last close")
            for key in ("landRegions", "foreign", "land", "water", "burden", "excluded", "shelter", "away"):
                print(f"  {key}: {first[key]:.5g} / {max(row[key] for row in rows):.5g} / {last[key]:.5g}")
            print(f"  months without domestic nuclear output: {sum(row['output'] == 0 for row in rows)}")
        for row in rows:
            if row["accidents"]:
                print(f"  month {row['month']:.0f}: {row['accidents']:.0f} accidents, {row['releases']:.0f} releases")
    if branch != "natural":
        return
    years = sum(map(len, runs.values())) / 12
    per_thousand = 12000 / total["eligible"]
    count = int(total["routine"])
    low = poisson_mean_at_cdf(count - 1, .975) * per_thousand
    high = poisson_mean_at_cdf(count, .025) * per_thousand
    print(f"{years:g} world-years, {total['eligible'] / 12:.2f} eligible site-years")
    print(f"Expected routine events: {total['expected']:.5f} vs legacy {total['legacyExpected']:.5f}, "
          f"annual mean {total['expected'] / years:.5f}, "
          f"conditional zero-event probability {math.exp(total['logSurvival']):.2%}")
    print(f"Observed routine events per 1000 eligible site-years: {count * per_thousand:.4f} "
          f"(95% Poisson interval {low:.4f} to {high:.4f})")
    for i in range(1, 4):
        months = total[f"gen{i}"]
        if months:
            rate = 12000 * total[f"expected{i}"] / months
            print(f"Generation {i}: {months:.0f} eligible site-months, expected rate {rate:.4f} per 1000 site-years")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--months", type=int, required=True)
    parser.add_argument("--branch", choices=("natural", "control", "occupation", "combined", "release"), default="natural")
    parser.add_argument("files", type=Path, nargs="+")
    args = parser.parse_args()
    if args.months < 1:
        parser.error("months must be positive")
    cohort = {}
    for file in args.files:
        key, run = read_run(file, args.months, args.branch)
        if key in cohort:
            parser.error(f"duplicate seed {key}")
        cohort[key] = run
    report(cohort, args.branch)
