"""Search bounded simulation parameters in offline, paired World 2000 audits."""
import argparse
import contextlib
import io
import json
import os
import random
import subprocess
from concurrent.futures import ThreadPoolExecutor
from datetime import date
from pathlib import Path
from statistics import mean

from world_metrics import ROOT, audit, ensemble, guard, limits, measure, paired, report, rows, scores, write


def plan(registry, names, trials, seed):
    """Two-sided local perturbations followed by reproducible joint trials."""
    rng = random.Random(seed)
    for name in names:
        spec = registry[name]
        for direction in (-1, 1):
            delta = direction * .1 * (spec["maximum"] - spec["minimum"])
            value = max(spec["minimum"], min(spec["maximum"], spec["initial"] + delta))
            if value != spec["initial"]:
                yield name, {name: value}
    for _ in range(trials):
        yield "joint", {k: rng.triangular(registry[k]["minimum"], registry[k]["maximum"],
                                         registry[k]["initial"]) for k in names}


def dump(path, values):
    path.write_text(json.dumps(values, sort_keys=True, indent=2, allow_nan=False) + "\n")


def frontier(table):
    """Eligible, non-dominated variants including the unchanged reference."""
    for row in table:
        if row[3]:
            continue
        def dominates(other):
            pairs = list(zip(other[4:], row[4:]))
            return not other[3] and all(a <= b for a, b in pairs) and any(a < b for a, b in pairs)
        if not any(dominates(r) for r in table):
            yield row


class TrialViolation(ValueError):
    """The simulation ran to completion but broke an accounting invariant."""


def simulate(task):
    folder, seed, end, start, resume, save = task
    out = folder / str(seed)
    out.mkdir(parents=True)
    days = (date(end + 1, 1, 1) - date(2000, 1, 1)).days
    cmd = ["dotnet", str(audit["CLI"]), "audit-all", str(audit["SCENARIO"]), str(days), str(seed),
           "--parameters", str(folder / "parameters.json"), "--from-year", str(start)]
    if resume:
        cmd.extend(["--resume", str(resume / str(seed) / "close.gz")])
    if save:
        cmd.extend(["--checkpoint", str(out / "close.gz")])
    with (out / "audit.json").open("wb") as stream, (out / "engine.log").open("wb") as log:
        proc = subprocess.run(cmd, cwd=ROOT, stdout=stream, stderr=log,
                              env={**os.environ, "DOTNET_PROCESSOR_COUNT": os.environ.get("DOTNET_PROCESSOR_COUNT", "2")})
    if proc.returncode == 1 and (out / "audit.json").stat().st_size:
        result = json.loads((out / "audit.json").read_text())
        if result.get("failures") and result.get("passed") is False:
            return out
    if proc.returncode:
        raise RuntimeError(f"Audit failed, inspect {out / 'engine.log'} and {out / 'audit.json'}")
    return out


def schedule(pool, folder, seeds, end, start, parameters, resume=None, save=False):
    folder.mkdir()
    dump(folder / "parameters.json", parameters)
    tasks = [(folder, seed, end, start, resume, save) for seed in seeds]
    return [pool.submit(simulate, task) for task in tasks]


def evaluate(pool, folder, seeds, end, start, parameters, resume=None, save=False, pending=None):
    if pending is None:
        pending = schedule(pool, folder, seeds, end, start, parameters, resume, save)
    outputs = [future.result() for future in pending]
    reports = [json.loads((d / "audit.json").read_text()) for d in outputs]
    if any(not item["passed"] or item["failures"] for item in reports):
        raise TrialViolation(f"Accounting violation in {folder}")
    ensemble["check"](reports)
    with contextlib.redirect_stdout(io.StringIO()):
        for item, path, seed in zip(reports, outputs, seeds):
            if item["eventSeed"] != seed or item["date"] != f"{end+1}-01-01":
                raise ValueError(f"Wrong audit horizon or seed in {path}")
            audit["validate"](item, path)
    return measure(folder, seeds)


def search(a):
    registry = json.loads(subprocess.check_output(["dotnet", str(audit["CLI"]), "calibration-parameters"], cwd=ROOT))
    if a.parameters == ["all"]:
        a.parameters = list(registry)
    if len(set(a.parameters)) != len(a.parameters) or not set(a.parameters) <= registry.keys():
        raise ValueError(f"Choose distinct parameters from {sorted(registry)}")
    dump(a.out / "registry.json", registry)
    table, sensitivity = [], []
    common = None
    with ThreadPoolExecutor(max_workers=a.jobs) as pool:
        if a.start > 2000:
            common = a.out / "prefix"
            evaluate(pool, common, a.seeds, a.start - 1, a.start, {}, save=True)
        base = a.out / "baseline"
        variants = list(plan(registry, a.parameters, a.trials, a.seed))
        queue = {}

        # Fill otherwise idle workers across parameter sets. Keep validation,
        # ranking and file publication in plan order, regardless of completion.
        def prefetch(index):
            if index < len(variants):
                folder = a.out / f"trial-{index + 1:04d}"
                queue[index] = schedule(pool, folder, a.seeds, a.split, a.start, variants[index][1], common)

        window = (a.jobs - 1) // len(a.seeds)
        base_tasks = None
        if window:
            base_tasks = schedule(pool, base, a.seeds, a.split, a.start, {}, common, True)
            for index in range(min(window, len(variants))):
                prefetch(index)
        original = evaluate(pool, base, a.seeds, a.split, a.start, {}, common, True, pending=base_tasks)
        reference = scores(original, a.start, a.split)
        reference_loss = mean(reference.values())
        table.append(["baseline", 0, reference_loss, "", *reference.values()])
        best = None
        for i, (name, parameters) in enumerate(variants, 1):
            trial = a.out / f"trial-{i:04d}"
            if window:
                prefetch(i - 1 + window)
            try:
                candidate = evaluate(pool, trial, a.seeds, a.split, a.start, parameters, common,
                                     pending=queue.pop(i - 1, None))
            except TrialViolation as exc:
                print(str(exc), flush=True)
                table.append([name, i, "", "accounting", *([""] * len(reference))])
                write(a.out, "trials", "parameter trial loss flags " + " ".join(reference), table)
                continue
            try:
                paired(original, candidate)
            except ValueError as exc:
                print(f"Trial {i} rejected: {exc}", flush=True)
                table.append([name, i, "", "coverage", *([""] * len(reference))])
                write(a.out, "trials", "parameter trial loss flags " + " ".join(reference), table)
                continue
            result = scores(candidate, a.start, a.split)
            flags = limits(candidate) + guard(reference, result, a.tolerance)
            loss = mean(result.values())
            table.append([name, i, loss, " ".join(flags), *result.values()])
            if name != "joint":
                change = parameters[name] - registry[name]["initial"]
                for key in reference:
                    diff = result[key] - reference[key]
                    sensitivity.append([name, i, change, key, diff, diff / change])
            # Rank feasible trials first. Also evaluate a failed finalist for
            # diagnosis, without ever promoting it to an accepted preset.
            rank = (bool(flags), loss, i)
            if best is None or rank < best[0]:
                best = (rank, parameters, flags, candidate)
            print(f"Trial {i} training loss {loss:.7f} warnings {flags}", flush=True)
            write(a.out, "trials", "parameter trial loss flags " + " ".join(reference), table)
            write(a.out, "sensitivity", "parameter trial perturbation metric delta slope", sensitivity)
        write(a.out, "frontier", "parameter trial loss flags " + " ".join(reference), frontier(table))
        if best is None:
            raise TrialViolation("No candidate passed the accounting and coverage checks")
        rank, params, flags, fitted = best
        # Freeze the candidate before advancing any simulation to the holdout.
        dump(a.out / "proposed.json", params)
        validation = a.out / "validation"
        final = a.out / "final"
        final_tasks = schedule(pool, final, a.seeds, a.end, a.start, params, common) if window else None
        baseline = evaluate(pool, validation, a.seeds, a.end, a.start, {}, base)
        if original != {k: v for k, v in baseline.items() if k[1] <= a.split}:
            raise ValueError("Restored baseline changed its training observations")
        rerun = evaluate(pool, final, a.seeds, a.end, a.start, params, common, pending=final_tasks)
        if fitted != {k: v for k, v in rerun.items() if k[1] <= a.split}:
            raise ValueError("Finalist did not reproduce training observations")
    return (paths(validation, a.seeds), paths(final, a.seeds), rank[2], flags)


def paths(folder, seeds):
    return [folder / str(s) / "audit.json" for s in seeds]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True, help="New directory for an isolated experiment")
    parser.add_argument("--start", type=int, default=2000, help="First affected year. Earlier years use defaults")
    parser.add_argument("--split", type=int, default=2017, help="Last training year")
    parser.add_argument("--end", type=int, default=2025)
    parser.add_argument("--parameters", nargs="+", default=["ImportResponse", "ExportResponse", "CreditShare"])
    parser.add_argument("--seeds", nargs="+", type=int, default=[2000, 42])
    parser.add_argument("--seed", type=int, default=31, help="Joint parameter sampler seed")
    parser.add_argument("--jobs", type=int, default=2)
    parser.add_argument("--trials", type=int, default=4, help="Joint trials in addition to two probes per parameter")
    parser.add_argument("--tolerance", type=float, default=.03)
    parser.add_argument("--fail-on-regression", action="store_true", help="Exit 1 on a breached regression limit")
    parser.add_argument("--before", type=Path, nargs="+")
    parser.add_argument("--reports", type=Path, nargs="+", help="Compare existing reports without searching")
    a = parser.parse_args()
    if not 2000 <= a.start <= a.split < a.end <= 2025:
        parser.error("Use 2000 <= start <= split < end <= 2025")
    if len(a.seeds) < 2 or len(set(a.seeds)) != len(a.seeds) or 2000 not in a.seeds:
        parser.error("Include seed 2000 and at least one other distinct seed")
    if not 0 <= a.tolerance <= 1 or a.jobs < 1 or a.trials < 0 or bool(a.before) != bool(a.reports):
        parser.error("Check limits, job count and paired input paths")
    a.out = a.out.resolve()
    a.out.mkdir(parents=True, exist_ok=False)
    dump(a.out / "run.json", {k: str(v) if isinstance(v, Path) else
                              [str(p) for p in v] if k in ("before", "reports") and v else v
                              for k, v in vars(a).items()})
    if a.reports:
        left, right, trial, flags = a.before, a.reports, None, []
    else:
        left, right, trial, flags = search(a)
    before, after = ([json.loads(p.read_text()) for p in group] for group in (left, right))
    if not any(r["eventSeed"] == 2000 for r in after) or any(r["calibration"] != "historical" for r in after):
        raise ValueError("Historical calibration requires seed 2000 for regression checks")
    if any(r["months"] != 12 * (a.end - 1999) for r in before + after):
        raise ValueError("Run duration differs from specified end")
    issues, periods = report(before, after, a.out, a.start, a.split, a.end, a.tolerance)
    accepted = not issues and not flags and all(new < old for _, _, old, new in periods)
    if accepted and trial is not None:
        dump(a.out / "accepted.json", json.loads((a.out / "proposed.json").read_text()))
    dump(a.out / "decision.json", dict(trial=trial, passed=accepted, limits=issues, trainingFlags=flags))
    with (a.out / "report.md").open("a") as summary:
        if trial is not None:
            summary.write(f"\nPro kontrolní období byla vybrána varianta {trial}.\n")
            summary.write("\n## Citlivost v období ladění\n\n")
            probes = list(rows(a.out / "sensitivity.csv"))
            for name in sorted({p["parameter"] for p in probes}):
                probe = max((p for p in probes if p["parameter"] == name), key=lambda p: abs(float(p["delta"])))
                summary.write(f"- {name} · změna parametru {float(probe['perturbation']):+.4g} · "
                              f"největší změna skóre {probe['metric']} {float(probe['delta']):+.6f}\n")
        summary.write("\nVarianta splnila všechna kritéria.\n" if accepted else
                      "\nVarianta nesplnila všechna kritéria. Výsledek vyžaduje další posouzení.\n")
    print(a.out / "report.md")
    if a.fail_on_regression and (issues or flags):
        raise SystemExit(1)


if __name__ == "__main__":
    main()
