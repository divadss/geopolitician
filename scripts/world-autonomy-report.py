"""Validate independent free-world runs and retain compact, reviewable results."""
import argparse
import csv
from pathlib import Path
from collections import Counter, defaultdict
from statistics import median
from tempfile import TemporaryDirectory

from world_metrics import audit, diagnostics, ensemble
from world_conflicts import write_conflicts


def rows(path):
    with path.open() as stream:
        yield from csv.DictReader(stream)


def write(path, fields, records):
    with path.open("w", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(fields.split())
        writer.writerows(records)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--reports", type=Path, nargs="+", required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(exist_ok=True, parents=True)
    reports = [audit["run"](argparse.Namespace(report=p)) for p in args.reports]
    if len(reports) > 1:
        ensemble["check"](reports)
    write_conflicts(reports, ensemble["annual"], args.out, write)
    stress, errors, quality, coverage = [], [], [], []
    rates, warnings, events, flags = [], [], [], []
    indicators = "countries movements contested proxy ultimatums accessions contracts restructuring"
    strategy = []
    closing = defaultdict(list)
    for report in sorted(reports, key=lambda r: r["eventSeed"]):
        if report["calibration"] != "free":
            raise ValueError("Reference experiments must be evaluated separately")
        seed = report["eventSeed"]
        annual = ensemble["annual"](report)
        rates.extend([seed, max(annual), *event] for event in ensemble["frequencies"](annual[max(annual)]))
        with TemporaryDirectory(dir=args.out) as temp:
            path = Path(temp)
            audit["validate"](report, path)
            diagnostics([report], path)
            warnings.extend([seed, *row.values()] for row in rows(path / "warnings.csv"))
            events.extend([seed, *row.values()] for row in rows(path / "rare-events.csv")
                          if int(row["through"]) == max(annual))
            flags.extend([seed, metric, reason, count] for (metric, reason), count in sorted(Counter(
                (row["metric"], row["reason"]) for row in rows(path / "domain-warnings.csv")).items()))
            for row in rows(path / "stress.csv"):
                year = int(row["year"])
                sample = annual[year]
                if "strategy" in sample:
                    values = [sample["strategy"].get(k) for k in indicators.split()]
                    if any(x is None or x < 0 for x in values) or values[2] > values[1]:
                        raise ValueError(f"Inconsistent strategy indicators at {year} in seed {seed}")
                    strategy.append([seed, year, *values, sample["crises"], sample["episodes"] - sample["domestic"],
                                     sample["domestic"]])
                stress.append([seed, year, row["panelSize"], row["population"], row["births"],
                               row["ordinaryDeaths"], row["conflictDeaths"],
                               round(float(row["annualUnmetFoodShare"]) * 100, 4),
                               round(float(row["medianDebtRatio"]) * 100, 4), sample["episodes"],
                               sample["currencyCrises"], sample["defaultEpisodes"],
                               "|".join(sample.get("withoutTerritory", []))])
            for row in rows(path / "summary.csv"):
                if int(row["year"]) in (2004, 2014, max(annual)):
                    errors.append([seed, *row.values()])
            for row in rows(path / "countries.csv"):
                if int(row["year"]) == max(annual) and row["error"]:
                    key = (row["id"], row["year"], row["metric"], row["unit"])
                    closing[key].append(float(row["error"]))
            for row in rows(path / "country-quality.csv"):
                quality.append([seed, *row.values()])
            values = list(rows(path / "coverage.csv"))
            for metric in sorted({v["metric"] for v in values}):
                subset = [v for v in values if v["metric"] == metric]
                counts = [sum(int(v[k]) for v in subset) for k in ("panel", "model", "reference", "compared")]
                deviations = [float(v["medianAbsolute"]) for v in subset if v["medianAbsolute"]]
                coverage.append([seed, metric, *counts, round(median(deviations), 5) if deviations else ""])
    write(args.out / "closing.csv", "id year metric unit seeds minSigned medianSigned maxSigned",
          ([*key, len(values), round(min(values), 5), round(median(values), 5), round(max(values), 5)]
           for key, values in sorted(closing.items())))
    write(args.out / "events.csv",
          "seed through event annual cumulative countryYears per100 low95 high95 observed smallSample", events)
    write(args.out / "flags.csv", "seed metric reason countryYears", flags)
    write(args.out / "frequency.csv", "seed through event episodes countryYears per100 low high review", rates)
    write(args.out / "warnings.csv", "seed year id metric previous current", warnings)
    write(args.out / "annual.csv",
          "seed year countries population births ordinaryDeaths conflictDeaths unmetFoodPct medianDebtPct "
          "cumulativeEpisodes cumulativeCurrencyCrises cumulativeDefaults withoutTerritory", stress)
    if strategy:
        if len(strategy) != len(stress):
            raise ValueError("Incomplete strategy series")
        write(args.out / "strategy.csv", f"seed year {indicators} crises interstate domestic", strategy)
    write(args.out / "errors.csv",
          "seed year metric count median_absolute_error median_signed_error unit", errors)
    write(args.out / "countries.csv",
          "seed id available compared metrics medianScaled worstScaled metric year", quality)
    write(args.out / "coverage.csv",
          "seed metric countryYears simulated reference compared medianOfAnnualMedianAbsoluteErrors", coverage)


if __name__ == "__main__":
    main()
