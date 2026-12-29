"""Run or read whole-world audits, compare annual outcomes, and check long runs."""
import argparse
import csv
import gzip
import json
import math
import subprocess
from collections import defaultdict
from datetime import date
from pathlib import Path
from statistics import median, quantiles

import world_domains

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = ROOT / "docs/calibration/world-reference.csv"
SCENARIO = ROOT / "data/scenarios/00-world.json"
CLI = ROOT / "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll"
# WDI expresses earlier observations in the rebased unit. The engine retains the
# original accounting currency. Scale observations, never mutate an in-game wallet.
UNITS = dict(AZM=5000, ECS=25000, MGF=5, SRG=1000, AFA=1000, BYR=10000, GHC=10000, MRO=10, MZM=1000, ROL=10000,
             STD=1000, SLL=1000, SDD=100, TJR=1000, TRL=1000000, VEB=1000,
             ZMK=1000, ZWD=1000)
EURO = dict(GRD=(2001, 340.75), SIT=(2007, 239.64), CYP=(2008, .585274),
            MTL=(2008, .4293), SKK=(2009, 30.126), EEK=(2011, 15.6466),
            LVL=(2014, .702804), LTL=(2015, 3.4528), HRK=(2023, 7.5345))
POINTS = {"debt", "growth", "unemployment", "inflation"}


def quote(unit, year, value):
    if not value or unit.startswith("SIM-") or unit == "ZWD" and year >= 2006 or unit == "VEB" and year >= 2018:
        return None  # multiple incompatible quotation regimes
    if unit == "SVC" and year >= 2001:
        return 8.75 * value
    if unit in EURO and year >= EURO[unit][0]:
        return EURO[unit][1] * value
    return UNITS.get(unit, 1) * value


def reference():
    with REFERENCE.open() as file:
        refs = {(r["id"], int(r["year"])): {k: float(v) if v else None for k, v in r.items()
                if k not in ("id", "year")} for r in csv.DictReader(file)}
    with REFERENCE.with_name("world-supplement.csv").open() as file:
        for r in csv.DictReader(file):
            row = refs[r["id"], int(r["year"])]
            key, value = r["metric"], float(r["value"])
            if row.get(key) is not None or not math.isfinite(value) or not r["source"]:
                raise ValueError(f"Invalid or duplicate observation {r}")
            row[key] = value
    with REFERENCE.with_name("world-consumption.csv").open() as file:
        for r in csv.DictReader(file):
            row = refs[r["id"], int(r["year"])]
            value = float(r["household_consumption_2020_usd"])
            if "household" in row or not math.isfinite(value) or value <= 0:
                raise ValueError(f"Invalid or duplicate household expenditure {r}")
            row["household"] = value
    with REFERENCE.with_name("world-living.csv").open() as file:
        for r in csv.DictReader(file):
            row = refs[r["id"], int(r["year"])]
            key, value = r["metric"], float(r["value"])
            if (key not in {"productivity", "income"} or key in row or not math.isfinite(value)
                    or value <= 0 or not r["source"]):
                raise ValueError(f"Invalid or duplicate living standards series {r}")
            row[key] = value
    return refs


def run(args):
    if args.report:
        if args.report.suffix == ".gz":
            with gzip.open(args.report) as report:
                return json.load(report)
        return json.loads(args.report.read_text())
    days = (date(2000 + args.years, 1, 1) - date(2000, 1, 1)).days
    result = subprocess.run(["dotnet", str(CLI), "audit-all", str(SCENARIO), str(days),
                             str(args.seed), "--calibration", args.mode], cwd=ROOT, stdout=subprocess.PIPE)
    if not result.stdout:
        raise RuntimeError(f"Engine stopped with exit code {result.returncode}")
    (args.out / "audit.json").write_bytes(result.stdout)
    return json.loads(result.stdout)


def per_capita_index(value, population, base, base_population):
    if (value is None or value < 0 or not population or population <= 0 or
            not base or base <= 0 or not base_population or base_population <= 0):
        return None
    return 100 * (value / population) / (base / base_population)


def reference_area(row):
    """Match regional observations on consistent boundaries, preserving sovereign debt and trade."""
    if not row or not row.get("referenceArea"):
        return row
    area = row["referenceArea"]
    fields = {"population", "statisticalPopulation", "realRatio", "employment", "annualEmployment",
              "annualRealConsumption", "annualRealHouseholdIncome", "annualGenerationTwh"}
    if (set(area) != fields or any(not isinstance(x, (int, float)) or not math.isfinite(x) or x < 0
                                   for x in area.values()) or area["employment"] > 1.000001 or
            area["statisticalPopulation"] > area["population"]):
        raise ValueError(f"Invalid fixed territory observation for {row.get('id')}")
    return {**row, **area}


def opening_areas():
    # Match HistoricalWorldLoader. A later separation changes the government
    # reporting the output but not the footprint used by ReferenceGeography.
    world = json.loads(SCENARIO.read_text())
    profile = SCENARIO.parents[1] / "catalogs" / world["historicalCatalog"]
    territories = json.loads(profile.read_text())["territories"]
    codes = {c["id"] for c in world["countries"]}
    parts = {k: territories[k]["sovereign"] for k in codes
             if territories.get(k, {}).get("status") == "Constituent territory"}
    areas = {k: [k] for k in codes - parts.keys()}
    for part, parent in sorted(parts.items()):
        if parent not in areas:
            raise ValueError(f"Unknown opening administration {parent} for {part}")
        areas[parent].append(part)
    return areas


def area_targets(refs, members, year):
    """Combine only additive observations on a common opening territory."""
    if len(members) == 1:
        return {}

    def total(metric, when):
        values = [refs.get((code, when), {}).get(metric) for code in members]
        return math.fsum(values) if all(v is not None for v in values) else None

    # Keep the original series when a constituent has no comparable data.
    # In particular, do not treat missing GDP as zero in the base year.
    targets = {}
    for key in ("population", "generation"):
        value = total(key, year)
        if value is not None:
            targets[key] = value
    initial, current = total("real", 2000), total("real", year)
    if initial is not None and initial > 0 and current is not None:
        targets["growth"] = 100 * (current / initial - 1)
    return targets


def compare(row, previous, first, ref, initial, year, targets=None):
    row, previous, first = map(reference_area, (row, previous, first))
    observed = ref.copy()
    observed["quote"] = quote(row["currency"], year, ref.get("quote"))
    observed["growth"] = 100 * (ref["real"] / initial["real"] - 1) if ref.get("real") and initial.get("real") else ref.get("growth")
    # The per-capita household series below still needs its own denominator.
    # Do not mutate the source rows or sum rates and sovereign accounts.
    if targets:
        observed.update(targets)
    start = previous["statisticalPopulation"] if previous else row["openingStatisticalPopulation"]
    model = dict(debt=100 * row["debtRatio"] if row.get("debtRatio") is not None else None,
                 population=(start + row["statisticalPopulation"]) / 2,
                 growth=100 * (row["realRatio"] / first["realRatio"] - 1) if first["realRatio"] else None,
                 unemployment=100 * (1 - row["employment"]),
                 inflation=100 * row["annualInflation"] if row.get("annualInflation") is not None else None,
                 imports=row["annualImportsUsd"], exports=row["annualExportsUsd"],
                 reserves=row.get("closingReservesUsd"), generation=row["annualGenerationTwh"], quote=row["annualQuote"])
    # Compare volumes per resident, not dollar levels across different base years.
    # Older audit files did not collect household expenditure.
    if "annualRealConsumption" in first or "annualRealHouseholdIncome" in first:
        # Household ledgers include all administered regions, including those
        # reported separately in population statistics (e.g. Hong Kong).
        base_population = (first["openingPopulation"] + first["population"]) / 2
        opening = previous["population"] if previous else row["openingPopulation"]
        population = (opening + row["population"]) / 2
        if "annualRealConsumption" in first:
            model["consumption"] = per_capita_index(row.get("annualRealConsumption"), population,
                                                    first["annualRealConsumption"], base_population)
            observed["consumption"] = per_capita_index(ref.get("household"), ref.get("population"),
                                                       initial.get("household"), initial.get("population"))
        if "annualRealHouseholdIncome" in first:
            model["income"] = per_capita_index(row.get("annualRealHouseholdIncome"), population,
                                               first["annualRealHouseholdIncome"], base_population)
            # All three sources have already been converted to real income per capita.
            observed["income"] = per_capita_index(ref.get("income"), 1, initial.get("income"), 1)
    if "annualEmployment" in first:
        # The same constant opening GDP denominator cancels in realRatio / first.realRatio.
        model["productivity"] = per_capita_index(row["realRatio"], row.get("annualEmployment"),
                                                 first["realRatio"], first["annualEmployment"])
        observed["productivity"] = per_capita_index(ref.get("productivity"), 1, initial.get("productivity"), 1)
    for key, value in model.items():
        historical = observed.get(key)
        gap = None
        if value is not None and historical is not None:
            if key in POINTS:
                gap = value - historical
            elif historical > 0:
                gap = 100 * (value / historical - 1)
        yield key, value, historical, gap


def trade_errors(gaps):
    """Report the tails separately so changes in coverage cannot hide outliers."""
    for (year, key), vals in sorted(gaps.items()):
        if key not in ("imports", "exports", "reserves") or not vals:
            continue
        errors = list(map(abs, vals))
        p90 = quantiles(errors, n=10, method="inclusive")[-1] if len(errors) > 1 else errors[0]
        yield (year, key, len(vals), round(median(errors), 5), round(p90, 5),
               sum(v < -75 for v in vals), sum(v > 100 for v in vals))


def annual_vitals(sample, prior):
    births, deaths, conflict = (sample[key] - prior.get(key, 0) for key in
                               ("totalBirths", "totalOrdinaryDeaths", "totalConflictDeaths"))
    change = sample["population"] - prior["population"]
    if min(births, deaths, conflict) < 0 or change != births - deaths - conflict:
        raise ValueError(f"World population balance failed at {sample['date']}")
    return births, deaths, conflict, change


def validate(report, destination, baseline=None):
    if report["id"] != "world-2000" or report["opening"] != "2000-01-01" or report["months"] % 12:
        raise ValueError("Expected complete years of World 2000")
    if not report["passed"] or report["failures"]:
        raise ValueError(report["issues"])
    years = report["months"] // 12
    annual = {int(s["date"][:4]) - 1: s for s in report["samples"] if s["date"].endswith("-01-01")}
    if not years or len(annual) != sum(s["date"].endswith("-01-01") for s in report["samples"]) or sorted(annual) != list(range(2000, 2000 + years)):
        raise ValueError("Incomplete annual series")
    # After the last historical data point, retain yearly world outcomes and
    # balance-sheet warning signs for comparison between seeds and scenarios.
    fields = ("population", "annualRealOutputRatio", "annualRealGrowth", "annualUnmetFoodShare",
              "medianDebtRatio", "governmentsInArrears", "annualDefaultEntries", "highInflation",
              "exchangeCrises", "ongoing", "refugeesAbroad")
    with (destination / "stress.csv").open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["year", "births", "ordinaryDeaths", "conflictDeaths", "populationChange",
                         *fields, "zeroReserves", "panelSize"])
        prior = {"population": report["openingPopulation"]}
        for year, sample in sorted(annual.items()):
            if sample["population"] <= 0 or not 0 <= sample["annualUnmetFoodShare"] <= 1:
                raise ValueError(f"Invalid world totals in {year}")
            writer.writerow([year, *annual_vitals(sample, prior), *(sample[k] for k in fields),
                             sum(r.get("closingReservesUsd") == 0 for r in sample["focus"]), len(sample["focus"])])
            prior = sample
    refs = reference()
    first = {r["id"]: r for r in annual[2000]["focus"]}
    areas = opening_areas()
    expected = set(areas)
    if set(first) != expected:
        raise ValueError(f"Check audit-all coverage: {sorted(set(first) ^ expected)}")
    gaps = defaultdict(list)
    warnings = []
    previous = {}
    country_errors = {}
    with (destination / "countries.csv").open("w", newline="") as file:
        out = csv.writer(file, lineterminator="\n")
        out.writerow(["id", "year", "metric", "model", "reference", "error", "unit"])
        for year, sample in sorted(annual.items()):
            panel = sample["focus"]
            absent = set(sample.get("withoutTerritory", []))
            if len(panel) + len(absent) != len(first) or {r["id"] for r in panel} | absent != set(first):
                raise ValueError(f"{year} changed coverage of the opening panel")
            for code in sorted(absent):
                previous.pop(code, None)
                warnings.append([year, code, "withoutTerritory", None, None])
            if len(panel) != len({r["id"] for r in panel}):
                raise ValueError(f"{year} changed coverage of the opening panel")
            for r in panel:
                code = r["id"]
                prior = previous.get(code)
                for k, v in r.items():
                    if isinstance(v, float) and not math.isfinite(v):
                        raise ValueError((year, code, k, v))
                if (r["population"] < 0 or r["realRatio"] < 0 or r["annualQuote"] <= 0 or
                        r.get("annualRealConsumption", 0) < 0 or r.get("annualEmployment", 0) < 0 or
                        (r.get("closingReservesUsd") or 0) < -1e-6 or not 0 <= r["employment"] <= 1.000001):
                    raise ValueError((year, code, "invalid state"))
                if prior:
                    for key in ("population", "realRatio"):
                        if prior[key] and not .5 < r[key] / prior[key] < 2:
                            warnings.append([year, code, key, prior[key], r[key]])
                targets = area_targets(refs, areas[code], year)
                for key, value, historical, gap in compare(r, prior, first[code], refs.get((code, year), {}),
                                                           refs.get((code, 2000), {}), year, targets):
                    out.writerow([code, year, key, value, historical, gap, "pp" if key in POINTS else "%"])
                    if gap is not None:
                        gaps[year, key].append(gap)
                        # New indicators remain diagnostic until their baselines are reviewed.
                        if year == 2004 and key not in {"consumption", "income", "productivity"}:
                            country_errors[code, key] = abs(gap)
                previous[code] = r
    with (destination / "reference-areas.csv").open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["year", "id", "field", "current_borders", "opening_borders"])
        for year, sample in sorted(annual.items()):
            for row in sample["focus"]:
                for key, value in (row.get("referenceArea") or {}).items():
                    writer.writerow([year, row["id"], key, row.get(key), value])
    with (destination / "trade-errors.csv").open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["year", "metric", "count", "median_absolute_pct", "p90_absolute_pct",
                         "below_quarter_of_reference", "above_twice_reference"])
        writer.writerows(trade_errors(gaps))
    with (destination / "warnings.csv").open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["year", "id", "metric", "previous", "current"])
        writer.writerows(warnings)
    summary = {}
    with (destination / "summary.csv").open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["year", "metric", "count", "median_absolute_error", "median_signed_error", "unit"])
        for (year, key), vals in sorted(gaps.items()):
            error = median(map(abs, vals))
            summary[year, key] = (len(vals), error)
            writer.writerow([year, key, len(vals), round(error, 5), round(median(vals), 5), "pp" if key in POINTS else "%"])
    print(f"{years} years, {len(first)} opening countries, {report['countries']} final countries, "
          f"{len(warnings)} large yearly movements to inspect")
    for year in sorted({2004, 2025, 2049, 2099, 1999 + years} & set(annual)):
        results = [f"{k} {error:.2f} ({n})" for (y, k), (n, error) in summary.items() if y == year]
        print(year, annual[year]["population"], ", ".join(results))
    if country_errors:
        with (destination / "country-errors.csv").open("w", newline="") as file:
            writer = csv.writer(file, lineterminator="\n")
            writer.writerow(["id", "metric", "absolute_error_2004"])
            for (code, key), error in sorted(country_errors.items()):
                writer.writerow([code, key, round(error, 5)])
    world_domains.export(annual, destination)
    if baseline:
        if report["eventSeed"] != 2000 or report["calibration"] != "historical":
            raise ValueError("Baseline requires historical mode and seed 2000")
        check_baseline(baseline, destination, country_errors, summary, any(s.get("domains") for s in annual.values()))


def check_baseline(baseline, destination, country_errors, summary, domains):
    """Use one revision for country, year and domain comparisons, even in an exported audit."""
    # Complete every comparison so a single country does not conceal
    # unrelated regressions or prevent the diagnostic exports.
    failures = []
    try:
        check_countries(baseline.with_name("world-country-errors-2004.csv"), country_errors)
    except ValueError as error:
        failures.append(str(error))
    if domains:
        try:
            world_domains.regressions(destination, baseline.with_name("world-domains-baseline.csv"))
        except ValueError as error:
            failures.append(str(error))
    with baseline.open() as file:
        for r in csv.DictReader(file):
            year, key = int(r["year"]), r["metric"]
            n, error = summary.get((year, key), (0, math.inf))
            threshold = float(r["median_absolute_error"]) * 1.1 + (.25 if key in POINTS else .5)
            if n < int(r["count"]) or error > threshold:
                failures.append(f"{year} {key} fell below coverage or exceeded tolerance ({n}, {error}, {threshold})")
    if failures:
        raise ValueError("\n".join(failures))


def check_countries(path, errors):
    # A single broken country can go undetected by the worldwide median.
    limits = dict(debt=12, population=3, growth=8, inflation=6, unemployment=4, generation=30,
                  imports=40, exports=40, reserves=100, quote=50)
    failures = []
    with path.open() as file:
        for r in csv.DictReader(file):
            code, key = r["id"], r["metric"]
            limit = float(r["absolute_error_2004"]) * 1.35 + limits[key]
            value = errors.get((code, key))
            if value is None or not math.isfinite(value) or value > limit:
                failures.append(f"{code} {key} missing or above tolerance in 2004 ({value}, {limit})")
    if failures:
        raise ValueError("\n".join(failures))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--report", type=Path)
    source.add_argument("--years", type=int, choices=[5, 26, 50, 100], default=5)
    parser.add_argument("--seed", type=int, default=2000)
    parser.add_argument("--mode", choices=["historical", "free"], default="historical")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--baseline", type=Path,
                        help="Summary CSV next to world-country-errors-2004.csv and world-domains-baseline.csv")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    validate(run(args), args.out, args.baseline)


if __name__ == "__main__":
    main()
