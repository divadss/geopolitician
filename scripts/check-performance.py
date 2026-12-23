"""Run full worlds with a fixed seed. Compare a second run with a saved directory."""
import argparse
import csv
import json
import math
import re
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
parser.add_argument("--baseline", type=Path)
parser.add_argument("--seed", type=int, default=42)
parser.add_argument("--cases", nargs="+", default=["control:125", "world:125", "global:31"])
parser.add_argument("--tolerance", type=float, default=.20)
parser.add_argument("--cli", default="src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll")
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=False)
failures = []
for case in args.cases:
    name, days = case.split(":")
    if not name.isalpha() or not days.isdecimal():
        parser.error(case)
    key = f"{name}-{args.seed}-{days}"
    path = args.output / (key + ".csv")
    with path.open("w") as stream:
        run = subprocess.run(["dotnet", args.cli, "profile-war", "data/scenarios/00-world.json",
                              name, str(args.seed), days], stdout=stream, stderr=subprocess.PIPE,
                             text=True, check=True)
    with path.open() as stream:
        rows = list(csv.DictReader(stream))
    steps = [r for r in rows if r["operation"] in ("day", "month")]
    digest = run.stderr.split("World SHA-256 ")[-1].strip()
    if len(steps) != int(days) or not re.fullmatch(r"[A-F0-9]{64}", digest):
        raise ValueError(key)
    report = dict(sha256=digest, ms=sum(float(r["ms"]) for r in steps),
                  allocated=sum(int(r["allocated_bytes"]) for r in steps),
                  peak=max(int(r["allocated_bytes"]) for r in rows if r["operation"] == "peak-rss"),
                  gc_ms=sum(float(r["ms"]) for r in rows if r["operation"] == "gc"))
    daily = sorted(float(r["ms"]) for r in steps[7:] if r["operation"] == "day")
    months = [float(r["ms"]) for r in steps if r["operation"] == "month"]
    if daily:
        report["day_p95_ms"] = daily[math.ceil(.95 * len(daily)) - 1]
    if months:
        report["month_ms"] = sum(months) / len(months)
    print(key, report, flush=True)
    filename = key + ".json"
    (args.output / filename).write_text(json.dumps(report, indent=2))
    if args.baseline:
        old = json.loads((args.baseline / filename).read_text())
        if old["sha256"] != digest:
            failures.append(key + " state mismatch")
        for field in report.keys() - {"sha256", "gc_ms"}:
            if report[field] > old[field] * (1 + args.tolerance):
                failures.append(key + " regression in " + field)
if failures:
    raise SystemExit("\n".join(failures))
