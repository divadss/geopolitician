"""Compare annual real GDP in two non-overlapping five-year windows of World 2000."""
import argparse
import csv
import json
from math import prod
from pathlib import Path
from statistics import mean, median

REFERENCE = Path(__file__).resolve().parents[1] / "docs/calibration/global-observations.csv"


def compare(panel, reference, start):
    last = start + 4
    excluded = {code for year in range(2000, last + 1) for code in panel[year][1]}
    rates = [f"growth{y}" for y in range(start + 1, last + 1)]
    for country in reference:
        code = country["id"]
        if code in excluded or not all(country[k] for k in rates):
            continue
        if not all(code in panel[y][0] for y in range(start, last + 1)):
            continue
        initial, final = panel[start][0][code], panel[last][0][code]
        observed = prod(1 + float(country[k]) / 100 for k in rates)
        if initial > 0:
            yield dict(id=code, start=start, end=last, simulated=final / initial - 1,
                       observed=observed - 1, gap_pp=100 * (final / initial - observed))


def annual_audit(report):
    """The annual indices have a common denominator for each country."""
    if report["id"] != "world-2000" or not report["passed"] or report["failures"]:
        raise ValueError("Expected a successful World 2000 audit-all run")
    samples = {s["date"]: s for s in report["samples"]}
    panel = {}
    for year in range(2000, 2010):
        sample = samples.get(f"{year + 1}-01-01")
        if not sample or len(sample["focus"]) != 198:
            raise ValueError(f"Expected all 198 countries for {year}")
        panel[year] = ({row["id"]: row["realRatio"] for row in sample["focus"]},
                       {s["parent"] for s in sample["society"].get("successors") or []})
    return panel


def sector_audit(rows):
    if len(rows) < 120 or len({r["EventSeed"] for r in rows}) != 1:
        raise ValueError("Provide at least 120 months from one seed")
    for index, row in enumerate(rows[:120], 1):
        if row["Date"] != f"{2000 + index // 12}-{index % 12 + 1:02}-01" or not row.get("realOutputUsd"):
            raise ValueError(f"Missing monthly output at month {index}")
        if any(row["checks"].values()):
            raise ValueError(f"Sector audit failed at {row['Date']}")
    panel = {}
    for index in range(10):
        months = rows[index * 12:(index + 1) * 12]
        countries = set.intersection(*(set(m["realOutputUsd"]) for m in months))
        panel[2000 + index] = ({c: sum(m["realOutputUsd"][c] for m in months) for c in countries},
                               {p for m in months for p in m.get("excludedParents") or []})
    return panel


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="10 years of audit-all JSON or sector-audit.cs JSONL")
    parser.add_argument("--csv", type=Path)
    args = parser.parse_args()
    content = args.report.read_text(encoding="utf-8")
    try:
        report = json.loads(content)
    except json.JSONDecodeError:
        panel = sector_audit([json.loads(line) for line in content.splitlines() if line.strip()])
    else:
        panel = annual_audit(report)
    with REFERENCE.open(encoding="utf-8") as file:
        reference = list(csv.DictReader(file))
    results = []
    for year in (2000, 2005):
        country_rows = list(compare(panel, reference, year))
        errors = [abs(r["gap_pp"]) for r in country_rows]
        if not errors:
            parser.error(f"No comparable observations for {year}")
        print(f"{year}–{year+4} MAE {mean(errors):.3f} pp, median {median(errors):.3f} pp, "
              f"above 15 pp {sum(e > 15 for e in errors)}/{len(country_rows)}")
        results.extend(country_rows)
    if args.csv:
        with args.csv.open("w", newline="", encoding="utf-8") as file:
            writer = csv.DictWriter(file, fieldnames=results[0].keys(), lineterminator="\n")
            writer.writeheader()
            writer.writerows(results)


if __name__ == "__main__":
    main()
