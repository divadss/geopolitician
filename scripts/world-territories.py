"""Compare conditional World 2000 trials and actual dated scenario outcomes."""
import argparse
import csv
import json
from pathlib import Path

# Percentages by the end of 2025. The upper bounds for the two federations are strict.
TARGETS = {
    "TLS": (97, 99), "MNE": (75, 90), "KOS": (75, 90), "SDS": (60, 80),
    "SML": (80, 95), "BOU": (5, 15), "SCO": (5, 15), "CAT": (2, 8),
    "XGL": (3, 10), "CSK": (0, .1), "USE": (0, .5),
}
FIRST = {"TLS": 2002, "MNE": 2006, "KOS": 2008, "SDS": 2011, "BOU": 2025}
STAGES = {"TLS": "Transferred", "KOS": "Declared", "CSK": "Federation", "USE": "Federation"}


def outcomes(report):
    """Use only the first 26 annual closes, also for the longer holdout run."""
    if (report["id"] != "world-2000" or report["opening"] != "2000-01-01"
            or report["failures"] or not report["passed"] or report["regions"] != 3470):
        raise ValueError("Invalid World 2000 report")
    samples = {s["date"]: s["society"] for s in report["samples"]}
    result = {}
    for year in range(2000, 2026):
        society = samples[f"{year + 1}-01-01"]
        stages = {p["id"]: p["stage"] for p in society["constitutionalProcesses"] or []}
        for area in TARGETS:
            if area == "SML":  # De facto control is not a declaration in the annual report.
                continue
            if stages.get(area) == STAGES.get(area, "Independent") or area in (society["federations"] or []):
                if year < FIRST.get(area, 2000):
                    raise ValueError(f"{area} settled prematurely in {year}")
                if area not in STAGES and area not in (society["independent"] or []):
                    raise ValueError(f"{area} missing from successors in {year}")
                result.setdefault(area, year)
    return result


def compare(probe, reports):
    trials = probe["trials"]
    records = {r["id"]: r for r in probe["results"]}
    if (trials < 1000 or (probe["start"], probe["end"]) != (2000, 2025)
            or records.keys() != TARGETS.keys() or len(probe["results"]) != len(TARGETS)):
        raise ValueError("Incomplete territorial trial set")
    columns = {}
    for path in reports:
        report = json.loads(path.read_text(encoding="utf-8"))
        column = f'year_seed_{report["eventSeed"]}'
        if column in columns:
            raise ValueError("Duplicate full simulation seed")
        columns[column] = outcomes(report)
    for code, (low, high) in TARGETS.items():
        row = records[code]
        hits = row["successes"]
        years = row.get("years") or {}
        if (not 0 <= hits <= trials or abs(row["rate"] - hits / trials) > 1e-10
                or code != "SML" and hits != sum(years.values())
                or any(not FIRST.get(code, 2000) <= int(y) <= 2025 or n < 0 for y, n in years.items())):
            raise ValueError(f"Invalid trials for {code}")
        percent = 100 * hits / trials
        ok = low <= percent and (percent < high if code in ("USE", "CSK") else percent <= high)
        yield dict(id=code, trials=trials, hits=hits, percent=f"{percent:.4f}",
                   min_pct=low, max_pct=high, upper_exclusive=int(code in ("USE", "CSK")), passed=int(ok),
                   **{name: data.get(code, "") for name, data in columns.items()})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("probe", type=Path)
    parser.add_argument("reports", type=Path, nargs="*")
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    rows = list(compare(json.loads(args.probe.read_text(encoding="utf-8")), args.reports))
    with args.out.open("w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
    failed = [r["id"] for r in rows if not r["passed"]]
    if failed:
        raise SystemExit(f"Outside calibration bands: {', '.join(failed)}")
    print(f'{len(rows)} bands passed on {rows[0]["trials"]} trials and {len(args.reports)} full reports')


if __name__ == "__main__":
    main()
