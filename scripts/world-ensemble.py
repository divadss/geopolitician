"""Reproducible multi-seed diagnostics for the World 2000 calibration panel."""
import argparse
import csv
import json
import runpy
from collections import defaultdict
from pathlib import Path
from statistics import median

from world_domains import BASE, DOMAIN, PROXY, SCALES, observations

audit = runpy.run_path(str(Path(__file__).with_name("world-validation.py")))

# Review bands per 100 country-years, not fitted targets.
BANDS = {"interstate": (.1, 1.5), "domestic": (.1, 2.5), "defaultEpisodes": (.1, 3),
         "currencyCrises": (.2, 6), "creditSqueezes": (.2, 8), "militaryTakeovers": (.05, 1.5)}
# Changes in percent, or percentage points for levels below.
RATIOS = {"realRatio": 15, "statisticalPopulation": 5, "annualQuote": 35,
          "annualImportsUsd": 50, "annualExportsUsd": 50, "closingReservesUsd": 75,
          "annualGenerationTwh": 30}
LEVELS = {"annualInflation": 12, "employment": 6, "debtRatio": 20}
CONTEXT = ("births", "deaths", "netMigration", "annualImportsUsd", "annualExportsUsd",
           "liquidityStress", "paymentArrears", "yearEndGridShortfall", "foodGap", "serviceDeaths")


def annual(report):
    return {int(s["date"][:4]) - 1: s for s in report["samples"] if s["date"].endswith("-01-01")}


def check(reports):
    if len(reports) < 2 or len({r["eventSeed"] for r in reports}) != len(reports):
        raise ValueError("Provide at least two distinct seeds")
    if len({(r["calibration"], r["months"], r["date"]) for r in reports}) != 1:
        raise ValueError("Mixed horizons or calibration modes")
    groups = None
    for report in reports:
        if not annual(report):
            raise ValueError("No complete year")
        for sample in annual(report).values():
            panel = {r["id"]: r["peers"] for r in sample["focus"]}
            absent = set(sample.get("withoutTerritory", []))
            if groups is not None and absent:
                if absent & panel.keys() or not absent <= groups.keys():
                    raise ValueError("Invalid territory change")
                panel.update((code, groups[code]) for code in absent)
            if not panel or len(panel) != len(sample["focus"]) + len(absent) or (groups is not None and groups != panel):
                raise ValueError("Opening countries or peer groups differ")
            groups = panel
    return groups


def changes(row, old):
    for key, threshold in (RATIOS | LEVELS).items():
        a, b = old.get(key), row.get(key)
        if a is None or b is None or (key == "annualQuote" and row.get("currency") != old.get("currency")):
            continue
        if key in RATIOS and a <= 0:
            continue
        delta = 100 * (b / a - 1 if key in RATIOS else b - a)
        if abs(delta) >= threshold:
            severity = abs(delta) / threshold
            if key == "closingReservesUsd":
                # Keep the actual change, but a recovery from near-zero should
                # not dominate the triage queue when it funds only days of imports.
                month = (old.get("annualImportsUsd") or 0) / 12
                severity *= a / max(a, month)
            yield key, a, b, delta, "%" if key in RATIOS else "pp", severity


def evidence(key, row, old):
    """Flag co-movements to investigate. They are not causal estimates."""
    clues = []
    if key == "statisticalPopulation":
        for name in ("births", "deaths", "netMigration"):
            if row.get(name) is not None:
                clues.append(f"{name}={row[name]}")
    for name in ("liquidityStress", "foodGap", "yearEndGridShortfall", "employment", "annualInflation"):
        a, b = old.get(name), row.get(name)
        if key != name and a is not None and b is not None and abs(b - a) >= .02:
            clues.append(f"{name} {100 * (b - a):+.1f} pp")
    for name in ("annualImportsUsd", "annualExportsUsd", "annualGenerationTwh", "realRatio"):
        a, b = old.get(name), row.get(name)
        if key != name and a and b is not None and abs(b / a - 1) >= .1:
            clues.append(f"{name} {100 * (b / a - 1):+.1f}%")
    if (row.get("paymentArrears") or 0) > 0:
        clues.append("payment arrears")
    if (row.get("serviceDeaths") or 0) > (old.get("serviceDeaths") or 0):
        clues.append("military losses")
    return " / ".join(clues) or "unresolved"


def frequencies(sample):
    years = sample["countryMonths"] / 12
    if years <= 0:
        raise ValueError("Missing exposure")
    for key, (low, high) in BANDS.items():
        count = sample["episodes"] - sample["domestic"] if key == "interstate" else sample[key]
        if count < 0:
            raise ValueError(key)
        rate = count * 100 / years
        status = "small sample" if years < 500 else "low" if rate < low else "high" if rate > high else "within"
        yield key, count, years, rate, low, high, status


def spread(values):
    return [min(values), median(values), max(values)]


def review_bias(errors, seeds):
    # A peer median must be large in the same direction in every seed.
    # Require several years and at least five reference countries per year.
    flags = defaultdict(list)
    for (year, group, metric, unit), values in errors.items():
        if metric in PROXY:
            continue
        limit = (5 if unit == "pp" else 20) if metric in BASE else SCALES.get(metric, 20)
        if len(values) != seeds or min(n for n, _, _ in values) < 5:
            continue
        signs = [s for _, _, s in values]
        if min(signs) > limit or max(signs) < -limit:
            direction = "high" if min(signs) > 0 else "low"
            flags[group, metric, direction, unit].append((year, median(signs)))
    for key, years in sorted(flags.items()):
        if len(years) >= 3:
            yield [*key, len(years), median(v for _, v in years), " ".join(sorted(y for y, _ in years))]


def write(folder, name, columns, rows):
    with (folder / (name + ".csv")).open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(columns.split())
        writer.writerows(rows)


def paired_errors(before, after):
    """Compare the same countries, reference years and units, including gaps."""
    def panel(rows):
        data = {}
        for row in rows:
            if row["metric"] in DOMAIN and row["metric"] not in SCALES and row["metric"] not in PROXY:
                continue
            key = row["year"], row["metric"], row["unit"], row["id"]
            if key in data:
                raise ValueError(f"Duplicate observation: {key}")
            data[key] = row["reference"], None if not row["error"] else abs(float(row["error"]))
        return data

    left, right = panel(before), panel(after)
    if left.keys() != right.keys():
        raise ValueError("Country, metric, year or unit changed")
    groups = defaultdict(list)
    for key, (reference, a) in left.items():
        other, b = right[key]
        if reference != other or (a is None) != (b is None):
            raise ValueError(f"Reference or coverage changed: {key}")
        if a is not None:
            groups[key[:3]].append((a, b))
    for key, pairs in sorted(groups.items()):
        old, new = map(median, zip(*pairs))
        yield [*key, len(pairs), old, new, new - old, sum(b < a for a, b in pairs), sum(b > a for a, b in pairs)]


def compare_runs(before, after, out):
    if check(before) != check(after):
        raise ValueError("Different countries or peer groups")
    def runs(reports):
        return {(r["eventSeed"], r["calibration"], r["months"], r["date"]) for r in reports}

    if runs(before) != runs(after):
        raise ValueError("Different seeds, calibration modes or horizons")
    summarize(before, out / "before")
    summarize(after, out)
    changes = []
    for seed, *_ in sorted(runs(after)):
        a, b = (observations(base / str(seed)) for base in (out / "before", out))
        changes.extend([seed, *row] for row in paired_errors(a, b))
    write(out, "paired-errors", "seed year metric unit count before after change improved worsened", changes)


def summarize(reports, out):
    peers = check(reports)
    extremes, rates, groups = [], [], []
    errors, distributions = defaultdict(list), defaultdict(list)
    for report in sorted(reports, key=lambda x: x["eventSeed"]):
        seed = report["eventSeed"]
        folder = out / str(seed)
        folder.mkdir(parents=True, exist_ok=True)
        audit["validate"](report, folder)
        previous = {}
        for year, sample in sorted(annual(report).items()):
            for row in sample["focus"]:
                code = row["id"]
                if code in previous:
                    for move in changes(row, previous[code]):
                        clues = evidence(move[0], row, previous[code])
                        extremes.append([seed, year, code, peers[code], *move, clues, *(row.get(k) for k in CONTEXT)])
                previous[code] = row
            for code in sample.get("withoutTerritory", []):
                previous.pop(code, None)
            for event in frequencies(sample):
                rates.append([seed, year, *event])
                distributions[year, event[0]].append(event[3])
        # Each seed gets equal weight. Missing references are never imputed as zero.
        by_group = defaultdict(list)
        for row in observations(folder):
            if not row["error"] or row["id"] == "WLD":
                continue
            by_group[row["year"], peers[row["id"]], row["metric"], row["unit"]].append(float(row["error"]))
        for key, gaps in sorted(by_group.items()):
            error = median(map(abs, gaps))
            groups.append([seed, *key, len(gaps), median(gaps), error])
            errors[key].append((len(gaps), error, median(gaps)))
    write(out, "extremes", "seed year id peers metric previous current change unit severity context " + " ".join(CONTEXT),
          sorted(extremes, key=lambda r: -r[9]))
    write(out, "frequency", "seed through event episodes countryYears per100 low high review", rates)
    write(out, "frequency-range", "through event seeds min median max low high",
          ([year, event, len(v), *spread(v), *BANDS[event]] for (year, event), v in sorted(distributions.items())))
    write(out, "peer-errors", "seed year peers metric unit coverage signed medianAbsolute", groups)
    write(out, "peer-range", "year peers metric unit seeds minCoverage min median max signed",
          ([*key, len(v), min(n for n, _, _ in v), *spread([e for _, e, _ in v]), median(s for _, _, s in v)]
           for key, v in sorted(errors.items())))
    write(out, "persistent-bias", "peers metric direction unit years medianSigned affectedYears",
          review_bias(errors, len(reports)))
    print(f"{len(reports)} seeds, {len(peers)} countries, {len(extremes)} movements flagged")
    for event in BANDS:
        values = distributions[max(annual(reports[0])), event]
        print(f"{event}: {median(values):.3f} [{min(values):.3f}, {max(values):.3f}] per 100 country-years")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--reports", type=Path, nargs="+")
    parser.add_argument("--before", type=Path, nargs="+", help="Earlier audit JSONs for the same seeds and horizon")
    source.add_argument("--seeds", type=int, nargs="+", default=[2000, 42, 2026])
    parser.add_argument("--years", type=int, choices=[5, 26, 50, 100], default=5)
    parser.add_argument("--mode", choices=["historical", "free"], default="historical")
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    if args.reports:
        reports = [audit['run'](argparse.Namespace(report=p)) for p in args.reports]
    else:
        if len(args.seeds) != len(set(args.seeds)) or len(args.seeds) < 2:
            parser.error("Provide at least two distinct seeds")
        reports = []
        for seed in args.seeds:
            folder = args.out / str(seed)
            folder.mkdir(exist_ok=True)
            reports.append(audit["run"](argparse.Namespace(years=args.years, seed=seed, mode=args.mode,
                                                           out=folder, report=None)))
    if args.before:
        compare_runs([audit['run'](argparse.Namespace(report=p)) for p in args.before], reports, args.out)
    else:
        summarize(reports, args.out)


if __name__ == "__main__":
    main()
