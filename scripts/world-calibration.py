"""Run 2000–2025 World 2000 ensembles and compare settled years with archived WDI."""
import argparse
import contextlib
import csv
import io
import json
import os
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import runpy
from statistics import median, mean
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
ECONOMY = runpy.run_path(str(ROOT / "scripts/economy-audit.py"))
DEMOGRAPHY = ROOT / "data/research/inbox/m5-demography-migration/wdi-urban-and-world-population-2000-2025/packet.json"
WDI = {(r["metric"], int(r["period"]["start"][:4])): r["value"]
       for r in json.loads(DEMOGRAPHY.read_text(encoding="utf-8"))["records"] if r["subject"]["id"] == "world-2000"}
BENCHMARK = ECONOMY["benchmarks"]()


def simulate(seed):
    cmd = ["dotnet", str(ECONOMY["CLI"]), "audit", str(ECONOMY["WORLD"]), "9132", str(seed)]
    result = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True,
                            env=dict(os.environ, DOTNET_PROCESSOR_COUNT="1"))
    if not result.stdout:
        raise RuntimeError(f"No report for {seed}. {result.stderr}")
    report = json.loads(result.stdout)
    if result.returncode and report["passed"]:
        raise RuntimeError(f"Audit process failed for {seed}. {result.stderr}")
    return report


def evaluate(report, seed):
    with contextlib.redirect_stdout(io.StringIO()):
        valid = ECONOMY["check"](report, seed, 25)
    valid &= (report["opening"] == "2000-01-01" and report["id"] == "world-2000"
              and report["days"] == 9132 and report["regions"] == 3470)
    samples = {s["date"]: s for s in report["samples"]}
    opening = report["openingPopulation"]
    previous = {"population": opening, "totalBirths": 0, "totalOrdinaryDeaths": 0, "totalConflictDeaths": 0}
    base = samples["2001-01-01"]["annualRealOutputRatio"]
    rows = []
    independent = set()
    for year in range(2000, 2025):
        row = samples[f"{year + 1}-01-01"]
        society = row["society"]
        # Only secessions create new reporting governments. Federations keep local accounts.
        current = society.get("independent") or []
        valid &= independent.issubset(current) and len(current) == len(set(current))
        independent = set(current)
        expected = 198 + len(independent)
        alive = opening + row["totalBirths"] - row["totalOrdinaryDeaths"] - row["totalConflictDeaths"]
        valid &= (alive == row["population"] and society["reporting"] == expected and 0 <= society["urban"] <= 1
                  and 0 <= society["waterStress"] <= 1 and 0 <= society["agreements"] <= expected)
        midyear = (previous["population"] + alive) / 2
        births = (row["totalBirths"] - previous["totalBirths"]) * 1000 / midyear
        deaths = (row["totalOrdinaryDeaths"] - previous["totalOrdinaryDeaths"]
                  + row["totalConflictDeaths"] - previous["totalConflictDeaths"]) * 1000 / midyear
        # The first available urban observation is the January monthly close.
        urban = 50 * (previous.get("society", samples["2000-02-01"]["society"])["urban"] + society["urban"])
        gdp, inputs = BENCHMARK[year]
        rows.append(dict(year=year, population=alive,
                         population_gap_pct=100 * (midyear / WDI["population.total", year] - 1),
                         birth_gap_per_1000=births - WDI["population.birth.rate", year],
                         death_gap_per_1000=deaths - WDI["population.death.rate", year],
                         urban_pct=urban, urban_gap_pp=urban - WDI["population.urban.share", year],
                         output_gap_pct=100 * (row["annualRealOutputRatio"] / base / gdp - 1),
                         input_gap_pct=100 * (row["annualIndustrialTradeUsd"] / inputs - 1)))
        previous = row
    valid &= report["countries"] == 198 + len(independent)
    final = rows[-1]
    result = dict(seed=seed, checks=valid, **final, stability=row["politics"]["stability"],
                  turnout=row["politics"]["turnout"], living_standard=society["standard"],
                  business_confidence=society["confidence"], water_stress_pct=100 * society["waterStress"],
                  forums=society["forums"], agreements=society["agreements"])
    for key in ("population_gap_pct", "urban_gap_pp", "birth_gap_per_1000", "death_gap_per_1000"):
        result["mae_" + key] = mean(abs(r[key]) for r in rows)
    # Regression tolerances on 25 annual observations, deliberately allowing local shocks.
    result["demography"] = (result["mae_population_gap_pct"] <= 2 and result["mae_urban_gap_pp"] <= 3 and
                            result["mae_birth_gap_per_1000"] <= 1.5 and result["mae_death_gap_per_1000"] <= 1.5)
    return {k: round(v, 5) if isinstance(v, float) else v for k, v in result.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--reports", type=Path, help="Reuse CLI JSON files named <seed>.json instead of running audits")
    parser.add_argument("--first", type=int, default=2000)
    parser.add_argument("--count", type=int, default=20)
    parser.add_argument("--workers", type=int, default=4)
    parser.add_argument("--csv", type=Path)
    args = parser.parse_args()
    if args.count < 1 or args.workers < 1:
        parser.error("Use positive counts and workers")
    seeds = range(args.first, args.first + args.count)
    if args.reports:
        reports = [json.loads((args.reports / f"{seed}.json").read_text(encoding="utf-8")) for seed in seeds]
    else:
        with ThreadPoolExecutor(max_workers=args.workers) as pool:
            reports = list(pool.map(simulate, seeds))
    results = [evaluate(report, seed) for report, seed in zip(reports, seeds)]
    if args.csv:
        with args.csv.open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=results[0], lineterminator="\n")
            writer.writeheader()
            writer.writerows(results)
    print(f"{len(results)} seeds, 25 settled years each. Minimum / median / maximum")
    for key in results[0]:
        if key in ("seed", "year", "checks", "demography"):
            continue
        values = [r[key] for r in results]
        print(f"{key:28} {min(values):14.4f} {median(values):14.4f} {max(values):14.4f}")
    for key in ("checks", "demography"):
        print(key, "failed seeds", [r["seed"] for r in results if not r[key]])
    return all(r["checks"] and r["demography"] for r in results)


if __name__ == "__main__":
    sys.exit(0 if main() else 1)
