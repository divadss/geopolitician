"""Run or read whole-world audits, compare annual outcomes, and check long runs."""
import argparse
import csv
import json
import math
import subprocess
from collections import defaultdict
from datetime import date
from pathlib import Path
from statistics import median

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
POINTS = {"growth", "unemployment", "inflation"}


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
        return {(r["id"], int(r["year"])): {k: float(v) if v else None for k, v in r.items()
                if k not in ("id", "year")} for r in csv.DictReader(file)}


def run(args):
    if args.report:
        return json.loads(args.report.read_text())
    days = (date(2000 + args.years, 1, 1) - date(2000, 1, 1)).days
    result = subprocess.run(["dotnet", str(CLI), "audit-all", str(SCENARIO), str(days),
                             str(args.seed), "--calibration", args.mode], cwd=ROOT, stdout=subprocess.PIPE)
    if not result.stdout:
        raise RuntimeError(f"Engine stopped with exit code {result.returncode}")
    (args.out / "audit.json").write_bytes(result.stdout)
    return json.loads(result.stdout)


def compare(row, previous, first, ref, initial, year):
    observed = ref.copy()
    observed["quote"] = quote(row["currency"], year, ref.get("quote"))
    observed["growth"] = 100 * (ref["real"] / initial["real"] - 1) if ref.get("real") and initial.get("real") else None
    start = previous["statisticalPopulation"] if previous else row["openingStatisticalPopulation"]
    model = dict(population=(start + row["statisticalPopulation"]) / 2,
                 growth=100 * (row["realRatio"] / first["realRatio"] - 1) if first["realRatio"] else None,
                 unemployment=100 * (1 - row["employment"]),
                 inflation=100 * row["annualInflation"] if row.get("annualInflation") is not None else None,
                 imports=row["annualImportsUsd"], exports=row["annualExportsUsd"],
                 reserves=row.get("closingReservesUsd"), generation=row["annualGenerationTwh"], quote=row["annualQuote"])
    for key, value in model.items():
        historical = observed.get(key)
        gap = None
        if value is not None and historical is not None:
            if key in POINTS:
                gap = value - historical
            elif historical > 0:
                gap = 100 * (value / historical - 1)
        yield key, value, historical, gap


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
    # The two later administrations are folded into their opening states.
    expected = {c["id"] for c in json.loads(SCENARIO.read_text())["countries"]} - {"SDS", "MNE"}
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
            if len(panel) != len(first) or {r["id"] for r in panel} != set(first):
                raise ValueError(f"{year} changed coverage of the opening panel")
            for r in panel:
                code = r["id"]
                prior = previous.get(code)
                for k, v in r.items():
                    if isinstance(v, float) and not math.isfinite(v):
                        raise ValueError((year, code, k, v))
                if (r["population"] < 0 or r["realRatio"] < 0 or r["annualQuote"] <= 0 or
                        (r.get("closingReservesUsd") or 0) < -1e-6 or not 0 <= r["employment"] <= 1.000001):
                    raise ValueError((year, code, "invalid state"))
                if prior:
                    for key in ("population", "realRatio"):
                        if prior[key] and not .5 < r[key] / prior[key] < 2:
                            warnings.append([year, code, key, prior[key], r[key]])
                for key, value, historical, gap in compare(r, prior, first[code], refs.get((code, year), {}),
                                                           refs.get((code, 2000), {}), year):
                    out.writerow([code, year, key, value, historical, gap, "pp" if key in POINTS else "%"])
                    if gap is not None:
                        gaps[year, key].append(gap)
                        if year == 2004:
                            country_errors[code, key] = abs(gap)
                previous[code] = r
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
    if baseline:
        if report["eventSeed"] != 2000 or report["calibration"] != "historical":
            raise ValueError("Baseline requires historical mode and seed 2000")
        check_countries(baseline.with_name("world-country-errors-2004.csv"), country_errors)
        with baseline.open() as file:
            for r in csv.DictReader(file):
                year, key = int(r["year"]), r["metric"]
                n, error = summary[year, key]
                threshold = float(r["median_absolute_error"]) * 1.1 + (.25 if key in POINTS else .5)
                if n < int(r["count"]) or error > threshold:
                    raise ValueError(f"{year} {key} fell below coverage or exceeded tolerance ({n}, {error}, {threshold})")


def check_countries(path, errors):
    # A single broken country can go undetected by the worldwide median.
    limits = dict(population=3, growth=8, inflation=6, unemployment=4, generation=30,
                  imports=40, exports=40, reserves=100, quote=50)
    with path.open() as file:
        for r in csv.DictReader(file):
            code, key = r["id"], r["metric"]
            limit = float(r["absolute_error_2004"]) * 1.35 + limits[key]
            if (code, key) not in errors or errors[code, key] > limit:
                raise ValueError(f"{code} {key} missing or above tolerance in 2004 ({errors.get((code, key))}, {limit})")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--report", type=Path)
    source.add_argument("--years", type=int, choices=[5, 26, 50, 100], default=5)
    parser.add_argument("--seed", type=int, default=2000)
    parser.add_argument("--mode", choices=["historical", "free"], default="historical")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--baseline", type=Path)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    validate(run(args), args.out, args.baseline)


if __name__ == "__main__":
    main()
