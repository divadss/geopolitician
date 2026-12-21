"""Measure sensitivity of the production field model against COW military deaths.
The implied strength is an exposure equivalent, never used as an input to a war.
"""
import argparse
import csv
from datetime import date
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = ROOT / "docs/calibration/war-scale-reference.csv"


def historical_cases(cow=None):
    with REFERENCE.open(encoding="utf-8") as source:
        cases = list(csv.DictReader(source))
    if cow:
        with cow.open(encoding="latin-1", newline="") as source:
            raw = list(csv.DictReader(source))
        for case in cases:
            rows = [r for r in raw if "COW4-" + r["WarNum"] == case["record"]]

            def observed(r, key, n):
                return date(*(int(r[key + part + n]) for part in ("Year", "Month", "Day")))

            start = min(observed(r, "Start", "1") for r in rows)
            end = max(observed(r, "End", "2" if int(r["EndYear2"]) > 0 else "1") for r in rows)
            deaths = sum(max(0, int(r["BatDeath"])) for r in rows)
            if (start.isoformat(), end.isoformat(), deaths) != (case["start"], case["end"], int(case["military"])):
                raise ValueError(f"Different source definition for {case['record']}")
    return cases


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cow", type=Path, help="Optional original COW Inter-StateWarData_v4.0.csv for verification")
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    cli = ROOT / "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll"
    result = subprocess.run(["dotnet", str(cli), "front-audit", "--exposure"], check=True,
                            capture_output=True, text=True, cwd=ROOT)
    rates = {row["name"]: row["perThousand"] for row in map(json.loads, result.stdout.splitlines())}
    if not 0 < rates["intermittent"] < rates["border"] < rates["conventional"] < rates["total"]:
        raise ValueError(f"Unexpected exposure ordering {rates}")
    cases = historical_cases(args.cow)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    with args.out.open("w", newline="", encoding="utf-8") as out:
        writer = csv.writer(out, lineterminator="\n")
        writer.writerow(["case", "record", "days", "military", "deathsPerDay", "profile",
                         "perThousand", "equivalentEngaged", "equivalentAtHalfRate", "equivalentAtDoubleRate"])
        for case in cases:
            duration = (date.fromisoformat(case["end"]) - date.fromisoformat(case["start"])).days + 1
            daily = int(case["military"]) / duration
            rate = rates[case["profile"]]
            implied = 1000 * daily / rate
            writer.writerow([case["case"], case["record"], duration, case["military"], round(daily, 2),
                             case["profile"], round(rate, 4), round(implied), round(2 * implied), round(implied / 2)])


if __name__ == "__main__":
    main()
