"""Run full worlds with a fixed seed. Compare a second run with a saved directory."""
import argparse
import csv
import json
import math
import os
import re
from pathlib import Path
import subprocess
from datetime import date, timedelta
from statistics import median

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
parser.add_argument("--baseline", type=Path)
parser.add_argument("--seed", type=int, default=42)
parser.add_argument("--cases", nargs="+", default=["control:125", "world:125", "global:31"])
parser.add_argument("--tolerance", type=float, default=.20)
parser.add_argument("--cli", default="src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll")
parser.add_argument("--workers", type=int, nargs="+", choices=(1, 2, 4),
                    help="Compare world fingerprints with selected logical CPU counts")
parser.add_argument("--checkpoints", action="store_true", help="Also fingerprint days 125, 180 and 270 if reached")
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=False)
failures = []
for case in args.cases:
    name, days = case.split(":")
    if not name.isalpha() or not days.isdecimal() or int(days) < 1:
        parser.error(case)
    key = f"{name}-{args.seed}-{days}"
    path = args.output / (key + ".csv")
    command = ["dotnet", args.cli, "profile-war", "data/scenarios/00-world.json",
               name, str(args.seed), days]

    def checkpoints(result):
        records = dict(re.findall(r"^checkpoint,(\d+),([A-F0-9]{64})$", result.stderr, re.MULTILINE))
        if args.checkpoints and set(records) != {str(d) for d in (125, 180, 270) if d < int(days)}:
            failures.append(key + " missing checkpoints")
        return records

    def run_profile(cores, target):
        env = os.environ.copy()
        env["WORLDSIM_PROFILE_CHECKPOINTS"] = "1" if args.checkpoints else "0"
        if cores:
            env["DOTNET_PROCESSOR_COUNT"] = str(cores)
        with target.open("w") as stream:
            return subprocess.run(command, stdout=stream, stderr=subprocess.PIPE,
                                  text=True, check=True, env=env)

    run = run_profile(args.workers[0] if args.workers else None, path)
    with path.open() as stream:
        rows = list(csv.DictReader(stream))
    steps = [r for r in rows if r["operation"] in ("day", "month")]
    route_rows = [line.split(",")[1:] for line in run.stderr.splitlines() if line.startswith("route,")]
    if route_rows:
        with (args.output / (key + ".routes.csv")).open("w", newline="") as stream:
            writer = csv.writer(stream)
            writer.writerow(["date", "result", "count"])
            writer.writerows(route_rows)
    digest = run.stderr.split("World SHA-256 ")[-1].strip()
    if len(steps) != int(days) or not re.fullmatch(r"[A-F0-9]{64}", digest):
        raise ValueError(key)
    first = date.fromisoformat(steps[0]["date"])
    for index, row in enumerate(steps):
        if date.fromisoformat(row["date"]) != first + timedelta(days=index):
            raise ValueError(f"{key} discontinuous simulation at day {index + 1}")
    report = dict(sha256=digest, ms=sum(float(r["ms"]) for r in steps),
                  allocated=sum(int(r["allocated_bytes"]) for r in steps),
                  peak=max(int(r["allocated_bytes"]) for r in rows if r["operation"] == "peak-rss"),
                  gc_ms=sum(float(r["ms"]) for r in rows if r["operation"] == "gc"))
    daily = sorted(float(r["ms"]) for r in steps[7:] if r["operation"] == "day")
    months = [float(r["ms"]) for r in steps if r["operation"] == "month"]
    if daily:
        report["day_median_ms"] = median(daily)
        report["day_allocated_median"] = median(int(r["allocated_bytes"]) for r in steps[7:] if r["operation"] == "day")
        report["day_p95_ms"] = daily[math.ceil(.95 * len(daily)) - 1]
    if months:
        report["month_ms"] = sum(months) / len(months)
    if args.checkpoints:
        report["checkpoints"] = checkpoints(run)
    if route_rows:
        counts = {}
        for _, name, value in route_rows:
            counts[name] = counts.get(name, 0) + int(value)
        rates = {}
        for name in ("corridor", "road", "duration", "supply"):
            hits = counts.get(name + ".hit", 0)
            total = hits + counts.get(name + ".build", 0)
            if total:
                rates[name] = round(100 * hits / total, 2)
        report["hit_percent"] = rates
    if args.workers:
        checked = {str(args.workers[0]): digest}
        for cores in args.workers[1:]:
            other = run_profile(cores, args.output / f"{key}.cpu{cores}.csv")
            checked[str(cores)] = other.stderr.split("World SHA-256 ")[-1].strip()
            if checked[str(cores)] != digest or checkpoints(other) != report.get("checkpoints", {}):
                failures.append(f"{key} state mismatch with {cores} logical processors")
        report["workers"] = checked
    print(key, report, flush=True)
    filename = key + ".json"
    (args.output / filename).write_text(json.dumps(report, indent=2))
    if args.baseline:
        old = json.loads((args.baseline / filename).read_text())
        if old["sha256"] != digest:
            failures.append(key + " state mismatch")
        if args.checkpoints and old.get("checkpoints") != report["checkpoints"]:
            failures.append(key + " missing or different baseline checkpoint")
        original = args.baseline / path.name
        if original.exists():
            with original.open() as stream:
                expected = [(r["date"], r["operation"]) for r in csv.DictReader(stream)
                            if r["operation"] in ("day", "month")]
            if expected != [(r["date"], r["operation"]) for r in steps]:
                failures.append(key + " simulation calendar mismatch")
        for field in (report.keys() & old.keys()) - {"sha256", "gc_ms", "workers", "checkpoints", "hit_percent"}:
            if report[field] > old[field] * (1 + args.tolerance):
                failures.append(key + " regression in " + field)
if failures:
    raise SystemExit("\n".join(failures))
