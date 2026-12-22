"""Paired, multi-objective measurements for the World 2000 calibration CLI."""
import csv
import math
import runpy
from collections import defaultdict
from pathlib import Path
from statistics import mean, median, quantiles

import world_domains
from world_domains import SCALES, observations

ensemble = runpy.run_path(str(Path(__file__).with_name("world-ensemble.py")))
audit = ensemble["audit"]
ROOT = audit["ROOT"]
write = ensemble["write"]


def rows(path):
    with path.open() as file:
        yield from csv.DictReader(file)


def losses(values):
    absolute = [abs(v) for v in values]
    tail = quantiles(absolute, n=10, method="inclusive")[8] if len(values) > 1 else absolute[0]
    return .65 * median(absolute) + .25 * tail + .10 * abs(median(values))


def scores(panel, start, end):
    grouped = defaultdict(list)
    for (seed, year, code, metric, unit, reference), gap in panel.items():
        if start <= year <= end and gap is not None:
            grouped[seed, year, metric].append(gap)
    by_metric = defaultdict(list)
    for (_, _, metric), values in sorted(grouped.items()):
        by_metric[metric].append(losses(values) / SCALES[metric])
    if not by_metric:
        raise ValueError("No reference observations within scoring interval")
    return {metric: mean(values) for metric, values in sorted(by_metric.items())}


def paired(before, after):
    if before.keys() != after.keys() or any((v is None) != (after[k] is None) for k, v in before.items()):
        raise ValueError("Seed, reference, unit or coverage mismatch")


def measure(folder, seeds):
    panel = {}
    for seed in seeds:
        for r in observations(folder / str(seed)):
            if r["metric"] in world_domains.DOMAIN and r["metric"] not in SCALES:
                continue
            key = seed, int(r["year"]), r["id"], r["metric"], r["unit"], r["reference"]
            if key in panel or r["metric"] not in SCALES:
                raise ValueError(f"Unknown or duplicate observation {key}")
            gap = None if not r["error"] else float(r["error"])
            if gap is not None and not math.isfinite(gap):
                raise ValueError(f"Nonfinite observation {key}")
            panel[key] = gap
    return panel


def limits(panel):
    """Apply the repository's original year and country thresholds on seed 2000."""
    groups = defaultdict(list)
    countries = {}
    years = set()
    for (seed, year, code, metric, unit, ref), gap in panel.items():
        if seed != 2000:
            continue
        years.add(year)
        if gap is not None:
            groups[year, metric].append(abs(gap))
            if year == 2004:
                countries[code, metric] = abs(gap)
    problems = []
    folder = ROOT / "docs/calibration"
    if 2004 in years:
        try:
            audit["check_countries"](folder / "world-country-errors-2004.csv", countries)
        except ValueError as exc:
            problems.append(str(exc))
    for r in rows(folder / "world-results-2025.csv"):
        key = int(r["year"]), r["metric"]
        if key[0] not in years:
            continue
        values = groups[key]
        threshold = float(r["median_absolute_error"]) * 1.1 + (.25 if key[1] in audit["POINTS"] else .5)
        if len(values) < int(r["count"]) or median(values) > threshold:
            problems.append(f"{key[0]} {key[1]}")
    if any(metric not in world_domains.BASE for _, metric in groups):
        for r in rows(folder / "world-domains-baseline.csv"):
            year, metric = int(r["year"]), r["metric"]
            if year not in years or metric not in SCALES or not r["medianAbsolute"]:
                continue
            values = groups[year, metric]
            if len(values) < int(r["compared"]):
                problems.append(f"{year} {metric} coverage")
                continue
            tail = quantiles(values, n=10, method="inclusive")[8] if len(values) > 1 else values[0]
            if (median(values) > world_domains.error_limit(metric, r["medianAbsolute"]) or
                    tail > world_domains.error_limit(metric, r["p90Absolute"])):
                problems.append(f"{year} {metric} distribution")
    return problems


def guard(reference, candidate, tolerance):
    if reference.keys() != candidate.keys():
        raise ValueError("Metric coverage changed")
    return [k for k, v in reference.items() if candidate[k] > v + tolerance * max(v, .1)]


# Measured context only. For example, military losses can accompany a fall
# in output without explaining every part of it.
CONTEXT = {
    "population": ("births", "deaths", "netMigration", "serviceDeaths", "civilianDeaths", "refugeesAbroad"),
    "labour": ("annualEmployment", "employment", "farmWorkers", "skilledBalance", "incomingCommuters"),
    "households": ("annualRealHouseholdIncome", "annualRealConsumption", "foodGap", "foodUnaffordable"),
    "money": ("annualQuote", "annualInflation", "liquidityStress", "paymentArrears", "debtRatio"),
    "trade": ("annualImportsUsd", "annualExportsUsd", "closingReservesUsd", "disruption"),
    "energy": ("annualGenerationTwh", "energyCoverage", "yearEndGridShortfall"),
    "security": ("activePersonnel", "mobilizedPersonnel", "serviceDeaths", "civilianDeaths", "trauma"),
    "politics": ("support", "stability", "regime", "paymentArrears"),
}


def context(country, previous):
    evidence = {}
    for fields in CONTEXT.values():
        for key in fields:
            value = country.get(key)
            evidence[key] = value
            prior = previous.get(key)
            if isinstance(value, (float, int)) and isinstance(prior, (float, int)):
                evidence["change_" + key] = value - prior
    return evidence


def diagnostics(reports, out):
    """Keep ledger identities separate from associated events or symptoms."""
    detail = []
    totals = defaultdict(float)
    for report in reports:
        previous = {}
        for year, sample in sorted(ensemble["annual"](report).items()):
            for code in sample.get("withoutTerritory", []):
                previous.pop(code, None)
            for country in sample["focus"]:
                d = country.get("drivers")
                if not d:
                    continue
                gaps = ("financeGap", "currencyGap", "supplyGap", "accessGap")
                components = ("current", "fdi", "official", "tradeCredit", "otherPortfolio")
                for target, terms in (("orders", gaps + ("delivered",)), ("reserveFlow", components),
                                      ("monthlyOutputSum", ("monthlyEmploymentSum", "monthlyProductivitySum"))):
                    scale = max(1, sum(abs(d[k]) for k in terms))
                    if abs(d[target] - sum(d[k] for k in terms)) > 1e-7 * scale:
                        raise ValueError(f"Driver imbalance in {country['id']} {year} {target}")
                if any(d[k] < -1e-7 * max(1, d["orders"]) for k in gaps):
                    raise ValueError("Negative stage loss")
                for k in gaps:
                    totals[k] += d[k]
                largest = max(gaps, key=d.get)
                detail.append(dict(seed=report["eventSeed"], year=year, id=country["id"], peers=country["peers"],
                                   largestGap=largest if d[largest] > 1e-8 else "",
                                   **{k: v for k, v in d.items() if k != "mix"},
                                   **(d.get("mix") or {}), **context(country, previous.get(country["id"], {}))))
                previous[country["id"]] = country
    if detail:
        fields = list(dict.fromkeys(k for r in detail for k in r))
        with (out / "drivers.csv").open("w", newline="") as file:
            writer = csv.DictWriter(file, fields, lineterminator="\n")
            writer.writeheader()
            writer.writerows(detail)
    return totals


def report(before, after, out, start, split, end, tolerance):
    ensemble["compare_runs"](before, after, out)
    seeds = sorted(r["eventSeed"] for r in after)
    old, new = measure(out / "before", seeds), measure(out, seeds)
    paired(old, new)
    failures = limits(new)
    changes, overview = [], []
    for period, low, high in (("training", start, split), ("holdout", split + 1, end)):
        a, b = scores(old, low, high), scores(new, low, high)
        problems = guard(a, b, tolerance)
        failures.extend(f"{period} {k}" for k in problems)
        changes.extend((period, k, a[k], b[k], b[k] - a[k], k in problems) for k in a)
        overview.append((low, high, mean(a.values()), mean(b.values())))
    write(out, "objectives", "period metric before after delta regression", changes)
    priority = []
    stable = defaultdict(list)
    for k, gap in new.items():
        if gap is None or k[1] < start:
            continue
        delta = abs(gap) - abs(old[k])
        priority.append((*k[:5], old[k], gap, delta, delta / SCALES[k[3]]))
        stable[k[2], k[3], k[4], k[0]].append(gap)
    persistent = []
    for code, metric, unit in sorted({k[:3] for k in stable}):
        observations = [stable[code, metric, unit, seed] for seed in seeds]
        if min(map(len, observations)) < 3:
            continue
        typical = [median(series) for series in observations]
        if min(typical) >= SCALES[metric] or max(typical) <= -SCALES[metric]:
            persistent.append((code, metric, unit, min(map(len, observations)), median(typical),
                               min(map(abs, typical)) / SCALES[metric]))
    write(out, "country-bias", "id metric unit minYears medianSigned severity",
          sorted(persistent, key=lambda r: -r[-1]))
    write(out, "countries-ranked", "seed year id metric unit before after delta severity",
          sorted(priority, key=lambda r: -r[-1]))
    totals = diagnostics(after, out)
    biases = sorted(rows(out / "persistent-bias.csv"), key=lambda r: -int(r["years"]))
    lines = ["# Kontrola simulace World 2000", "",
             "Běhy s počátečními hodnotami " + ", ".join(map(str, seeds)) + ". Menší skóre znamená menší chybu.", "",
             "| Období | Výchozí skóre | Nové skóre |", "| --- | ---: | ---: |"]
    for low, high, baseline, result in overview:
        period = str(low) if low == high else f"{low}–{high}"
        lines.append(f"| {period} | {baseline:.6f} | {result:.6f} |")
    lines += ["", "## Regrese", "", *(("- " + k for k in failures) if failures else ["Bez překročení limitů."]),
              "", "## Opakované odchylky skupin", ""]
    for r in biases[:12]:
        lines.append(f"- {r['peers']} · {r['metric']} · {float(r['medianSigned']):+.2f} {r['unit']} za {r['years']} let")
    if not biases:
        lines.append("Žádná odchylka nesplnila podmínky pro opakované vychýlení.")
    if persistent:
        lines += ["", "## Dlouhodobé odchylky stejného směru ve všech bězích", ""]
        for code, metric, unit, years, value, _ in sorted(persistent, key=lambda r: -r[-1])[:10]:
            lines.append(f"- {code} · {metric} · {value:+.2f} {unit} · alespoň {years} let s dostupnými údaji")
    if totals:
        lines += ["", "## Neuskutečněné objednávky mimo samostatně účtované trhy", "",
                  "Součet za všechny roky a běhy podle fáze v milionech USD. Příčinu rozdílu proti historii je třeba ověřit experimentem.", ""]
        total = sum(totals.values())
        labels = dict(financeGap="Financování", currencyGap="Devizové omezení",
                      supplyGap="Párování s dodavateli", accessGap="Obchodní omezení a vypořádání")
        lines += [f"- {labels[k]} · {v:,.1f} ({v / total:.1%})" if total > 0 else f"- {labels[k]} · 0" for k, v in sorted(totals.items(), key=lambda pair: -pair[1])]
    lines += ["", "## Největší zhoršení vůči výchozí variantě", ""]
    for seed, year, code, metric, unit, a, b, _, severity in sorted(priority, key=lambda r: -r[-1])[:10]:
        if severity > 0:
            lines.append(f"- {code} · {year} · {metric} · {a:+.2f} → {b:+.2f} {unit} · běh {seed}")
    lines.append("")
    (out / "report.md").write_text("\n".join(lines))
    return failures, overview


def main():
    """Export the accounting decomposition from already validated CI runs."""
    import argparse
    parser = argparse.ArgumentParser(description=main.__doc__)
    parser.add_argument("--reports", type=Path, nargs="+", required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    reports = [ensemble['audit']['run'](argparse.Namespace(report=p)) for p in args.reports]
    if len(reports) > 1:
        ensemble["check"](reports)
    for r in reports:
        if not r["passed"] or r["id"] != "world-2000" or not ensemble["annual"](r):
            raise ValueError("Expected validated World 2000 audits")
        if any("drivers" not in c for s in ensemble["annual"](r).values() for c in s["focus"]):
            raise ValueError("Missing accounting diagnostics")
    args.out.mkdir(parents=True, exist_ok=True)
    diagnostics(reports, args.out)


if __name__ == "__main__":
    main()
