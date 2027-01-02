"""Diagnostics for full daily World 2000 runs. Only reads references after simulation."""
import csv
import gzip
import json
from collections import defaultdict
from datetime import date
from math import isclose, isfinite
from pathlib import Path
from statistics import median, quantiles, correlation, pstdev
from argparse import ArgumentParser

import world_metrics

CASES = ("ARG", "ZWE", "JPN", "GRC", "USA", "CHN", "VEN", "NGA", "DEU", "world")
TARGET = dict(wells="ExportsUsd", property="housing", roll="DistressMonths", ARG="access", GRC="access", ZWE="price", JPN="Real", USA="fStress",
              CHN="housing", VEN="ExportsUsd", NGA="liquid", DEU="ImportsUsd", world="wars", tax="IncomeTaxRate")


def load(path, case, seed, months):
    data = {}
    with gzip.open(path / f"{seed}-{case}.gz", "rt") as file:
        for i, line in enumerate(file, 1):
            o = json.loads(line)
            if (o["seed"], o["mode"], o["month"], o["Date"]) != (seed, case, i, date(2000+i//12, 1+i%12, 1).isoformat()):
                raise ValueError(f"{path}: chronology {i}")
            if (not all(isfinite(o[k]) for k in ("imports", "exports", "output")) or o["output"] <= 0
                    or min(o["imports"], o["exports"]) < 0
                    or not isclose(o["imports"], o["exports"], rel_tol=1e-7, abs_tol=1e-7)):
                raise ValueError(f"{case}: world clearing {i}")
            entries = o.pop("rows")
            rows = {r["Id"]: r for r in entries}
            if len(rows) != len(entries):
                raise ValueError(f"{case}: duplicated territory {i}")
            if len(rows) == 0 and i <= 12:
                raise ValueError(f"{case}: no countries {i}")
            if (len(rows) < 198 and i == 12) or (not rows and i % 12 == 0):
                raise ValueError(f"{case}: missing annual data {i}")
            for row in rows.values():
                if row["Months"] not in range(1, (i - 1) % 12 + 2) or not all(isfinite(x) for x in row.values() if isinstance(x, (int, float))):
                    raise ValueError(f"{case}: invalid observation {row}")
            data[i] = o, rows
    if len(data) != months:
        raise ValueError(f"{seed} {case}: {len(data)} of {months} months")
    return data


def diagnostics(data, seed, refs):
    previous, base, lengths, last = {}, {}, defaultdict(int), {}
    dispersion = {}
    for month in range(12, len(data)+1, 12):
        year = 1999 + month//12
        cells = defaultdict(list)
        current = {}
        for code, r in data[month][1].items():
            if r["Months"] != 12 or r["Population"] <= 0:
                continue
            pc = r["Output"] * 12e6 / r["Population"]
            initial = base.setdefault(code, pc)
            old = previous.get(code)
            current[code] = r
            if not old or old["Output"] <= 0 or old["Prices"] <= 0:
                lengths[code] = 0
                last[code] = [r[k] > 0 for k in ("Bank", "Fx", "Default")]
                continue
            g = 100 * (r["Output"]/old["Output"] - 1)
            p = 100 * (r["Prices"]/old["Prices"] - 1)
            lengths[code] = lengths[code]+1 if g < 0 else 0
            ref, prior = refs.get((code, year), {}), refs.get((code, year-1), {})
            growth = 100*(ref["real"]/prior["real"]-1) if ref.get("real") and prior.get("real") else None
            bucket = "low" if initial < 1000 else "middle" if initial < 10000 else "high"
            events = [r[k] > 0 for k in ("Bank", "Fx", "Default")]
            crisis = any(events) or p >= 20 or g < -5
            onset = [int(e and not before) for e, before in zip(events, last.get(code, [False]*3))]
            last[code] = events
            # Compare reserve adequacy on matched imports. A low nominal stock
            # can reflect a much smaller volume of trade or a shorter buffer.
            cover = None
            if ref.get("imports") and ref.get("reserves") and r.get("Purchases", 0) > 0:
                cover = 12 * (r["ReservesUsd"] / r["Purchases"] - ref["reserves"] / ref["imports"])
            for key in ["all", bucket] + (["crisis"] if crisis else []):
                cells[key].append((g, p, r["DebtRatio"]*100, lengths[code], *onset, pc,
                    None if growth is None else abs(g-growth),
                    None if ref.get("inflation") is None else abs(p-ref["inflation"]),
                    None if not ref.get("reserves") else 100*abs(r["ReservesUsd"]/ref["reserves"]-1),
                    None if ref.get("debt") is None else abs(r["DebtRatio"]*100-ref["debt"]),
                    None if not ref.get("imports") else 100*abs(r["Purchases"]/ref["imports"]-1),
                    None if not ref.get("exports") else 100*abs(r["Sales"]/ref["exports"]-1), cover))
        # A returning country needs a new full base year. Never compare across a gap.
        previous = current
        for key, rows in cells.items():
            cols = list(zip(*rows))
            g, p, debt, span, bank, fx, default, pc = cols[:8]
            phase = "fit" if year <= 2012 else "validation" if year <= 2025 else "stress"
            yieldrow = [seed, phase, year, key, len(g), median(g), median(p), median(debt),
                        sum(n > 0 for n in span), max(span), sum(bank), sum(fx), sum(default),
                        correlation(g,p) if pstdev(g)*pstdev(p) else None,
                        correlation(g,debt) if pstdev(g)*pstdev(debt) else None, pstdev(g), pstdev(p),
                        pstdev(pc)/median(pc) if median(pc) else None]
            # Compare the central 80% of starting income cohorts. A single
            # offshore centre cannot mask collapse of the rest of the distribution.
            spread = quantiles(pc, n=10, method="inclusive") if len(pc) >= 10 else []
            ratio = spread[8]/spread[0] if spread and spread[0] > 0 else None
            if ratio and key != "crisis":
                dispersion.setdefault(key, ratio)
            alerts = []
            if ratio and key in dispersion and ratio < .6 * dispersion[key]:
                alerts.append("compression")
            if len(g) >= 15 and pstdev(g) < .75:
                alerts.append("synchrony")
            if median(debt) > 200:
                alerts.append("debt")
            if abs(median(p)) > 20:
                alerts.append("prices")
            yieldrow.extend([ratio, "|".join(alerts)])
            for col in cols[8:-1]:
                v = [x for x in col if x is not None] if year <= 2025 else []
                yieldrow += [len(v), median(v) if v else None, quantiles(v,n=10,method="inclusive")[8] if len(v)>1 else None]
            gaps = [v for v in cols[-1] if v is not None] if year <= 2025 else []
            yieldrow += [len(gaps), median(gaps) if gaps else None,
                         median(map(abs, gaps)) if gaps else None]
            yield yieldrow


def stress(data, seed):
    """Report the debt tail and existing distress, including continuing episodes."""
    for month in range(12, len(data)+1, 12):
        rows = [r for r in data[month][1].values() if r["Months"] == 12]
        if not rows:
            raise ValueError(f"{seed}: no complete observations in month {month}")
        debt = [v["DebtRatio"] * 100 for v in rows]
        highest = max(rows, key=lambda r: r["DebtRatio"])
        yield [seed, 1999 + month//12, len(rows), sum(v["Population"] for v in rows) / 12e6,
               sum(v["Output"] for v in rows) / 1e6, sum(v["Sales"] for v in rows) / 1e6,
               *[sum(v[k] > 0 for v in rows) for k in ("Default", "Bank", "Fx")],
               sum(v > 200 for v in debt),
               quantiles(debt, n=10, method="inclusive")[8] if len(debt) > 1 else None,
               max(debt), highest["Id"]]


def compare(case, seed, base, data):
    focus = {"tax": "CZE", "roll": "ARG", "property": "CHN", "wells": "VEN"}.get(case, case)
    seen = False
    for i, (world, rows) in data.items():
        w0, r0 = base[i]
        a, b = (world,w0) if case == "world" else (rows[focus],r0[focus])
        k = TARGET[case]
        if i <= 2 and (rows != r0 or any(world[x] != w0[x] for x in ("output", "wars", "imports", "exports"))):
            raise ValueError(f"{seed} {case}: unequal controls before intervention")
        seen |= not isclose(a[k], b[k], rel_tol=1e-8, abs_tol=1e-10)
        def delta(u,v):
            return 100*(u/v-1) if v else None
        y = "output" if case == "world" else "Real"
        yield [seed, case, i, k, b[k], a[k], delta(a[y],b[y]), delta(world["output"],w0["output"]),
               delta(world["imports"],w0["imports"]), world["wars"],
               delta(rows["CZE"]["Real"],r0["CZE"]["Real"]) if case=="DEU" else None,
               *[a.get(x,0)-b.get(x,0) if case!="world" else None for x in
                 ("DebtRatio","Stress","ReservesUsd","price","housing","access","fStress","Poverty",
                  "GovernmentSupport","ForcedSales","Unfinished","Run","Rescue","DistressMonths","Restructured")]]
    if not seen:
        raise ValueError(f"{seed} {case}: no effect on {k}")


def main():
    parser = ArgumentParser()
    parser.add_argument("folder", type=Path)
    parser.add_argument("--years", type=int, default=101)
    parser.add_argument("--seeds", nargs="+", type=int, default=[42,2000])
    parser.add_argument("--cases", nargs="*", default=[*CASES,"tax","roll","wells","property"])
    parser.add_argument("--months", type=int, default=12)
    args = parser.parse_args()
    refs = world_metrics.audit["reference"]()
    folder = args.folder
    annual, effects, tails = [], [], []
    if any(case not in TARGET for case in args.cases) or len(set(args.cases)) != len(args.cases):
        parser.error("Choose distinct cases from " + ", ".join(TARGET))
    if args.months < 3 or args.months > min(24, args.years * 12) or len(set(args.seeds)) != len(args.seeds):
        parser.error("Use distinct seeds and 3–24 matched months within the control window")
    for seed in args.seeds:
        base = load(folder,"free",seed,12*args.years)
        annual.extend(diagnostics(base,seed,refs))
        tails.extend(stress(base,seed))
        for case in args.cases:
            effects.extend(compare(case,seed,base,load(folder,case,seed,args.months)))
    for name, head, rows in [
        ("annual","seed phase year group n growth inflation debt contractions maxDuration bank fx default corrGrowthPrices corrGrowthDebt sdGrowth sdPrices relativeIncomeDispersion income90to10 alerts " +
          " ".join(f"{m}N {m}Median {m}P90" for m in ("growth","inflation","reserves","debt","imports","exports")) +
          " coverN coverBiasMonths coverAbsoluteMonths",annual),
        ("stress","seed year n worldPopulationMillions realTrillions exportsTrillionsUsd fiscalTrouble bankTrouble "
            "currencyTrouble debtAbove200 debtP90 maxDebtPct maxDebtCountry",tails),
        ("effects","seed case month metric control shock outputPct worldOutputPct tradePct wars czechOutputPct "
            "debtRatioDelta stressDelta reserveDelta priceDelta housePriceDelta accessDelta bankDelta povertyDelta "
            "supportDelta forcedSalesDelta unfinishedDelta runDelta rescueDelta distressMonthsDelta restructuringDelta",effects)]:
        with (folder/f"{name}.csv").open("w",newline="") as out:
            w = csv.writer(out,lineterminator="\n")
            w.writerow(head.split())
            for row in rows:
                w.writerow(round(x,6) if isinstance(x,float) else x for x in row)


if __name__ == "__main__":
    main()
