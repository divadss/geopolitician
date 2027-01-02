"""Pair annual World 2000 reference errors even when the baseline failed a ledger check."""
import argparse
import csv
from collections import Counter
from pathlib import Path
import sys

from world_metrics import audit, ensemble, guard, paired, scores, SCALES


def panel(reports, refs, areas):
    result = {}
    for run in reports:
        if run["id"] != "world-2000" or run["calibration"] != "free" or run["months"] % 12:
            raise ValueError("Expected complete years of free World 2000")
        seed = run["eventSeed"]
        annual = ensemble["annual"](run)
        first = {r["id"]: r for r in annual[2000]["focus"]}
        previous = {}
        for year, sample in sorted(annual.items()):
            for row in sample["focus"]:
                code = row["id"]
                targets = audit["area_targets"](refs, areas[code], year)
                observations = audit["compare"](row, previous.get(code), first[code],
                    refs.get((code, year), {}), refs.get((code, 2000), {}), year, targets)
                for key, _, reference, error in observations:
                    if key in SCALES and error is not None:
                        unit = "pp" if key in audit["POINTS"] else "%"
                        result[seed, year, code, key, unit, reference] = error
            previous = {r["id"]: r for r in sample["focus"]}
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before", "after"):
        parser.add_argument("--" + name, type=Path, nargs="+", required=True)
    args = parser.parse_args()
    refs, areas = audit["reference"](), audit["opening_areas"]()
    panels = []
    for label, paths in (("before", args.before), ("after", args.after)):
        reports = [audit["run"](argparse.Namespace(report=p)) for p in paths]
        ensemble["check"](reports)
        for run in reports:
            if not run["passed"] or run["failures"]:
                if label == "after":
                    raise ValueError(run["issues"])
                print("Baseline failed audit", run["eventSeed"], run["violations"], file=sys.stderr)
        panels.append(panel(reports, refs, areas))
    old, new = panels
    paired(old, new)
    counts = Counter((year, key) for _, year, _, key, _, _ in old)
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(["year", "metric", "paired", "before", "after", "change", "review"])
    for year in sorted({year for year, _ in counts}):
        before, after = (scores(p, year, year) for p in panels)
        review = guard(before, after, .03)
        for key in before:
            a, b = before[key], after[key]
            writer.writerow([year, key, counts[year, key], round(a, 6), round(b, 6),
                             round(b - a, 6), key in review])


if __name__ == "__main__":
    main()
