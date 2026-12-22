"""Cross-conflict calibration of reduced daily campaigns. Requires the Release CLI."""
import argparse
import csv
import io
import json
import math
import statistics
import subprocess
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "docs/calibration"
CLI = ROOT / "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll"


def read(name):
    with (DATA / name).open(encoding="utf-8") as file:
        return list(csv.DictReader(file))


def write(folder, name, rows):
    with (folder / f"historical-{name}.csv").open("w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


def validate_inputs(cases):
    reference = {r["case"] for r in read("ground-reference.csv")}
    if len(cases) != len(reference) or {r["case"] for r in cases} != reference:
        raise ValueError("Each historical conflict needs one unique opening state")
    if {r["holdout"] for r in cases} != {"0", "1"}:
        raise ValueError("Training and control groups must both be present")
    for row in cases:
        observed = [row.get(k) for k in ("observationA", "counterA", "observationB", "counterB")]
        if any(observed) and (not row.get("airSource") or not all(v and 0 <= float(v) <= 1 for v in observed)):
            raise ValueError("Incomplete or invalid observation and countermeasure profile")
        sides = row["participants"].split(" | ")
        countries = set()
        if len(sides) != 2 or not all(s.strip() for s in sides):
            raise ValueError("Each theatre needs two sides")
        for side in sides:
            for entry in side.split():
                fields = entry.split("/")
                if len(fields) not in (12, 13) or fields[0] in countries:
                    raise ValueError("Invalid or duplicate participant")
                countries.add(fields[0])
                if int(fields[1]) <= 0 or int(fields[3]) < 0 or fields[4] not in ("0", "1") or \
                        int(fields[5]) < 0 or int(fields[11]) < 0 or (len(fields) == 13 and int(fields[12]) <= 0) or \
                        any(not 0 < float(fields[i]) <= 1 for i in [2, 6, 7, 8, 9, 10]):
                    raise ValueError("Invalid strength or readiness")


def verify_opening(cases, archive):
    """Check the preceding year's military personnel without redistributing the NMC dataset."""
    with zipfile.ZipFile(archive) as source:
        abridged = source.read("NMCv7/NMC-v7-abridged.zip")
    with zipfile.ZipFile(io.BytesIO(abridged)) as records:
        reader = csv.DictReader(io.StringIO(records.read("NMC-70-abridged.csv").decode("utf-8")))
        troops = {(r["stateabb"], int(r["year"])): int(r["milper"]) for r in reader}
    codes = {"GBR": "UKG", "GEO": "GRG", "KWT": "KUW"}
    for case in cases:
        for unit in case["participants"].replace("|", " ").split():
            country, strength, *_ = unit.split("/")
            key = codes.get(country, country), int(case["start"][:4]) - 1
            if troops.get(key) != int(strength):
                raise ValueError(f"NMC personnel mismatch for {key}")


def run(cases, seeds, tuning=None):
    rows = []
    for c in cases:
        rows.append(dict(Name=c["case"], Start=c["start"], Objective=c["objective"],
                         Distance=float(c["km"]), Width=float(c["width"]), Tempo=float(c["tempo"]),
                         Works=float(c["works"]), Importance=float(c["importance"]),
                         Density=float(c["civiliansPerKm"]), Participants=c["participants"],
                         ObservationA=float(c.get("observationA") or 0), CounterA=float(c.get("counterA") or 0),
                         ObservationB=float(c.get("observationB") or 0), CounterB=float(c.get("counterB") or 0),
                         Seeds=seeds, Monthly=True, Tuning=tuning))
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "theatres.jsonl"
        path.write_text("".join(json.dumps(r) + "\n" for r in rows), encoding="utf-8")
        output = subprocess.check_output(["dotnet", str(CLI), "front-audit", "--historical", str(path)], cwd=ROOT)
    result = [json.loads(line) for line in output.splitlines()]
    assert len(result) == len(cases) * seeds
    assert all(0 <= r["active"] <= r["days"] and 0 <= r["hours"] <= 24*r["active"] for r in result)
    if any(not 0 <= r["airDays"] <= r["days"] - r["active"] or
           not 0 <= r["airDeaths"] <= r["killed"] for r in result):
        raise ValueError("Inconsistent preparatory air campaign")
    return result


def compare(cases, simulations, audit=False):
    records = {r["case"]: r for r in read("ground-reference.csv")}
    for case in cases:
        name = case["case"]
        runs = [r for r in simulations if r["Name"] == name]
        target = records[name]
        pair = target["attacker"] + target["defender"]

        def metric(key, values, low=None, high=None, tolerance=.35):
            median = statistics.median(values)
            lo, hi = statistics.quantiles(values, n=10, method="inclusive")[::8]
            error = ""
            if low is not None:
                nearest = max(low, median) if high is None else min(max(low, median), high)
                error = round(100 * (median / nearest - 1), 2)
            return dict(case=name, holdout=case["holdout"], seeds=len(runs), metric=key,
                        low=low or "", high=high or "", p10=round(lo, 1), median=round(median, 1),
                        p90=round(hi, 1), errorPct=error,
                        passes="" if error == "" else int(abs(error) <= 100*tolerance),
                        censored=sum(r["censored"] for r in runs) if key == "days" else "")

        duration = {"AZEARM": 44, "RUSGEO": 5, "RUSUKR": 1042}.get(pair, int(target["days"]))
        yield metric("days", [r["days"] for r in runs], duration, None if pair == "RUSUKR" else duration, .3)
        checks = [r for r in read("campaign-checks.csv") if r["case"] == name] if audit else []
        for key in ["active", "peakEngaged", "hours", "airDays", "airDeaths", "wounded", "civilians"]:
            if not any(r["metric"] == key for r in checks):
                yield metric(key, [r[key] for r in runs])
        for check in checks:
            key = check["metric"]
            if key.endswith("/peak"):
                values = [r["peak"][key[:3]] for r in runs]
            else:
                values = [r["killed" if key == "alternativeMilitary" else key] for r in runs]
            yield metric(key, values, int(check["low"]), int(check["high"]) if check["high"] else None,
                         float(check["tolerance"]))
        combined = target["measure"] == "combined"
        deaths = [r["killed"] + (r["civilians"] if combined else 0) for r in runs]
        yield metric(target["measure"], deaths, int(target["reference"]), int(target["reference"]))
        for obs in read("field-strength.csv"):
            if obs["attacker"] + obs["defender"] != pair:
                continue
            country = obs["country"]
            month = {"ARGGBR": "1982-04", "USAIRQ": "2003-03", "RUSUKR": "2022-02"}.get(pair)
            if obs["metric"] == "firstBeach":
                key, values = "firstLanding", [r["beach"] for r in runs]
            elif pair == "IRQKWT" and country == "USA":
                # Desert Shield initial build-up. Calendar month unspecified.
                key, values = "initialAugOct", [max(r["months"].get("USA-1990-" + m, 0)
                                                 for m in ("08", "09", "10")) for r in runs]
            elif month:
                key = month
                values = [r["months"].get(country + "-" + month, 0) for r in runs]
            else:
                key, values = "peak", [r["peak"].get(country, 0) for r in runs]
            yield metric(country + "/" + key, values, int(obs["low"]), int(obs["high"]) if obs["high"] else None, .25)


def score(rows):
    # Equal weight per case. Deployment observations share one weight per case.
    errors = {}
    for r in rows:
        if r["holdout"] != "0":
            raise ValueError("Withheld conflict in tuning sample")
        if r["errorPct"] == "":
            continue
        key = "force" if "/" in r["metric"] else r["metric"]
        value = abs(math.log(max(.01, 1 + r["errorPct"]/100)))
        errors.setdefault(r["case"], {}).setdefault(key, []).append(value)
    return statistics.mean(statistics.mean(statistics.mean(v) for v in group.values()) for group in errors.values())


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--fit", action="store_true")
    parser.add_argument("--confirm", action="store_true",
                        help="compare the fit against live defaults on 30 training seeds before adoption")
    parser.add_argument("--replicate", action="store_true",
                        help="report seeds 31–60 and 61–90 separately, without fitting to these runs")
    parser.add_argument("--nmc", type=Path, help="Optional original COW NMCv7.zip for opening personnel check")
    args = parser.parse_args()
    if args.confirm and not args.fit:
        parser.error("--confirm requires --fit")
    args.out.mkdir(exist_ok=True, parents=True)
    cases = read("campaign-input.csv")
    validate_inputs(cases)
    if args.nmc:
        verify_opening(cases, args.nmc)
    train = [c for c in cases if c["holdout"] == "0"]
    tuning = None
    if args.fit:
        tuning = dict(Freight=1., Frontage=1., Persistence=1., Combat=1.)
        history = []
        for key in tuning:
            trials = []
            for value in (1., .85, 1.15, .7, 1.3):
                candidate = {**tuning, key: value}
                error = score(compare(train, run(train, 6, candidate)))
                trials.append((error, candidate))
                history.append(dict(step=key, **candidate, error=round(error, 6)))
            tuning = min(trials, key=lambda x: x[0])[1]
        write(args.out, "fit", history)
        if args.confirm:
            confirmation = []
            for name, candidate in (("current", None), ("candidate", tuning)):
                runs = run(train, 30, candidate)
                confirmation.append(dict(model=name, **runs[0]["tuning"], error=score(compare(train, runs))))
            write(args.out, "confirmation", confirmation)
            if confirmation[0]["error"] <= confirmation[1]["error"]:
                tuning = None
    all_rows = run(cases, 90 if args.replicate else 30, tuning)
    rows = [r for r in all_rows if r["seed"] <= 30]
    if args.replicate:
        for name, start in (("replication", 31), ("verification", 61)):
            replicate = [r for r in all_rows if start <= r["seed"] < start + 30]
            write(args.out, name, list(compare(cases, replicate, audit=True)))
    print(rows[0]["tuning"])
    result = list(compare(cases, rows, audit=True))
    baseline = run(cases, 30, dict(Freight=1., Frontage=1., Persistence=1., Combat=1.))
    for after, before in zip(result, compare(cases, baseline, audit=True), strict=True):
        assert (after["case"], after["metric"]) == (before["case"], before["metric"])
        after["baselineMedian"] = before["median"]
        after["baselineErrorPct"] = before["errorPct"]
    write(args.out, "distribution", result)
    monthly = []
    for c in cases:
        group = [r for r in rows if r["Name"] == c["case"]]
        for key in sorted(set().union(*(r["months"] for r in group))):
            values = [r["months"][key] for r in group if key in r["months"]]
            monthly.append(dict(case=c["case"], country=key[:3], month=key[4:],
                                samples=len(values), median=statistics.median(values)))
    write(args.out, "monthly", monthly)
    for r in result:
        if r["errorPct"] != "":
            print(r["case"], r["metric"], r["median"], r["errorPct"])


if __name__ == "__main__":
    main()
