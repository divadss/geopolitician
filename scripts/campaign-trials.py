"""Validate and summarize complete daily World 2000 trials, including quiet outcomes."""
import argparse
import csv
import json
from math import isfinite
from pathlib import Path
from statistics import median, quantiles

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = ROOT / "docs/calibration/ground-reference.csv"
SCENARIOS = {
    "kargil": "COW4-223", "falklands": "COW4-202", "iraq": "COW4-227",
    "horn": "COW4-219", "ukraine": "UCDP25.1-14117",
    "kashmir": None, "taiwan": None, "korea": None, "pacific": None, "world": None,
}


def validate(r):
    if r["Name"] not in SCENARIOS or r["breaches"] or r["countries"] < 1:
        raise ValueError(f"Unexpected scenario or ledger error: {r}")
    if not (0 <= r["peak"] <= r["deployed"] and 0 <= r["contact"] <= r["days"]
            and r["peak"] <= r["personDays"] <= r["peak"] * r["contact"]
            and bool(r["contact"]) == bool(r["peak"]) == bool(r["fronts"])):
        raise ValueError(f"Invalid contact accounting: {r}")
    if "mobilizedPeak" in r:
        if (r["reserveBreaches"] or not 0 <= r["reserveArrivedPeak"] <= r["reserveDeployedPeak"]
                <= r["assignedPeak"] <= r["mobilizedPeak"]
                or (r["firstArrival"] is None) != (r["reserveArrivedPeak"] == 0)
                or r["firstArrival"] is not None and not 1 <= r["firstArrival"] <= r["days"]):
            raise ValueError(f"Invalid mobilization accounting: {r}")
    for key in ("military", "civilian", "ships", "aircraft", "ammunition"):
        if not isfinite(r[key]) or r[key] < 0:
            raise ValueError(f"Invalid {key}: {r}")


def summarize(rows, seeds):
    with REFERENCE.open(encoding="utf-8") as f:
        refs = {r["record"]: r for r in csv.DictReader(f)}
    seen = {key: {} for key in SCENARIOS}
    with_reserves = None
    for r in rows:
        validate(r)
        if with_reserves is None:
            with_reserves = "mobilizedPeak" in r
        elif with_reserves != ("mobilizedPeak" in r):
            raise ValueError("Mixed mobilization telemetry versions")
        runs = seen[r["Name"]]
        if r["EventSeed"] in runs:
            raise ValueError(f"Duplicate trial: {r}")
        runs[r["EventSeed"]] = r
    for case, runs in seen.items():
        if set(runs) != set(seeds):
            raise ValueError(f"Unmatched seeds in {case}: {set(runs) ^ set(seeds)}")
        sample = list(runs.values())
        windows = {(r["Year"], r["days"]) for r in sample}
        if len(windows) != 1:
            raise ValueError(f"Mixed time windows in {case}")
        year, days = windows.pop()
        deaths = [r["military"] for r in sample]
        p10, *_, p90 = quantiles(deaths, n=10, method="inclusive")
        ref = refs.get(SCENARIOS[case])
        comparable = ref and int(ref["days"]) == days and ref["measure"] == "military"
        target = int(ref["reference"]) if comparable else None
        reserves = {}
        if with_reserves:
            reserves = {key: median(r[key] for r in sample) for key in (
                "mobilizedPeak", "assignedPeak", "reserveDeployedPeak", "reserveArrivedPeak")}
            arrivals = [r["firstArrival"] for r in sample if r["firstArrival"] is not None]
            reserves.update(arrival_runs=len(arrivals), first_arrival=median(arrivals) if arrivals else None,
                            reserve_breaches=sum(r["reserveBreaches"] for r in sample))
        yield dict(case=case, year=year, days=days, seeds=len(sample),
                   military_p10=round(p10, 1), military=median(deaths), military_p90=round(p90, 1),
                   reference=target, error_pct=round(100 * (median(deaths) / target - 1), 1) if target else None,
                   **{key: median(r[key] for r in sample) for key in (
                       "civilian", "contact", "deployed", "peak", "fronts", "personDays", "seaDays", "ships", "aircraft")},
                   no_contact=sum(r["contact"] == 0 for r in sample),
                   peace=sum(r["peace"] is not None for r in sample),
                   breaches=sum(r["breaches"] for r in sample), **reserves)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", nargs="+", type=Path)
    parser.add_argument("--out", type=Path, default=ROOT / "docs/calibration/campaign-trials.csv")
    parser.add_argument("--first", type=int, default=100)
    parser.add_argument("--count", type=int, default=30)
    parser.add_argument("--step", type=int, default=1)
    args = parser.parse_args()
    if args.step < 1:
        parser.error("Seed step must be positive.")
    if args.count < 2:
        parser.error("At least two independent seeds are required.")
    records = [json.loads(line) for path in args.logs for line in path.read_text().splitlines()]
    result = list(summarize(records, range(args.first, args.first + args.count * args.step, args.step)))
    with args.out.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(result[0]), lineterminator="\n")
        writer.writeheader()
        writer.writerows(result)


if __name__ == "__main__":
    main()
