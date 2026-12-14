"""Compare five- or 25-year growth in World 2000 audit-all reports, weighting countries equally."""
import argparse
import csv
import json
from math import prod
from pathlib import Path
from statistics import mean, median

REFERENCE = Path(__file__).resolve().parents[1] / "docs/calibration/global-observations.csv"


CALIBRATION = Path(__file__).resolve().parents[1] / "data/catalogs/opening-calibration-2000.json"


def country_results(report, codes, end):
    if (report["id"] != "world-2000" or report["opening"] != "2000-01-01"
            or not report["passed"] or report["failures"]):
        raise ValueError(f"Expected successful World 2000 audit, got {report['issues']}")
    annual = {s["date"]: s["focus"] for s in report["samples"]}
    years = []
    for year in range(2001, end + 2):
        focus = annual.get(f"{year}-01-01", [])
        indexed = {r["id"]: r for r in focus}
        if len(focus) != len(codes) or set(indexed) != codes:
            raise ValueError("Incomplete country coverage. Use audit-all for the full selected period.")
        years.append(indexed)
    first, previous, last = years[0], years[-2], years[-1]
    # The growth measure uses mid-year populations. Each endpoint contributes
    # only half a year of flows. Keep border changes and other adjustments visible.
    weights = [.5] + [1.] * (len(years) - 2) + [.5]
    for code in codes:
        row = last[code]
        # Compare matching statistical areas, keeping the full population for the flow ledger.
        field = "statisticalPopulation" if "statisticalPopulation" in row else "population"
        opening = first[code].get("openingStatisticalPopulation", first[code]["openingPopulation"])
        pop = (row[field] + previous[code][field]) / (opening + first[code][field])
        total_pop = (row["population"] + previous[code]["population"]) / (
            first[code]["openingPopulation"] + first[code]["population"])
        gdp = row["realRatio"] / first[code]["realRatio"]
        arrears = row["paymentArrears"]
        residents = (first[code]["openingPopulation"] + first[code]["population"]) / 2
        natural = sum(w * (y[code]["births"] - y[code]["deaths"]) for w, y in zip(weights, years))
        moves = sum(w * y[code]["netMigration"] for w, y in zip(weights, years))
        yield code, dict(population=pop - 1, gdp=gdp - 1, debt=row["debtRatio"],
                         inflation=row["inflation"], food=row["foodGap"],
                         arrears=None if arrears is None else int(arrears > 1e-6),
                         food_unaffordable=row.get("foodUnaffordable"), food_unavailable=row.get("foodUnavailable"),
                         harvest_share=row.get("foodHarvestShare"), net_import_share=row.get("foodNetImportShare"),
                         stock_months=row.get("foodStockMonths"),
                         natural_pp=100 * natural / residents, migration_pp=100 * moves / residents,
                         other_population_pp=100 * (total_pop - 1 - (natural + moves) / residents))


def read_runs(reports, reference, year):
    results = {}
    excluded = set()
    mode = None
    for path in reports:
        report = json.loads(path.read_text(encoding="utf-8"))
        calibration = report.get("calibration", "historical")
        if mode is not None and mode != calibration:
            raise ValueError("Compare calibration modes separately")
        mode = calibration
        seed = report["eventSeed"]
        if seed in results:
            raise ValueError(f"Repeated seed {seed}")
        results[seed] = dict(country_results(report, reference.keys(), year))
        last = next(s for s in report["samples"] if s["date"] == f"{year + 1}-01-01")
        outside = last["population"] - sum(c["population"] for c in last["focus"])
        parents = {state["parent"] for sample in report["samples"] if sample["date"] <= last["date"]
                   for state in sample["society"].get("successors") or []}
        excluded.update(parents)
        if outside or parents:
            message = f"Excluded parents: {sorted(parents)}" if parents else "Check --exclude for affected parents."
            print(f"Seed {seed}: {outside} residents outside the opening country panel. "
                  f"New states: {last['society']['independent']}. {message}")
    return results, excluded, mode


def compare(reference, results, excluded, mode, end):
    inputs = json.loads(CALIBRATION.read_text(encoding="utf-8"))["countries"]
    last_population = f"pop{end}"
    rates = [f"growth{y}" for y in range(2001, end + 1)]
    rows = []
    for code, observed in sorted(reference.items()):
        runs = [r[code] for r in results.values()]
        row = dict(id=code)
        for key in runs[0]:
            # A change of territory can restart the price history. Compare only
            # countries with a complete series across the selected seeds.
            values = [r[key] for r in runs]
            row[key] = None if None in values else mean(values)
        for key in ("population", "gdp"):
            ratio = None
            if key == "population" and observed["pop2000"] and observed[last_population]:
                ratio = int(observed[last_population]) / int(observed["pop2000"])
            if key == "gdp" and all(observed[k] for k in rates):
                ratio = prod(1 + float(observed[k]) / 100 for k in rates)
            if code in excluded:
                ratio = None
            row[key + "_gap_pp"] = None if ratio is None else 100 * (row[key] + 1 - ratio)
            row[key + "_relative_pct"] = None if not ratio else 100 * ((row[key] + 1) / ratio - 1)
        # Compare published flows and stocks on the same interval. Never
        # substitute the residual for migration in the engine.
        historical = {r["year"]: r for r in inputs.get(code, {}).get("historical", [])}
        series = [historical.get(y, {}) for y in range(2000, end + 1)]
        row["input_migration_pp"] = row["input_population_gap_pp"] = None
        if mode == "historical" and row["population_gap_pp"] is not None and all(
                all(k in r for k in ("birthRate", "deathRate", "netMigration")) for r in series):
            initial = float(observed["pop2000"])
            level = initial
            migration = 0
            for index, year in enumerate(series):
                weight = .5 if index in (0, len(series) - 1) else 1
                migration += weight * year["netMigration"]
                level += weight * (level * (year["birthRate"] - year["deathRate"]) + year["netMigration"])
            row["input_migration_pp"] = 100 * migration / initial
            row["input_population_gap_pp"] = 100 * (level - int(observed[last_population])) / initial
        rows.append(row)
    return rows


def summarize(rows, seeds, end):
    print("Seeds", sorted(seeds), "through", end)
    for metric, threshold in (("population", 2), ("gdp", 15)):
        key = metric + "_gap_pp"
        errors = [abs(r[key]) for r in rows if r[key] is not None]
        relative = metric + "_relative_pct"
        ratios = [abs(r[relative]) for r in rows if r[relative] is not None]
        if not ratios:
            raise ValueError(f"No historical coverage for {metric}")
        print(metric, f"MAE {mean(errors):.3f} pp, median {median(errors):.3f} pp, median absolute relative error {median(ratios):.3f}% (n={len(errors)})")
        if end == 2004:
            print(f"above {threshold} pp {sum(e > threshold for e in errors)}/{len(errors)}")
    for key, threshold in (("food", .05), ("debt", 1), ("inflation", .15), ("arrears", 0)):
        known = [r[key] for r in rows if r[key] is not None]
        print(key, sum(value > threshold for value in known), f"(n={len(known)})")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports", nargs="+", type=Path)
    parser.add_argument("--csv", type=Path)
    parser.add_argument("--baseline", nargs="+", type=Path, metavar="REPORT",
                        help="Compare the same seeds and mode on one common territorial panel")
    parser.add_argument("--year", type=int, choices=(2004, 2024), default=2004)
    parser.add_argument("--exclude", nargs="+", default=[], metavar="ISO",
                        help="Omit growth comparisons for countries affected by border changes")
    args = parser.parse_args()
    with REFERENCE.open(encoding="utf-8") as file:
        reference = {r["id"]: r for r in csv.DictReader(file)}
    if len(reference) != 198:
        raise ValueError("Expected 198 opening countries and territories")
    if not set(args.exclude) <= reference.keys() or len(set(args.exclude)) == len(reference):
        parser.error("Provide a subset of the country codes in the reference table")
    results, excluded, mode = read_runs(args.reports, reference, args.year)
    excluded.update(args.exclude)
    if args.baseline:
        previous, parents, old_mode = read_runs(args.baseline, reference, args.year)
        if old_mode != mode or previous.keys() != results.keys():
            parser.error("The baseline must use the same calibration mode and seed set")
        excluded.update(parents)
        before = compare(reference, previous, excluded, mode, args.year)
        print("Baseline")
        summarize(before, previous, args.year)
        print("Candidate")
    rows = compare(reference, results, excluded, mode, args.year)
    summarize(rows, results, args.year)
    if args.baseline:
        for old, new in zip(before, rows, strict=True):
            for key, value in old.items():
                if key != "id" and not key.startswith("input_"):
                    new["baseline_" + key] = value
    if args.csv:
        with args.csv.open("w", newline="", encoding="utf-8") as file:
            writer = csv.DictWriter(file, fieldnames=rows[0].keys(), lineterminator="\n")
            writer.writeheader()
            writer.writerows(rows)


if __name__ == "__main__":
    main()
