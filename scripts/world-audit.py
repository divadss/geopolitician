"""Run world validation, accounting, domain checks and optional specialist probes."""
import argparse
import csv
import json
import runpy
import subprocess
import sys
from pathlib import Path

from world_domains import PARAMETERS, read, write
from world_metrics import ROOT, audit, ensemble, diagnostics, report

SCRIPTS = Path(__file__).parent
CLI = ["dotnet", str(audit["CLI"])]
WORLD = str(audit["SCENARIO"])


def probe(out, name, *args):
    with (out / name).open("wb") as stream:
        subprocess.run([*CLI, *map(str, args)], cwd=ROOT, stdout=stream, check=True)


def specialist(a, reports):
    years = reports[0]["months"] // 12
    seeds = [r["eventSeed"] for r in reports]
    if any(r["calibration"] != "historical" for r in reports):
        raise ValueError("Specialist probes use the historical scenario")
    for option in a.probes:
        if option == "territories":
            path = a.out / "territories.json"
            probe(a.out, path.name, "audit-territories", WORLD, 10000)
            subprocess.run([sys.executable, str(SCRIPTS / "world-territories.py"), str(path),
                            *(a.reports if years >= 26 else []), "--out", a.out / "territories.csv"], check=True)
        elif option == "regimes":
            if years < 2:
                raise ValueError("Regime audit requires two or more years")
            probe(a.out, "regimes.jsonl", "regime-audit", WORLD,
                  ROOT / "docs/calibration/regime-benchmark.csv", 1999 + years, *seeds)
        elif option == "conflicts":
            probe(a.out, "conflicts.jsonl", "conflict-audit", WORLD, 2000 + years, *seeds)
        elif option == "horizon":
            for seed in seeds:
                probe(a.out, f"horizon-{seed}.jsonl", "horizon", WORLD, years, seed, "-")
        elif option == "countries":
            if not a.before or years != 5 or len(seeds) < 2:
                raise ValueError("Country comparison needs paired five-year reports with at least two seeds")
            old = next(p for p in a.before if json.loads(p.read_text())["eventSeed"] == seeds[0])
            subprocess.run([sys.executable, str(SCRIPTS / "audit-countries.py"), old, *a.reports[:2],
                            "--output", a.out / "countries-paired.csv"], check=True)
        elif option == "economy":
            if years != 25:
                raise ValueError("Legacy economic and demographic checks require 25 years")
            evaluate = runpy.run_path(str(SCRIPTS / "world-calibration.py"))["evaluate"]
            rows = [evaluate(r, r["eventSeed"]) for r in reports]
            with (a.out / "economy.csv").open("w", newline="") as stream:
                writer = csv.DictWriter(stream, rows[0], lineterminator="\n")
                writer.writeheader()
                writer.writerows(rows)
            if not all(r["checks"] and r["demography"] for r in rows):
                raise ValueError("World economic or demographic checks failed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--reports", type=Path, nargs="+")
    source.add_argument("--years", type=int, default=5, choices=range(1, 101), metavar="N")
    parser.add_argument("--seeds", nargs="+", type=int, default=[2000, 42])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--before", type=Path, nargs="+")
    parser.add_argument("--split", type=int)
    parser.add_argument("--fail-on-regression", action="store_true")
    parser.add_argument("--probes", nargs="+", default=[],
                        choices=["territories", "regimes", "conflicts", "horizon", "economy", "countries"])
    a = parser.parse_args()
    a.out = a.out.resolve()
    a.out.mkdir(parents=True, exist_ok=False)
    if not a.reports:
        if len(set(a.seeds)) != len(a.seeds):
            parser.error("Duplicate seed")
        a.reports = []
        for seed in a.seeds:
            dest = a.out / str(seed)
            dest.mkdir()
            audit["run"](argparse.Namespace(report=None, years=a.years, out=dest, seed=seed, mode="historical"))
            a.reports.append(dest / "audit.json")
    reports = [json.loads(p.read_text()) for p in a.reports]
    if any(not all(s.get("domains") for s in ensemble["annual"](r).values()) for r in reports):
        raise ValueError("Regenerate audit-all reports with domain measurements")
    if audit["CLI"].exists():
        probe(a.out, "parameters.json", "calibration-parameters")
        registry = json.loads((a.out / "parameters.json").read_text())
        if set(registry) != set(" ".join(PARAMETERS.values()).split()):
            raise ValueError("Parameter registry and metric links disagree")
    issues = []
    end = 1999 + reports[0]["months"] // 12
    if a.before:
        before = [json.loads(p.read_text()) for p in a.before]
        split = a.split if a.split is not None else min(2017, (2000 + end) // 2)
        if not 2000 <= split < end <= 2025:
            parser.error("Paired comparisons require 2000 <= split < end <= 2025")
        issues, _ = report(before, reports, a.out, 2000, split, end, .03)
    else:
        if len(reports) > 1:
            ensemble["summarize"](reports, a.out)
        else:
            folder = a.out / str(reports[0]["eventSeed"])
            folder.mkdir(exist_ok=True)
            audit["validate"](reports[0], folder)
        diagnostics(reports, a.out)
    if a.fail_on_regression:
        primary = next((r for r in reports if r["eventSeed"] == 2000 and r["calibration"] == "historical"), None)
        if primary and end >= 2004:
            baseline = "world-results-2025.csv" if end >= 2025 else "world-baseline-2004.csv"
            audit["validate"](primary, a.out / "2000", ROOT / "docs/calibration" / baseline)
        elif not a.before:
            parser.error("Absolute regression checks require five historical years with seed 2000")
    specialist(a, reports)
    overview = []
    for r in reports:
        seed = r["eventSeed"]
        folder = a.out / str(seed)
        quality = list(read(folder / "country-quality.csv"))
        overview.append([seed, end, len(quality), sum(int(q["compared"]) for q in quality),
                         sum(1 for _ in read(folder / "domain-warnings.csv"))])
    write(a.out, "overview", "seed through countries comparisons warnings", overview)
    print(a.out / "overview.csv")
    if issues and a.fail_on_regression:
        raise SystemExit("Regressions: " + ", ".join(issues))


if __name__ == "__main__":
    main()
