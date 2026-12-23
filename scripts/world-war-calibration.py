"""Check World 2000 campaigns using production daily advances and the front-audit ledger."""
import argparse
import csv
from concurrent.futures import ThreadPoolExecutor
from importlib import import_module
import json
import math
from pathlib import Path

air = import_module("air-campaign-calibration")
SEEDS = (17, 42, 73)
CASES = ([(a, b, 17, 120) for a, b in air.WARS] +
         [("RUS", "USA", seed, 780) for seed in SEEDS] + [("ARG", "GBR", 17, 780)] +
         [(a, "SRB", seed, 78) for a in ("USA", "ITA") for seed in SEEDS] +
         [("ARG", "GBR", seed, 74) for seed in SEEDS] +
         [("CHN", "TWN", seed, 240) for seed in SEEDS])


def verify_capacity(data):
    members = {data["a"], data["b"]}
    members.update(m["Country"] for m in (data["Strategy"] or {}).get("Members", []))
    capacity = {}
    for country in data["warCapacity"]:
        book = country["Sustainment"]
        code = country["CountryId"]
        if code in capacity or book["On"] != data["through"]:
            raise ValueError(f"{code} duplicate or incomplete ledger")
        capacity[code] = book
        for key, target in book["Target"].items():
            if not (0 <= book["Stock"][key] <= target and book["Used"][key] >= 0 and
                    book["Production"][key] >= -1e-8):
                raise ValueError(f"{code} invalid {key} balance")
        if not math.isclose(sum(c["Share"] for c in book["Courses"]), book["PilotPipeline"], abs_tol=1e-9):
            raise ValueError(f"{code} pilot training mismatch")
        if not 0 <= book["Pilots"] <= 1 or not 0 <= book["Alert"] <= 3 or any(
                book[k] < 0 for k in ("PersonnelAbroad", "Volunteers", "InTraining", "ReserveKits", "RestrictedKits")):
            raise ValueError(f"{code} invalid staffing or reserves")
        if capacity_day := book.get("Capacity"):
            for name, total in (("Magazine", book["Stock"]["Shells"]), ("Expended", book["Used"]["Shells"])):
                bins = [capacity_day[name][k] for k in ("Tank", "Tube", "Rocket")]
                if min(bins) < 0 or not math.isclose(sum(bins), total, abs_tol=1e-7):
                    raise ValueError(f"{code} ammunition breakdown mismatch")
            if not 0 <= capacity_day["Engaged"] <= capacity_day["Deployed"]:
                raise ValueError(f"{code} more personnel in contact than deployed")
            if any(o["Due"] <= book["On"] or o["Units"] <= 0 for o in capacity_day["Orders"]):
                raise ValueError(f"{code} invalid outstanding order")
        for port in (country.get("Approaches") or {}).get("Ports") or []:
            if not 0 <= port["Lost"] <= port["MerchantTons"]:
                raise ValueError(f"{code} shipping loss exceeds capacity")
    if not {data["a"], data["b"]}.issubset(capacity):
        raise ValueError("Missing principal's supply ledger")
    for code, book in capacity.items():
        missions = (data.get("assistance") or {}).get("Missions", [])
        if (sum(m["Volunteers"] for m in missions if m["Donor"] == code) != book["PersonnelAbroad"] or
                sum(m["Volunteers"] for m in missions if m["Recipient"] == code and m["Delivered"]) != book["Volunteers"] or
                sum(m["Trainees"] for m in missions if m["Recipient"] == code) != book["InTraining"]):
            raise ValueError(f"{code} foreign personnel mismatch")
    return [book for code, book in capacity.items() if code in members]


def report(data, baseline=None):
    row = air.summary(data, True)
    air.regional_summary(data)
    if baseline:
        air.summary(baseline, True)
        air.regional_summary(baseline)
    ledgers = verify_capacity(data)
    events = data["operationalEvents"]
    shells = [b["Stock"]["Shells"] / b["Target"]["Shells"] for b in ledgers if b["Target"]["Shells"]]
    return dict(attacker=data["a"], defender=data["b"], seed=data["seed"], horizon=data["days"],
                elapsed=row["elapsed_days"], peace=data["PeaceOn"], before_peace=(baseline or {}).get("PeaceOn"),
                before_deaths=(baseline or {}).get("ServiceDeaths"), deaths=data["ServiceDeaths"],
                civilian_deaths=data["CivilDeaths"], ground_days=data["opposedDays"],
                peak_fronts=data["regional"]["peakActive"], peak_engaged=data["peakDaily"],
                before_ground_days=(baseline or {}).get("opposedDays"),
                before_person_days=(baseline or {}).get("opposedPersonDays"),
                person_days=data["opposedPersonDays"], ground_deaths=data["groundDeaths"],
                before_sorties=(baseline or {}).get("airCampaign", {}).get("strikeSorties"),
                strikes=row["strike_sorties"], foreign_base_sorties=data["airCampaign"]["stagedSorties"],
                strike_losses=row["aircraft_in_flight"], sea_days=row["sea_contact_days"],
                ships_sunk=row["ships_sunk"], sub_patrol_losses=events.get("Submarine intercepted/Vessel lost", 0),
                sub_patrol_damaged=events.get("Submarine intercepted/Vessel withdrawn for repairs", 0),
                merchant_tons=sum(b["MerchantTonsLost"] for b in ledgers),
                low_supply_country_days=sum(data["lowStockDays"].values()),
                min_shell_pct=round(100 * min(shells), 2) if shells else None,
                deliveries=events.get("arms_delivery", 0), alerts=events.get("nuclear_alert", 0),
                separate_peace=events.get("separate_armistice", 0), assurances=events.get("peace_guarantee", 0),
                mutinies=events.get("unit_mutiny", 0), incidents=events.get("border_incident", 0))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--reports", type=Path, help="Read an existing complete set instead of running the CLI")
    parser.add_argument("--baseline", type=Path, action="append", default=[], help="Optional earlier JSON reports")
    parser.add_argument("--out", type=Path, default=air.ROOT / "docs/calibration/world-war.csv")
    parser.add_argument("--jobs", type=int, default=2)
    args = parser.parse_args()

    def evaluate(case):
        a, b, seed, days = case
        name = f"{a}{b}-{seed}-{days}.json"
        data = json.loads((args.reports / name).read_bytes()) if args.reports else air.run(*case)
        old = next((json.loads((d / name).read_bytes()) for d in args.baseline if (d / name).exists()), None)
        for record in (data, old):
            if record and ((record["a"], record["b"], record["seed"], record["days"]) != case or
                           record["airYear"] != 2000):
                raise ValueError(f"{name} scenario mismatch")
        try:
            return report(data, old)
        except ValueError as exc:
            raise ValueError(f"{name} {exc}") from exc

    with ThreadPoolExecutor(args.jobs) as executor:
        rows = list(executor.map(evaluate, CASES))
    with args.out.open("w", encoding="utf-8", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
    print(f"Verified {len(rows)} full-world campaigns")


if __name__ == "__main__":
    main()
