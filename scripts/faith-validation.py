"""Compare full-world runs to held-out WRP observations. No benchmark enters the engine."""
import csv
from math import isfinite
from pathlib import Path
from statistics import mean, median
import sys


def report(targets, path):
    with path.open(encoding="utf-8") as source:
        rows = list(csv.DictReader(source))
    if len({r["seed"] for r in rows}) != 1:
        raise ValueError(f"{path}: expected exactly one run")
    samples = {}
    for r in rows:
        period = samples.setdefault(int(r["month"]), {})
        value = float(r["none"])
        if r["id"] in period or not 0 <= value <= 1:
            raise ValueError(f"{path}: duplicate or invalid sample {r['id']} at month {r['month']}")
        if not isfinite(float(r["grants"])) or float(r["grants"]) < 0:
            raise ValueError(f"{path}: invalid grant {r['id']} at month {r['month']}")
        period[r["id"]] = value
    opening = samples.get(0, {})
    if len(opening) != 198:
        raise ValueError(f"{path}: missing countries")
    months = max(samples)
    if set(samples) != set(range(months + 1)) or any(not opening.keys() <= s.keys() for s in samples.values()):
        raise ValueError(f"{path}: incomplete time series")
    print(path, rows[0]["seed"], months)
    for year in (2005, 2010):
        month = (year - 2000) * 12
        if month > months:
            continue
        observed = {i: x for (i, y), x in targets.items() if y == year}
        if len(observed) != 191 or not all(0 <= x <= 1 for x in observed.values()):
            raise ValueError(f"{year}: expected 191 valid benchmark countries")
        run = samples[month]
        errors = {i: 100 * (run[i] - x) for i, x in observed.items()}
        reference = mean(100 * abs(opening[i] - x) for i, x in observed.items())
        print(f"{year} n={len(errors)} static MAE={reference:.4f} pp "
              f"model MAE={mean(map(abs, errors.values())):.4f} pp "
              f"median absolute error={median(map(abs, errors.values())):.4f} pp "
              f"bias={mean(errors.values()):+.4f} pp")
        for country in sorted(errors, key=lambda i: abs(errors[i]), reverse=True)[:5]:
            print(f"  {country} {errors[country]:+.3f} pp")
    for field in ("practice", "freedom", "tolerance", "tension", "exclusion", "schools", "services"):
        values = [float(r[field]) for r in rows]
        if not all(0 <= x <= 100 for x in values):
            raise ValueError(f"{path}: invalid {field}")
        print(f"{field} range {min(values):.2f}–{max(values):.2f}")
    for field in ("refugees", "protest", "rights", "sites", "aid", "mediation"):
        print(field, sum(int(r[field]) for r in rows))


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit("Usage: faith-validation.py observations.csv run1.csv [run2.csv ...]")
    with Path(sys.argv[1]).open(encoding="utf-8") as source:
        benchmarks = {(i, int(year)): float(x) for i, year, x in csv.reader(source)}
    for file in sys.argv[2:]:
        report(benchmarks, Path(file))
