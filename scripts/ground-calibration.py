"""Run paired World 2000 scenarios and verify their monthly casualty accounting."""
import argparse
import deployment
import csv
import json
from itertools import permutations
from math import prod
import os
import subprocess
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SEEDS = (2000, 42, 17, 81, 22, 95, 129, 382, 94, 678)


def cases(quick=False):
    for seed in SEEDS[:1] if quick else SEEDS:
        for a, b in (("RUS", "USA"), ("IND", "PAK")):
            yield a, b, seed, 1096
    with (ROOT / "docs/calibration/ground-reference.csv").open(encoding="utf-8") as file:
        for row in csv.DictReader(file):
            yield row["attacker"], row["defender"], 2000, int(row["days"])
    yield "ITA", "VAT", 2000, 30


def validate(data):
    strategy = data.get("Strategy") or {}
    members = strategy.get("Members", [])
    months = data.get("FrontMonths") or []
    if members and sum(m["Killed"] for m in members) != data["ServiceDeaths"]:
        raise ValueError("Inconsistent military deaths")
    if data.get("IndirectDeaths", 0) is not None and data.get("IndirectDeaths", 0) < 0:
        raise ValueError("Negative excess mortality")
    if "captured" in data and sum(m["Captured"] for m in months) != data["captured"]:
        raise ValueError("Inconsistent prisoner reports")
    if any(m.get("OccupationDeaths", 0) + m.get("MarchDeaths", 0) + m.get("NonCombatDeaths", 0) >
           m["Killed"] for m in members):
        raise ValueError("Off-front deaths exceed reported deaths")
    if len({(m["Month"], m["Battle"]) for m in months}) != len(months):
        raise ValueError("Duplicate front month")
    if any(m["Minor"] + m["Critical"] > m["Wounded"] or
           m["CrewDeaths"] + m["ShellingDeaths"] + m["DiedOfWounds"] > m["Killed"] for m in months):
        raise ValueError("Inconsistent casualty classification")
    if sum(m["Killed"] for m in months) > (data["ServiceDeaths"] or 0):
        raise ValueError("Front deaths exceed total")
    if sum(m["Killed"] for m in months) != data["groundDeaths"]:
        raise ValueError("Missing or repeated front deaths")
    if "opposedDays" in data:
        if sum(data["interruptions"].values()) + data["opposedDays"] > data["days"]:
            raise ValueError("Contact days counted more than once")
        if not (0 <= data["episodes"] <= data["opposedDays"] <= data["landDays"] and
                0 <= data["longestContact"] <= data["opposedDays"] and
                0 <= data["opposedPersonDays"] <= data["personDays"]):
            raise ValueError("Inconsistent contact duration")
        if data["opposedDays"] and not (data["episodes"] and data["lastGroundContact"] and
                                        data["longestContact"] * data["episodes"] >= data["opposedDays"]):
            raise ValueError("Missing contact episode")
    if "peakTheatre" in data:
        if not 0 <= data["expiredWithoutMandate"] <= data["interruptions"].get("Ceasefire", 0):
            raise ValueError("Invalid pause classification")
        for country, strength in data["peakTheatre"].items():
            if not 0 <= data.get("firstBeach", {}).get(country, 0) <= data["peakBeach"][country] <= data["peakGround"][country] <= strength:
                raise ValueError("Landed strength exceeds forces in theatre")
    if sum(m["PersonDays"] for m in months) != data["personDays"]:
        raise ValueError("Missing or repeated front participation")


def exposure(row):
    days = int(row["opposedDays"])
    people = int(row["opposedPersonDays"])
    if days <= 0 or people <= 0:
        return None
    return days, people / days, int(row["groundDeaths"]) / people


def explain(before, after):
    """Average over all six replacement orders to avoid privileging one factor."""
    old, new = exposure(before), exposure(after)
    if old is None or new is None:
        return [None] * 3
    effects = [0.0] * 3
    for order in permutations(range(3)):
        factors = list(old)
        for i in order:
            previous = prod(factors)
            factors[i] = new[i]
            effects[i] += (prod(factors) - previous) / 6
    change = int(after["groundDeaths"]) - int(before["groundDeaths"])
    if abs(sum(effects) - change) > 1e-5:
        raise ValueError("Unreconciled change in ground deaths")
    return [round(x, 2) for x in effects]


def compare_exposure(rows, baseline, out):
    def key(row):
        return row["a"], row["b"], int(row["seed"]), int(row["days"])

    with baseline.open(encoding="utf-8") as file:
        old = {}
        for row in csv.DictReader(file):
            if key(row) in old:
                raise ValueError(f"Duplicate baseline case {key(row)}")
            old[key(row)] = row
    result = []
    for row in rows:
        case = key(row)
        if case not in old:
            raise ValueError(f"Missing baseline case {case}")
        previous = old[case]
        pair = list(case)
        for field in ("opposedDays", "opposedPersonDays", "groundDeaths", "ServiceDeaths"):
            pair.extend((previous[field], row[field]))
        pair.extend(explain(previous, row))
        result.append(pair)
    with (out / "effects.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["a", "b", "seed", "days", "oldContact", "contact", "oldPersonDays", "personDays",
                         "oldGround", "ground", "oldMilitary", "military", "durationEffect", "strengthEffect",
                         "rateEffect"])
        writer.writerows(result)


def compare_strength(reports, out):
    """Compare scale, not fatalities. A campaign total is not an exposure denominator."""
    with (ROOT / "docs/calibration/field-strength.csv").open(encoding="utf-8") as file:
        references = list(csv.DictReader(file))
    with (out / "strength.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["a", "b", "days", "country", "metric", "low", "high", "observed", "comparison"])
        for ref in references:
            key = ref["attacker"], ref["defender"], int(ref["days"])
            country, metric = ref["country"], ref["metric"]
            peaks = reports[key].get(metric)
            peak = (peaks or {}).get(country)
            if metric == "firstBeach" and peaks is not None and country in reports[key].get("peakTheatre", {}):
                peak = peak or 0
            low = int(ref["low"])
            high = int(ref["high"]) if ref["high"] else None
            if low <= 0 or high is not None and high < low:
                raise ValueError(f"Invalid historical scope {key}")
            if peaks is None:
                status = "not recorded"
            elif peak is None:
                status = "not a participant"
            elif peak < low:
                status = "below"
            elif high is None:
                status = "at or above lower bound"
            elif peak > high:
                status = "above"
            else:
                status = "within"
            writer.writerow([*key, country, metric, low, high, peak, status])


def compare_references(rows, out):
    with (ROOT / "docs/calibration/ground-reference.csv").open(encoding="utf-8") as file:
        references = list(csv.DictReader(file))
    with (out / "comparison.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file)
        writer.writerow(["case", "measure", "reference", "model", "military", "civilian", "landDays",
                         "peakDaily", "killedPer1000PersonDays", "peace"])
        for ref in references:
            a, b = ref["attacker"], ref["defender"]
            row = next(r for r in rows if (r["a"], r["b"], r["days"], r["seed"]) ==
                       (a, b, int(ref["days"]), 2000))
            value = row["ServiceDeaths"] or 0
            if ref["measure"] == "combined":
                value += row["CivilDeaths"] or 0
            rate = round(1000 * row["groundDeaths"] / row["personDays"], 4) if row["personDays"] else ""
            writer.writerow([ref["case"], ref["measure"], ref["reference"], value, row["ServiceDeaths"],
                             row["CivilDeaths"], row["landDays"], row["peakDaily"], rate, row["PeaceOn"]])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    selection = parser.add_mutually_exclusive_group()
    selection.add_argument("--joint-seeds", type=int, nargs="+", help="Only run the RUS + CHN vs USA scenario")
    selection.add_argument("--quick", action="store_true", help="Use one paired seed plus every reference case")
    parser.add_argument("--jobs", type=int, default=2)
    parser.add_argument("--out", type=Path, default=ROOT / ".local/ground-calibration")
    parser.add_argument("--baseline", type=Path, help="Compare ground exposure with a previous summary.csv")
    parser.add_argument("--resume", action="store_true", help="Reuse reports only for an unchanged build")
    args = parser.parse_args()
    if args.joint_seeds and len(set(args.joint_seeds)) != len(args.joint_seeds):
        parser.error("Choose distinct seeds")
    if args.baseline and args.baseline.resolve() == (args.out / "summary.csv").resolve():
        parser.error("Use a separate output directory to preserve the baseline")
    args.out.mkdir(exist_ok=True, parents=True)
    cli = ROOT / "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll"

    def run(case):
        a, b, seed, days = case
        target = args.out / f"{a}-{b}-{seed}-{days}.json"
        if args.resume and target.exists():
            data = json.loads(target.read_text(encoding="utf-8"))
        else:
            result = subprocess.run(
                ["dotnet", str(cli), "front-audit", "data/scenarios/00-world.json", str(days), str(seed),
                 "--losses", a, b], cwd=ROOT, check=True, stdout=subprocess.PIPE,
                env={**os.environ, "DOTNET_PROCESSOR_COUNT": "1"})
            data = json.loads(result.stdout)
            target.write_bytes(result.stdout)
        validate(data)
        print(target.stem, data["ServiceDeaths"], data["groundDeaths"], flush=True)
        row = {key: data[key] for key in ("a", "b", "seed", "days", "through", "PeaceOn", "combatDays",
                "landDays", "contacts", "simultaneousDays", "lowIntensity", "offensiveDays", "peakDaily",
                "personDays", "groundDeaths", "ServiceDeaths", "CivilDeaths")}
        for key in ("IndirectDeaths", "captured", "opposedDays", "opposedPersonDays", "episodes", "longestContact", "lastGroundContact",
                    "Injured", "AirDays", "MaritimeDays", "LandingDays", "firstMarch", "firstAirlift",
                    "firstSealift", "peakAirlift", "peakSealift", "peakViaHub", "peakViaAlly", "reinforcements", "reinforcementColumns"):
            row[key] = data.get(key)
        strategy = data.get("Strategy") or {}
        members = strategy.get("Members", [])
        row["frozenSince"] = strategy.get("FrozenSince")
        # A pause can have several reasons on different fronts. The engine
        # reports one reason per day. Preserve unfamiliar reasons as "other".
        if "interruptions" in data:
            pauses = data["interruptions"].copy()
            for field, reason in (("noFrontDays", "No open front"), ("ceasefireDays", "Ceasefire"),
                                  ("noForcesDays", "One side lacks available participation"),
                                  ("silentDays", "Unopposed or silent")):
                row[field] = pauses.pop(reason, 0)
            row["otherPauseDays"] = sum(pauses.values())
        # Branch and cause are different dimensions. Do not sum them.
        for field in ("NavyDeaths", "TransportDeaths", "NonCombatDeaths", "OccupationDeaths", "MarchDeaths"):
            row[field] = sum(m[field] for m in members) if members and all(field in m for m in members) else None
        # Injured also includes civilian cases. Retain the full coalition roster,
        # since previous participants still count towards the final toll.
        row["militaryWounded"] = sum(m["Wounded"] for m in members) if members else None
        for key, country in (("attacker", a), ("defender", b)):
            row[key + "Deaths"] = sum(m["Killed"] for m in members if m["Country"] == country) if members else None
            row[key + "SideDeaths"] = sum(m["Killed"] for m in members if m["Side"] == country) if members else None
        fields = ("peakTheatre", "peakGround", "peakBeach", "peakReserve", "firstBeach")
        for field in fields:
            for side, country in (("A", a), ("B", b)):
                row[field + side] = data.get(field, {}).get(country)
        row["expiredWithoutMandate"] = data.get("expiredWithoutMandate")
        return row, {k: data[k] for k in fields if k in data}

    runs = (("RUS", "USA", seed, 1096) for seed in args.joint_seeds) if args.joint_seeds else cases(args.quick)
    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(run, runs))
    rows = [r for r, _ in results]
    deployment.export((json.loads((args.out / f"{r['a']}-{r['b']}-{r['seed']}-{r['days']}.json").read_text(
        encoding="utf-8")) for r in rows), args.out)
    if args.baseline:
        compare_exposure(rows, args.baseline, args.out)
    with (args.out / "summary.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)
    if not args.joint_seeds:
        compare_references(rows, args.out)
        compare_strength({(r["a"], r["b"], r["days"]): peaks for r, peaks in results if r["seed"] == 2000},
                         args.out)


if __name__ == "__main__":
    main()
