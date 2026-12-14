"""Compare annual World 2000 CLI audit snapshots to archived World Bank observations."""
import argparse
import csv
import contextlib
import io
import runpy
import json
from math import prod
from pathlib import Path
import sys

REFERENCE = Path(__file__).resolve().parents[1] / "docs/calibration/country-observations.csv"


def compare(report, observations):
    if report["id"] != "world-2000" or report["opening"] != "2000-01-01" or not report["passed"]:
        raise ValueError(f"Expected a successful World 2000 audit. {report['issues']}")
    annual = {int(s["date"][:4]): s for s in report["samples"] if s["date"].endswith("-01-01")}
    if 2001 not in annual:
        raise ValueError("The audit must include at least the first full calendar year")
    base = {r["id"]: r["realRatio"] for r in annual[2001]["focus"]}
    countries = {country for country, _ in observations}
    if set(base) != countries:
        raise ValueError("Missing countries in opening accounts")
    field = "statisticalPopulation" if "statisticalPopulation" in annual[2001]["focus"][0] else "population"
    previous = {r["id"]: r.get("openingStatisticalPopulation", r["openingPopulation"]) for r in annual[2001]["focus"]}
    initial = {r["id"]: (previous[r["id"]] + r[field]) / 2 for r in annual[2001]["focus"]}
    for date, state in sorted(annual.items()):
        if date > 2025:
            break
        if {c["id"] for c in state["focus"]} != countries:
            raise ValueError(f"Missing comparison country at {date}")
        for c in state["focus"]:
            iso = c["id"]
            # Approximate mid-year population by averaging adjacent January stocks.
            # Compare the same completed calendar year for GDP and population.
            ref = observations[iso, date - 1]
            people = observations[iso, date - 1][0] / observations[iso, 2000][0]
            growth = prod(1 + observations[iso, y][1] / 100 for y in range(2001, date))
            actual = c["realRatio"] / base[iso]
            pop = (previous[iso] + c[field]) / (2 * initial[iso])
            previous[iso] = c[field]
            yield [report["eventSeed"], iso, date, date - 1,
                   *[round(v, 4) for v in (100 * (pop - 1), 100 * (people - 1),
                                            100 * (actual - 1), 100 * (growth - 1),
                                            100 * (pop - people), 100 * (actual - growth),
                                            100 * c["debtRatio"], 100 * c["foodGap"])],
                   round(100 * c["inflation"], 4) if c.get("inflation") is not None else "",
                   round(ref[2], 4), c["civilianDeaths"], c["serviceDeaths"], c["refugeesAbroad"]]


def conflict_summary(reports):
    audit = runpy.run_path(str(Path(__file__).with_name("economy-audit.py")))
    benchmarks = audit["benchmarks"]()
    fields = ("population annualRealOutputRatio mandates episodes renewals ongoing confirmedOngoing frozen "
              "activeFrontDays stalemateDays civilianDeaths militaryDeaths indirectDeaths refugeesAbroad "
              "annualUnmetFoodShare").split()
    yield ["seed", "year", "accounts", "outputGapPct", "inputGapPct", "stalematePct", *fields]
    for report in reports:
        seed = report["eventSeed"]
        with contextlib.redirect_stdout(io.StringIO()):
            valid = audit["check"](report, seed, report["months"] // 12)
        if not valid:
            raise ValueError(f"World benchmark check failed for seed {seed}")
        base = report["samples"][1]["annualRealOutputRatio"]
        for row in report["samples"]:
            year = int(row["date"][:4]) - 1
            if not row["date"].endswith("-01-01") or year not in benchmarks:
                continue
            gdp, inputs = benchmarks[year]
            active = row["activeFrontDays"]
            yield [seed, year, report["passed"],
                   round(100 * (row["annualRealOutputRatio"] / base / gdp - 1), 3),
                   round(100 * (row["annualIndustrialTradeUsd"] / inputs - 1), 3),
                   round(100 * row["stalemateDays"] / active, 2) if active else "",
                   *[round(row[k], 7) if isinstance(row[k], float) else row[k] for k in fields]]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports", nargs="+", type=Path)
    parser.add_argument("--conflicts", type=Path, help="Also write world totals for full-year benchmark runs")
    args = parser.parse_args()
    with REFERENCE.open(encoding="utf-8") as file:
        reader = csv.reader(file)
        next(reader)
        observations = {(iso, int(year)): (int(pop), float(growth), float(prices))
                        for iso, year, pop, growth, prices in reader}
    out = csv.writer(sys.stdout, lineterminator="\n")
    out.writerow("seed iso january year population_pct wdi_population_pct gdp_pct wdi_gdp_pct "
                 "population_gap_pp gdp_gap_pp debt_pct food_gap_pct inflation_pct wdi_cpi_pct "
                 "civilian_deaths service_deaths refugees_abroad".split())
    reports = [json.loads(path.read_text(encoding="utf-8")) for path in args.reports]
    for report in reports:
        out.writerows(compare(report, observations))
    if args.conflicts:
        rows = list(conflict_summary(reports))
        with args.conflicts.open("w", encoding="utf-8", newline="") as file:
            csv.writer(file, lineterminator="\n").writerows(rows)


if __name__ == "__main__":
    main()
