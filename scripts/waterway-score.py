"""Compare complete simulated 2005 inland freight accounts with Eurostat."""
import argparse
import csv
from collections import defaultdict
from math import isfinite
from pathlib import Path
from statistics import mean, median

REFERENCE = Path(__file__).resolve().parents[1] / "docs/calibration/waterways-2005.csv"


def score(report):
    with REFERENCE.open(encoding="utf-8") as inp:
        observations = {r["country"]: float(r["eurostatIwwPct"]) for r in csv.DictReader(inp)}
    totals = defaultdict(float)
    water = defaultdict(float)
    seen = set()
    with report.open(encoding="utf-8-sig") as inp:
        for row in csv.DictReader(inp):
            month, country = int(row["month"]), row["country"]
            if not 61 <= month <= 72 or country not in observations:
                continue
            if (month, country) in seen:
                raise ValueError(f"Duplicate observation for {month} / {country}")
            seen.add((month, country))
            work = [float(row[mode + "Tkm"]) for mode in ("road", "rail", "river")]
            if not all(isfinite(x) and x >= 0 for x in work):
                raise ValueError(f"Invalid volume for {month} / {country}")
            totals[country] += sum(work)
            water[country] += work[2]
    if len(seen) != 12 * len(observations):
        raise ValueError("Expected months 61–72 for every reference country")
    errors = []
    print("country,referencePct,simulationPct,errorPP")
    for country, reference in observations.items():
        value = 100 * water[country] / totals[country]
        errors.append(abs(value - reference))
        print(f"{country},{reference:.1f},{value:.3f},{value - reference:.3f}")
    print(f"Mean absolute error {mean(errors):.3f} pp, median {median(errors):.3f} pp")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    score(parser.parse_args().report)
