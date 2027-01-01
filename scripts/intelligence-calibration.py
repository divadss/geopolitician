#!/usr/bin/env python3
"""Compare uninterrupted full-world intelligence audits over a common interval."""
import argparse
import csv
from collections import Counter, defaultdict
from datetime import date
import math
from pathlib import Path


def summarize(path, months):
    seen = set()
    totals = Counter()
    by_month = defaultdict(Counter)
    sectors = Counter()
    opening = None
    seed = None
    with path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        for record in reader:
            if None in record or None in record.values():
                raise ValueError(f"{path}: incomplete or malformed record on line {reader.line_num}")
            current = int(record.pop("seed"))
            if seed is not None and current != seed:
                raise ValueError(f"{path}: mixed seeds")
            seed = current
            day = date.fromisoformat(record.pop("date"))
            idx = day.year * 12 + day.month
            opening = opening or idx
            if months and idx >= opening + months:
                continue
            key = idx, record.pop("state")
            if day.day != 1 or key in seen:
                raise ValueError(f"{path}: duplicate or invalid observation {key}")
            seen.add(key)
            sector = record.pop("sector")
            row = {k: float(v) for k, v in record.items()}
            if not all(math.isfinite(v) for v in row.values()):
                raise ValueError(f"{path}: nonfinite observation {key}")
            closed = sum(row[k] for k in ("domestic", "correct", "wrong", "unknown"))
            if closed != row["closed"] or row["ready"] > row["networks"]:
                raise ValueError(f"{path}: inconsistent balances {key}")
            if row["outages"] != len(sector.split("|") if sector else []):
                raise ValueError(f"{path}: missing sector {key}")
            if sector:
                sectors.update(sector.split("|"))
            row["states"] = 1
            row["attacks"] = row["miss"] + row["injured"] + row["fatal"]
            row["plots"] = row["attacks"] + row["prevented"]
            row["leaderAttempts"] = row["leaderTarget"] * row["attacks"]
            row["leaderDeaths"] = row["leaderTarget"] * row["fatal"]
            row["eligible"] = row["leaderAttempts"] if row["expectedLeaderDeaths"] > 0 else 0
            row["foreignFindings"] = row["correct"] + row["wrong"]
            row["outagesInWar"] = row["war"] * row["outages"]
            row["exposedMonths"] = row["expectedPlots"] > 0
            totals.update(row)
            by_month[idx].update(row)

    length = len(by_month)
    if not length or months and length != months or max(by_month) - min(by_month) != length - 1:
        raise ValueError(f"{path}: incomplete interval")
    for idx, part in by_month.items():
        if part["operations"] != sum(part[k] for k in ("failed", "foiled", "research", "political", "outages")):
            raise ValueError(f"{path}: operation balance at {idx}")
        if part["states"] < 100 or not part["exposedMonths"]:
            raise ValueError(f"{path}: missing full-world review at {idx}")
    if totals["cases"] < totals["closed"]:
        raise ValueError(f"{path}: too many closures")
    return seed, sorted(by_month), totals, sectors


def report(label, counts, sectors):
    years = counts["states"] / 12
    print(f"{label}  {years:.1f} state-years")
    for fields in ("operations research political outages outagesInWar failed foiled networksLost",
                   "cases closed correct wrong unknown domestic prevented miss injured fatal",
                   "plots expectedPlots leaderAttempts expectedLeaderAttempts eligible leaderDeaths expectedLeaderDeaths"):
        print("  " + "  ".join(f"{key}={counts[key]:.2f}" if key.startswith("expected")
                               else f"{key}={int(counts[key])}" for key in fields.split()))
    for numerator, denominator, scale in (("ready", "networks", 100), ("days", "closed", 1),
                                          ("wrong", "foreignFindings", 100), ("outages", "states", 12000),
                                          ("leaderDeaths", "states", 12000),
                                          ("expectedLeaderDeaths", "states", 12000)):
        if counts[denominator]:
            value = scale * counts[numerator] / counts[denominator]
            unit = "%" if scale == 100 else " per 1000 state-years" if scale == 12000 else ""
            print(f"  {numerator}/{denominator} {value:.3f}{unit}")
    print("  sectors", dict(sorted(sectors.items())))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", nargs="+", type=Path)
    parser.add_argument("--months", type=int, help="Require and compare the first N monthly observations")
    args = parser.parse_args()
    seeds = set()
    total = Counter()
    sectors = Counter()
    dates = None
    for path in args.files:
        seed, interval, counts, breakdown = summarize(path, args.months)
        if seed in seeds or dates is not None and dates != interval:
            parser.error("Use distinct seeds and identical dates")
        dates = interval
        seeds.add(seed)
        total.update(counts)
        sectors.update(breakdown)
        report(seed, counts, breakdown)
    if len(seeds) > 1:
        report("pooled", total, sectors)


if __name__ == "__main__":
    main()
