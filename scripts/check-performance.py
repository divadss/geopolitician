"""Run full worlds with a fixed seed. Compare with a saved directory or alternate two live builds."""
import argparse
import csv
import json
import math
import os
import re
from contextlib import ExitStack
from pathlib import Path
import subprocess
from datetime import date, timedelta
from statistics import median
from tempfile import TemporaryFile


LARGE_WAR = 150
OPERATION_COLUMNS = ["date", "budget_sectors", "land_contingents", "under_50", "marches",
                     "past_due", "local_parties", "reports_on_opponent", "reports_in_region"]


def performance_regressions(report, baseline, tolerance):
    # Compare timings and memory only. Counts of military operations and
    # other structured diagnostics have separate exact daily checks.
    metrics = ("ms", "allocated", "peak", "day_median_ms", "day_allocated_median", "day_p95_ms", "month_ms")
    return [field for field in metrics if field in report and field in baseline
            and report[field] > baseline[field] * (1 + tolerance)]


def coalition_summary(key, coverage, strength, contact_pairs=1):
    """Track actual contact across different borders during the same large war."""
    if any(len(row) != 8 for row in coverage) or [r[0] for r in coverage] != [r[0] for r in strength]:
        raise ValueError(f"{key} incomplete daily front counts")
    large_days = []
    streak = longest = 0
    for day, (row, world) in enumerate(zip(coverage, strength)):
        countries, borders, covered, contact, opened, fighting, idle = map(int, row[1:])
        if not (0 <= countries <= int(world[3]) and 0 <= contact <= covered <= borders and
                covered <= opened <= int(world[4]) and contact <= fighting <= min(opened, int(world[5])) and
                0 <= idle <= opened - fighting):
            raise ValueError(f"{key} inconsistent front counts for {row[0]}")
        if day and countries >= LARGE_WAR:
            large_days.append((covered, contact, idle))
        # A drop in membership interrupts the run even if the remaining
        # combatants are still fighting along enough borders.
        streak = streak + 1 if day and countries >= LARGE_WAR and contact >= contact_pairs else 0
        longest = max(longest, streak)
    return dict(first_front=next((r[0] for r in coverage if int(r[5])), None),
                first_contact=next((r[0] for r in coverage if int(r[6])), None),
                peak_fighting=max(int(r[6]) for r in coverage),
                days_at_least_150=len(large_days),
                peak_pairs_with_front=max((v[0] for v in large_days), default=0),
                peak_pairs_in_contact=max((v[1] for v in large_days), default=0),
                contact_pair_threshold=contact_pairs,
                longest_contact_streak=longest,
                peak_idle_14_days=max((v[2] for v in large_days), default=0))


def operations_summary(key, rows, coverage):
    """Audit the same declaration, including open sectors awaiting a first deployment."""
    if any(len(row) != len(OPERATION_COLUMNS) for row in rows) or [r[0] for r in rows] != [r[0] for r in coverage]:
        raise ValueError(f"{key} incomplete daily operation counts")
    for row, fronts in zip(rows, coverage):
        sectors, assigned, small, marching, overdue, parties, enemies, regions = map(int, row[1:])
        if not (sectors >= 0 and 0 <= small <= assigned and 0 <= overdue <= marching and
                0 <= enemies <= parties <= 2 * int(fronts[5]) and 0 <= regions <= parties):
            raise ValueError(f"{key} inconsistent operation counts for {row[0]}")
    return dict(peak_budget_sectors=max(int(r[1]) for r in rows),
                peak_under_50=max(int(r[3]) for r in rows),
                peak_past_due=max(int(r[5]) for r in rows))


def paired_profiles(command, reference, target, env, days):
    """Wait for each step to finish before starting the other build on the same cores."""
    env["WORLDSIM_PROFILE_PAIRED"] = "1"
    with ExitStack() as stack:
        def start(cli, path):
            output = stack.enter_context(path.open("w"))
            # A large coalition emits more routing diagnostics than a pipe can hold.
            errors = stack.enter_context(TemporaryFile(mode="w+"))
            proc = stack.enter_context(subprocess.Popen(
                [command[0], cli, *command[2:]], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                stderr=errors, text=True, env=env))

            def advance(step):
                if step:
                    proc.stdin.write("\n")
                    proc.stdin.flush()
                for line in proc.stdout:
                    if line == f"ready,{step}\n":
                        output.flush()
                        return
                    if not step and not line.startswith("date,operation,"):
                        proc.terminate()
                        raise SystemExit(f"{cli} does not support paired profiling")
                    output.write(line)
                code = proc.wait()
                errors.seek(0)
                log = errors.read()
                if code or step != days:
                    raise SystemExit(f"{cli} stopped at step {step} ({code})\n{log[-4000:]}")
                return log

            advance(0)
            return advance

        before = start(reference, target.parent / "reference" / target.name)
        after = start(command[1], target)
        logs = {}
        for day in range(1, days + 1):
            order = (before, after) if day % 4 in (0, 1) else (after, before)
            for advance in order:
                logs[advance] = advance(day)
        return logs[before], logs[after]


def reloaded_snapshot(log, day, checkpoints):
    """Require a confirmed load. An older CLI may silently ignore the environment variable."""
    entries = re.findall(r"^reloaded,(\d+),([A-F0-9]{64})$", log, re.MULTILINE)
    if len(entries) != 1 or entries[0][0] != str(day):
        raise ValueError(f"missing or incorrect reload at day {day}")
    digest = entries[0][1]
    if digest != checkpoints.get(str(day), digest):
        raise ValueError(f"reload changed the checkpoint at day {day}")
    return digest


def profile(case, args, baseline, failures):
    name, days = case.split(":")
    key = f"{name}-{args.seed}-{days}"
    path = args.output / (key + ".csv")
    command = ["dotnet", args.cli, "profile-war", "data/scenarios/00-world.json",
               name, str(args.seed), days]

    expected_days = {str(d) for d in (125, 180, 270) if args.checkpoints and d < int(days)}
    if args.checkpoint_every:
        expected_days.update(str(d) for d in range(args.checkpoint_every, int(days), args.checkpoint_every))

    def checkpoints(log):
        entries = re.findall(r"^checkpoint,(\d+),([A-F0-9]{64})$", log, re.MULTILINE)
        records = dict(entries)
        if set(records) != expected_days or len(entries) != len(records):
            failures.append(key + " missing or duplicate checkpoints")
        return records

    def strengths(log):
        return [line.split(",")[1:] for line in log.splitlines() if line.startswith("strength,")]

    def fronts(log):
        return [line.split(",")[1:] for line in log.splitlines() if line.startswith("fronts,")]

    def operations(log):
        return [line.split(",")[1:] for line in log.splitlines() if line.startswith("operations,")]

    def environment(cores):
        env = os.environ.copy()
        env.pop("WORLDSIM_PROFILE_PAIRED", None)
        env.pop("WORLDSIM_PROFILE_RELOAD_DAY", None)
        env["WORLDSIM_PROFILE_CHECKPOINTS"] = "1" if args.checkpoints else "0"
        env["WORLDSIM_PROFILE_INTERVAL"] = str(args.checkpoint_every or 0)
        env["WORLDSIM_PROFILE_COUNTS"] = "1"
        if cores:
            env["DOTNET_PROCESSOR_COUNT"] = str(cores)
        return env

    def run_profile(cores, target, reload_at=None):
        env = environment(cores)
        if reload_at:
            env["WORLDSIM_PROFILE_RELOAD_DAY"] = str(reload_at)
        with target.open("w") as stream:
            result = subprocess.run(command, stdout=stream, stderr=subprocess.PIPE, text=True, env=env)
        if result.returncode:
            raise SystemExit(f"{key} failed ({result.returncode})\n{result.stderr[-4000:]}")
        return result.stderr

    def summarize(directory, run):
        with (directory / path.name).open() as stream:
            rows = list(csv.DictReader(stream))
        steps = [r for r in rows if r["operation"] in ("day", "month")]
        route_rows = [line.split(",")[1:] for line in run.splitlines() if line.startswith("route,")]
        if route_rows:
            with (directory / (key + ".routes.csv")).open("w", newline="") as stream:
                writer = csv.writer(stream)
                writer.writerow(["date", "result", "count"])
                writer.writerows(route_rows)
        digest = run.split("World SHA-256 ")[-1].strip()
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
        if args.checkpoints or args.checkpoint_every:
            report["checkpoints"] = checkpoints(run)
        strength = strengths(run)
        filename = key + ".strength.csv"
        if strength:
            expected_dates = [(first - timedelta(days=1)).isoformat(), *(r["date"] for r in steps)]
            if any(len(r) != 10 for r in strength) or [r[0] for r in strength] != expected_dates:
                raise ValueError(f"{key} incomplete daily counts")
            for row in strength:
                wars, countries, largest, opened, fighting, formations, assigned, moving, mobilized = map(int, row[1:])
                if not (0 <= largest <= countries and min(wars, opened, fighting, mobilized) >= 0 and
                        0 <= assigned <= formations and 0 <= moving <= formations):
                    raise ValueError(f"{key} inconsistent daily counts for {row[0]}")
            with (directory / filename).open("w", newline="") as stream:
                writer = csv.writer(stream)
                writer.writerow(["date", "interstate_wars", "countries", "largest_war", "fronts", "fighting",
                                 "formations", "assigned", "moving", "mobilized"])
                writer.writerows(strength)
            sizes = [int(r[3]) for r in strength[1:]]
            report["largest_war"] = dict(opening=int(strength[0][3]), minimum=min(sizes), maximum=max(sizes),
                                         days_at_least_150=sum(n >= LARGE_WAR for n in sizes))
        coverage = fronts(run)
        if coverage:
            report["coalition"] = coalition_summary(key, coverage, strength, args.min_contact_pairs or 1)
            with (directory / (key + ".fronts.csv")).open("w", newline="") as stream:
                writer = csv.writer(stream)
                writer.writerow(["date", "participants", "armed_neighbour_pairs", "pairs_with_front",
                                 "pairs_in_contact", "open", "fighting", "idle_14_days"])
                writer.writerows(coverage)
        activity = operations(run)
        if activity:
            report["operations"] = operations_summary(key, activity, coverage)
            with (directory / (key + ".operations.csv")).open("w", newline="") as stream:
                writer = csv.writer(stream)
                writer.writerow(OPERATION_COLUMNS)
                writer.writerows(activity)
        if name == "coalition" and directory == args.output:
            if not coverage or not report["coalition"]["days_at_least_150"]:
                failures.append(key + " did not verify at least 150 countries in the declared war")
            elif args.min_contact_pairs and report["coalition"]["longest_contact_streak"] < args.min_contact_days:
                longest = report["coalition"]["longest_contact_streak"]
                failures.append(key + f" sustained {args.min_contact_pairs} border pairs in combat for "
                                f"{longest} consecutive days, expected at least {args.min_contact_days}")
        if route_rows:
            counts = {}
            for _, lookup, value in route_rows:
                counts[lookup] = counts.get(lookup, 0) + int(value)
            rates = {}
            for lookup in ("corridor", "road", "duration", "supply"):
                hits = counts.get(lookup + ".hit", 0)
                total = hits + counts.get(lookup + ".build", 0)
                if total:
                    rates[lookup] = round(100 * hits / total, 2)
            report["hit_percent"] = rates
        return report, strength, steps

    cores = args.workers[0] if args.workers else None
    if args.reference_cli:
        original, run = paired_profiles(command, args.reference_cli, path, environment(cores), int(days))
        original_report, _, _ = summarize(baseline, original)
        (baseline / (key + ".json")).write_text(json.dumps(original_report, indent=2))
        print(key, "reference", original_report, flush=True)
    else:
        run = run_profile(cores, path)
    report, strength, steps = summarize(args.output, run)
    digest = report["sha256"]
    filename = key + ".strength.csv"
    if baseline and (baseline / filename).exists():
        with (baseline / filename).open() as stream:
            previous = list(csv.reader(stream))[1:]
        if previous != strength:
            failures.append(key + " daily counts mismatch")
    filename = key + ".fronts.csv"
    if baseline and (baseline / filename).exists():
        with (baseline / filename).open() as stream:
            if list(csv.reader(stream))[1:] != fronts(run):
                failures.append(key + " daily front counts mismatch")
    filename = key + ".operations.csv"
    if baseline and (baseline / filename).exists():
        with (baseline / filename).open() as stream:
            if list(csv.reader(stream))[1:] != operations(run):
                failures.append(key + " daily operation counts mismatch")

    def verify(other, label):
        observed = other.split("World SHA-256 ")[-1].strip()
        if (observed != digest or checkpoints(other) != report.get("checkpoints", {})
                or strengths(other) != strength or fronts(other) != fronts(run) or operations(other) != operations(run)):
            failures.append(f"{key} state mismatch {label}")
        return observed

    if args.verify_reload:
        day = args.verify_reload
        replay = run_profile(cores, args.output / f"{key}.reload-{day}.csv", day)
        snapshot = reloaded_snapshot(replay, day, report.get("checkpoints", {}))
        report["reload"] = dict(day=day, snapshot=snapshot, sha256=verify(replay, f"after reload on day {day}"))
    if args.workers:
        checked = {str(args.workers[0]): digest}
        for cores in args.workers[1:]:
            other = run_profile(cores, args.output / f"{key}.cpu{cores}.csv")
            checked[str(cores)] = verify(other, f"with {cores} logical processors")
        report["workers"] = checked
    print(key, report, flush=True)
    filename = key + ".json"
    (args.output / filename).write_text(json.dumps(report, indent=2))
    if baseline:
        old = json.loads((baseline / filename).read_text())
        if old["sha256"] != digest:
            failures.append(key + " state mismatch")
        if (args.checkpoints or args.checkpoint_every) and old.get("checkpoints") != report["checkpoints"]:
            failures.append(key + " missing or different baseline checkpoint")
        original = baseline / path.name
        if original.exists():
            with original.open() as stream:
                expected = [(r["date"], r["operation"]) for r in csv.DictReader(stream)
                            if r["operation"] in ("day", "month")]
            if expected != [(r["date"], r["operation"]) for r in steps]:
                failures.append(key + " simulation calendar mismatch")
        for field in performance_regressions(report, old, args.tolerance):
            failures.append(key + " regression in " + field)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    comparison = parser.add_mutually_exclusive_group()
    comparison.add_argument("--baseline", type=Path)
    comparison.add_argument("--reference-cli", help="Alternate daily steps with this Release CLI on the same processors")
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--cases", nargs="+", default=["control:125", "world:125", "global:31"])
    parser.add_argument("--tolerance", type=float, default=.20)
    parser.add_argument("--cli", default="src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll")
    parser.add_argument("--workers", type=int, nargs="+", choices=(1, 2, 4),
                        help="Compare world fingerprints with selected logical CPU counts")
    parser.add_argument("--checkpoints", action="store_true", help="Also fingerprint days 125, 180 and 270 if reached")
    parser.add_argument("--checkpoint-every", type=int, help="Fingerprint every Nth day, outside the measured step")
    parser.add_argument("--verify-reload", type=int, metavar="DAY",
                        help="Also replay the candidate across a save, store reopen and engine restart after DAY")
    parser.add_argument("--min-contact-pairs", type=int,
                        help="Require this many different neighbouring pairs in combat during a 150+ member coalition")
    parser.add_argument("--min-contact-days", type=int,
                        help="Consecutive days meeting --min-contact-pairs with at least 150 members (default 1)")
    args = parser.parse_args()
    if any(not re.fullmatch(r"[a-z]+:[1-9][0-9]*", case) for case in args.cases):
        parser.error("cases must be specified as name:days with a positive day count")
    if len(set(args.cases)) != len(args.cases):
        parser.error("duplicate cases would overwrite the profile")
    if not math.isfinite(args.tolerance) or args.tolerance < 0:
        parser.error("--tolerance must be finite and nonnegative")
    if args.checkpoint_every is not None and args.checkpoint_every < 1:
        parser.error("--checkpoint-every must be positive")
    if args.verify_reload is not None and any(not 0 < args.verify_reload < int(case.split(":")[1]) for case in args.cases):
        parser.error("--verify-reload must leave at least one step before and after the save in every case")
    if args.min_contact_pairs is not None and (args.min_contact_pairs < 1 or
                                               not any(case.startswith("coalition:") for case in args.cases)):
        parser.error("--min-contact-pairs requires a positive count and a coalition case")
    if args.min_contact_days is not None and (args.min_contact_days < 1 or args.min_contact_pairs is None):
        parser.error("--min-contact-days requires a positive count and --min-contact-pairs")
    if args.min_contact_days is None:
        args.min_contact_days = 1
    args.output.mkdir(parents=True, exist_ok=False)
    baseline = args.baseline
    if args.reference_cli:
        baseline = args.output / "reference"
        baseline.mkdir()
    failures = []
    for case in args.cases:
        profile(case, args, baseline, failures)
    if failures:
        raise SystemExit("\n".join(failures))


if __name__ == "__main__":
    main()
