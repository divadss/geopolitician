"""Replay full daily worlds and reduce the military audit stream without storing snapshots."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
CASES = "micro central ukraine limited general korea strait israel islands horn iraq afghan pacific world outward".split()


def replay(job):
    case, seed, days = job
    cmd = ["dotnet", "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll", "war-series",
           "data/scenarios/00-world.json", case, str(seed), str(days)]
    peak = contact = stalled = nuclear = 0
    flags = set()
    row = None
    opening = None
    with subprocess.Popen(cmd, cwd=ROOT, stdout=subprocess.PIPE, text=True,
                          env={**os.environ, "DOTNET_PROCESSOR_COUNT": "2"}) as run:
        for index, line in enumerate(run.stdout):
            row = json.loads(line)
            if index == 0:
                opening = row["open"]
            if index != row["day"]:
                raise ValueError(f"{case} {seed} missing day {index}")
            peak = max(peak, row["fronts"])
            contact += int(row["contact"] > 0)
            stalled = max(stalled, row["stalled"])
            nuclear += row["nuclear"]
            flags.update(row["flags"])
        if run.wait() or not row or row["day"] != days:
            raise RuntimeError(f"Incomplete run {case} {seed}")
    result = dict(case=case, seed=seed, days=days, opening=opening, open=row["open"], peak=peak, contact=contact,
                  stalled=stalled, military=row["killed"], civil=row["civil"], nuclear=nuclear,
                  flags=sorted(flags))
    print(json.dumps(result), flush=True)
    return bool(flags)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cases", nargs="+", choices=[*CASES, "border", "global"], default=CASES)
    parser.add_argument("--seeds", nargs="+", type=int, default=[42, 17, 2000])
    parser.add_argument("--jobs", type=int, default=2)
    parser.add_argument("--days", type=int)
    args = parser.parse_args()
    if args.jobs < 1 or args.days is not None and not 1 <= args.days <= 3650:
        parser.error("Use positive jobs and a horizon of 1–3650 days")
    jobs = [(case, seed, args.days or (30 if case == "micro" else 730 if case in
             ("world", "global", "outward", "pacific", "ukraine") else 365))
            for case in args.cases for seed in args.seeds]
    with ThreadPoolExecutor(args.jobs) as executor:
        # Do not let an incomplete case cancel the remaining independent runs.
        runs = [executor.submit(replay, job) for job in jobs]
        failed = False
        for job, run in zip(jobs, runs):
            try:
                failed |= run.result()
            except (RuntimeError, ValueError, OSError, KeyError) as error:
                print(f"{job} failed: {error}", file=sys.stderr)
                failed = True
        sys.exit(int(failed))
