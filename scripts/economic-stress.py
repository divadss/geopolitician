"""Pair full daily economic-stress runs by seed and date. No historical forcing."""
import argparse
import csv
from datetime import date
import json
from math import isclose, isfinite
from pathlib import Path

CASES = ("control", "oil", "bank", "tariffs", "port", "prices", "world")
LEVELS = ("output", "imports", "exports", "reserves", "oil", "tariffs")
DIFFERENCES = ("banks", "distressed", "losses", "inflation", "wars", "converted", "rationing", "mobilized")


def load(folder, seed, case):
    path = folder / f"{seed}-{case}.jsonl"
    months = 24 if case in ("control", "world") else 12
    with path.open() as stream:
        values = [json.loads(row) for row in stream]
    if len(values) != months:
        raise ValueError(f"{path}: {len(values)} of {months} months")
    for month, row in enumerate(values, 1):
        expected = date(2000 + month // 12, 1 + month % 12, 1)
        if (row["seed"] != seed or row["mode"] != case or row["countries"] != 198 or
                row["date"] != expected.isoformat()):
            raise ValueError(f"{path}: invalid month {month}")
        if (not all(isfinite(row[k]) for k in LEVELS + DIFFERENCES) or
                not all(row[k] >= 0 for k in LEVELS) or
                not isclose(row["imports"], row["exports"], rel_tol=1e-8)):
            raise ValueError(f"{path}: failed settlement {month}")
    return values


def compare(folder, seed):
    control = load(folder, seed, "control")
    for case in CASES[1:]:
        data = load(folder, seed, case)
        for i, current in enumerate(data):
            base = control[i]
            if case != "world" and i < 2:
                for key in LEVELS + DIFFERENCES:
                    if key == "inflation" and case != "prices":
                        continue
                    if not isclose(current[key], base[key], abs_tol=1e-8, rel_tol=1e-8):
                        raise ValueError(f"{seed} {case} {i}: pre-shock divergence in {key}")
            if i == 2:
                if case == "port" and (not current.get("blocked") or current["portThroughput"] > 1e-8):
                    raise ValueError(f"{seed}: ineffective blockade")
                indicator = {"oil": "oil", "bank": "banks", "tariffs": "tariffs",
                             "prices": "inflation", "world": "wars", "port": "imports"}[case]
                if isclose(current[indicator], base[indicator], rel_tol=1e-8):
                    raise ValueError(f"{seed}: no measured effect for {case}")
            yield [seed, case, i + 1, current["date"],
                   *(round(100 * (current[k] / base[k] - 1), 6) if base[k] else "" for k in LEVELS),
                   *(round(current[k] - base[k], 8) if k != "inflation" or case == "prices" else ""
                     for k in DIFFERENCES)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--seeds", nargs="+", type=int, default=[42, 2000, 2026])
    args = parser.parse_args()
    rows = [row for seed in args.seeds for row in compare(args.folder, seed)]
    with (args.folder / "effects.csv").open("w", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["seed", "case", "month", "asOf", *(k + "Pct" for k in LEVELS),
                         *(k + "Delta" for k in DIFFERENCES)])
        writer.writerows(rows)


if __name__ == "__main__":
    main()
