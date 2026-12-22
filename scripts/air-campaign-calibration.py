"""Reproduce the military aviation regression matrix with compact audit summaries."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import csv
from datetime import date
import gzip
from importlib import import_module
import json
import math
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
CASES = (("RUS", "UKR", 17), ("RUS", "USA", 17), ("CHN", "TWN", 17),
         ("CHN", "TWN", 42), ("CHN", "TWN", 73))


WARS = (("RUS", "UKR"), ("CHN", "TWN"), ("RUS", "USA"), ("IND", "PAK"), ("ISR", "IRN"),
        ("PRK", "KOR"), ("ETH", "ERI"), ("ARG", "GBR"), ("ITA", "VAT"))


def cases(series):
    if series == "coalition":
        return [("RUS", "USA", seed, 1827, 2000) for seed in (17, 42, 73)]
    if series == "wars":
        return [(a, b, seed, 1827, 2000) for a, b in WARS for seed in (17, 42, 73)]
    if series == "modern":
        return [(a, b, 17, 1827, 2025) for a, b in WARS]
    if series == "technology":
        return [(a, b, 17, 180, year) for a, b in WARS for year in (2000, 2010, 2025)]
    return [(a, b, seed, 180, 2000) for a, b, seed in CASES]


def run(a, b, seed, days=180, year=2000):
    command = ["dotnet", "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll",
               "front-audit", "data/scenarios/00-world.json", str(days), str(seed),
               "--losses", a, b, "--air-year", str(year)]
    return json.loads(subprocess.check_output(command, cwd=ROOT, env={**os.environ, "DOTNET_PROCESSOR_COUNT": "1"}))


def summary(data, extended=False):
    campaign = data["airCampaign"]
    targets = campaign["targets"]
    platforms = campaign["platforms"]
    if campaign["targeted"] != sum(t["raids"] for t in targets.values()) or (
            campaign["targeted"] != sum(platforms.values())):
        raise ValueError("Mission totals disagree")
    if platforms.get("ArmedDrone", 0) and data.get("airYear", 2000) == 2000 and data["through"] < "2001-10-07":
        raise ValueError("Armed drone before its introduction")
    if campaign["hits"] != sum(t["hits"] for t in targets.values()):
        raise ValueError("Unattributed impacts")
    if campaign["directDeaths"] != sum(t["killed"] for t in targets.values()) or (
            campaign["directDeaths"] > (data["ServiceDeaths"] or 0)):
        raise ValueError("Inconsistent immediate deaths")
    if sum(campaign["equipment"].values()) != sum(t["vehicles"] for t in targets.values()):
        raise ValueError("Unattributed losses")
    if not extended and data["seed"] == 17:
        required = {"TWN": ("Fleet", "Transport", "Landing", "Convoy"),
                    "UKR": ("FieldArmy", "Column"), "USA": ("Transport", "Convoy")}
        if any(not targets.get(k, {}).get("raids") for k in required[data["b"]]):
            raise ValueError("Regression in mission coverage")
        if data["b"] == "TWN" and not (data["AirDays"] and data["MaritimeDays"]):
            raise ValueError("Missing simultaneous expeditionary activity")
        if data["b"] == "USA" and targets["Convoy"]["supplies"] <= 0:
            raise ValueError("No offshore cargo debit in the coalition regression")

    def count(*names):
        return sum(targets.get(k, {}).get("raids", 0) for k in names)

    row = dict(attacker=data["a"], defender=data["b"], seed=data["seed"], through=data["through"],
                ground_days=data["opposedDays"], air_raids=data["airRaids"], missile_raids=data["navalMissiles"],
                strike_sorties=campaign["strikeSorties"], escorts=campaign["escorts"],
                targeted=campaign["targeted"], airfield_port=count("Airfield", "Port"),
                shipping=count("Fleet", "Transport", "Convoy"), land=count("FieldArmy", "Column", "Assembly", "Landing"),
                logistics=count("Depot", "Pier", "TransportLink"), shared=campaign["shared"],
                direct_deaths=campaign["directDeaths"], aircraft_in_flight=campaign["flyingLosses"],
                aircraft_on_ground=campaign["groundedLosses"], destroyed_land_equipment=sum(campaign["equipment"].values()),
                supply_tons_lost=round(sum(t["supplies"] for t in targets.values()), 1))

    if extended:
        import_module("ground-calibration").validate(data)
        start = date(2000, 1, 1)
        end = date.fromisoformat(data["PeaceOn"] or data["through"])
        elapsed = (end - start).days
        observed = (date.fromisoformat(data["through"]) - start).days
        expected = min(data["days"], elapsed + 7) if data["PeaceOn"] else data["days"]
        if observed != expected or not 0 <= elapsed <= observed:
            raise ValueError("Incomplete campaign")
        if not max(data["strikeDays"], data["opposedDays"]) <= (data["combatDays"] or 0) <= elapsed:
            raise ValueError("Inconsistent combat timeline")
        members = {m["Country"]: m for m in (data["Strategy"] or {}).get("Members", [])}
        if data["b"] == "USA" and members.get("CHN", {}).get("Side") != "RUS":
            raise ValueError("Missing joint declaration")
        if not 0 <= (data.get("SeaContactDays") or 0) <= elapsed:
            raise ValueError("Inconsistent maritime timeline")
        if any(not 0 <= m.get("NavyDeaths", 0) <= m["Killed"] or
               min(m.get("ShipsSunk", 0), m.get("ShipsDamaged", 0)) < 0 for m in members.values()):
            raise ValueError("Inconsistent naval losses")
        leader = members.get(data["a"], {})
        goal = leader.get("Primary", {})
        convoy = targets.get("Convoy", {})
        if convoy.get("hits", 0) and not convoy.get("supplies", 0):
            raise ValueError("Convoy hits without any recorded cargo losses")
        row.update(air_year=data["airYear"], elapsed_days=elapsed,
                   peace=data["PeaceOn"], terms=(data["Agreement"] or {}).get("Terms"),
                   frozen_since=(data["Strategy"] or {}).get("FrozenSince"),
                   attacker_goal=goal.get("Goal"), attacker_progress=goal.get("Progress"),
                   attacker_position=leader.get("Position"), attacker_exhaustion=leader.get("Exhaustion"),
                   combat_days=data["combatDays"], strike_days=data["strikeDays"], longest_contact=data["longestContact"],
                   opposed_person_days=data["opposedPersonDays"],
                   peak_engaged=data["peakDaily"], service_deaths=data["ServiceDeaths"], civil_deaths=data["CivilDeaths"],
                   wounded=data.get("Injured"), captured=data.get("captured"), indirect_deaths=data.get("IndirectDeaths"),
                   ground_deaths=data["groundDeaths"], supply=data["supply"], reinforcements=data["reinforcements"],
                   simultaneous_days=data.get("simultaneousDays"), cutoff_front_days=data.get("blockedDays"),
                   pocket_front_days=data.get("pocketDays"), maritime_days=data.get("MaritimeDays"),
                   air_days=data.get("AirDays"), landing_days=data.get("LandingDays"),
                   sea_contact_days=data.get("SeaContactDays"),
                   navy_deaths=sum(m.get("NavyDeaths", 0) for m in members.values()) if members else None,
                   ships_sunk=sum(m.get("ShipsSunk", 0) for m in members.values()) if members else None,
                   ships_damaged=sum(m.get("ShipsDamaged", 0) for m in members.values()) if members else None,
                   first_airlift=data["firstAirlift"], first_sealift=data["firstSealift"],
                   peak_airlift=data["peakAirlift"], peak_sealift=data["peakSealift"],
                   convoy_raids=count("Convoy"), convoy_hits=convoy.get("hits", 0),
                   convoy_tons_lost=round(convoy.get("supplies", 0), 2), transport_raids=count("Transport"),
                   fleet_raids=count("Fleet"), anti_ship=platforms.get("AntiShip", 0),
                   armed_drone=platforms.get("ArmedDrone", 0), loitering=platforms.get("Loitering", 0))
    return row


def regional_summary(data):
    report = data["regional"]
    days = report["frontDays"]
    if len({d["Date"] for d in days}) != len(days):
        raise ValueError("Duplicate operational day")
    for day in days:
        fronts = day["fronts"]
        lanes = set()
        fighting = set()
        for front in fronts:
            segments = front["Sections"]
            if front["Active"] != any(s["Hours"] > 0 for s in segments):
                raise ValueError("Contact without sector hours")
            for s in segments:
                key = (s["Battle"], s["Lane"])
                if key in lanes or min(s["A"], s["B"], s["Km"], s["Hours"]) < 0:
                    raise ValueError("Invalid or repeated sector")
                lanes.add(key)
                if s["Hours"] > 0:
                    fighting.add(s["Battle"])
            people = sum(s["A"] + s["B"] for s in segments)
            km = sum(s["Km"] for s in segments)
            if not math.isclose(front["Km"], km) or not math.isclose(front["Density"], people / max(.01, km)):
                raise ValueError("Front length or density mismatch")
        if (len(fighting) != day["opposedRegions"] or len(fronts) != day["active"] + day["inactive"] or
                day["active"] != sum(f["Active"] for f in fronts) or
                not math.isclose(day["km"], sum(f["Km"] for f in fronts))):
            raise ValueError("Front count mismatch")

    def peak(field):
        return max((day[field] for day in days), default=0)

    if (sum(d["active"] > 0 for d in days) != data["opposedDays"] or
            peak("active") != report["peakActive"] or peak("inactive") != report["peakInactive"] or
            peak("opposedRegions") != report["peakOpposedRegions"] or
            sum(d["active"] > 1 for d in days) != report["simultaneousActive"] or
            sum(d["opposedRegions"] > 1 for d in days) != report["multiRegionDays"] or
            peak("landings") != report["peakLandings"] or
            sum(d["landings"] > 1 for d in days) != report["parallelLandingDays"] or
            max((len(d["sea"]) for d in days), default=0) != report["peakSea"]):
        raise ValueError("Operational timeline mismatch")
    return dict(peak_active=peak("active"), peak_inactive=peak("inactive"),
                parallel_days=report["simultaneousActive"], peak_opposed_regions=peak("opposedRegions"),
                parallel_region_days=report["multiRegionDays"], peak_length_km=round(peak("km"), 1),
                peak_landings=peak("landings"), parallel_landing_days=report["parallelLandingDays"],
                peak_sea=report["peakSea"], peak_air=max((len(d.get("theatres", [])) for d in report["air"]), default=0),
                peak_air_regions=max((len(d["regions"]) for d in report["air"]), default=0))


def expedition_summary(data, name):
    members = data["Strategy"]["Members"]
    if sum(m["Killed"] for m in members) != data["ServiceDeaths"]:
        raise ValueError(f"National deaths do not reconcile in {name}")
    battles = data["regions"]
    if len({battle["Id"] for battle in battles}) != len(battles):
        raise ValueError(f"Duplicate battle in {name}")
    orders = {}
    for entry in data["deployment"]:
        if entry["MovementUsed"] > entry["MovementCapacity"]:
            raise ValueError(f"Overbooked transport in {name} on {entry['Date']}")
        if entry.get("operationPlan"):
            orders.setdefault(entry["Date"], {})[entry["country"]] = entry["operationPlan"]["Coast"]
    return dict(peak_fronts=data["peakFronts"], last_ground_contact=data["lastGroundContact"],
               distinct_coast_days=sum(len(set(sites.values())) > 1 for sites in orders.values()),
               reopened_regions=len(battles) - len({b["RegionId"] for b in battles}),
               air_reinforcements=data["airReinforcements"], sea_reinforcements=data["seaReinforcements"],
               regions="|".join(b["RegionId"] for b in battles),
               **(regional_summary(data) if data.get("regional") else {}))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--series", choices=("short", "wars", "technology", "modern", "coalition"), default="short")
    parser.add_argument("--jobs", type=int, default=1)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--reports", type=Path, help="read saved audit reports")
    source.add_argument("--save", type=Path, help="save compressed audit reports")
    args = parser.parse_args()
    if args.save:
        args.save.mkdir(exist_ok=True, parents=True)

    def evaluate(case):
        a, b, seed, days, year = case
        name = f"{a}-{b}-{seed}-{days}-{year}.json.gz"
        if args.reports:
            report = args.reports / name
            if args.series == "short" and not report.exists():
                data = json.loads((args.reports / f"{a}-{b}-{seed}.json").read_text(encoding="utf-8"))
            else:
                with gzip.open(report, "rt", encoding="utf-8") as file:
                    data = json.load(file)
        else:
            data = run(*case)
            if args.save:
                with gzip.open(args.save / name, "wt", encoding="utf-8") as file:
                    json.dump(data, file)
        if (data["a"], data["b"], data["seed"], data["days"], data.get("airYear", 2000)) != case:
            raise ValueError(f"Case mismatch in {name}")
        row = summary(data, args.series != "short")
        if args.series == "coalition":
            row.update(expedition_summary(data, name))
        return row

    with ThreadPoolExecutor(args.jobs) as pool:
        rows = list(pool.map(evaluate, cases(args.series)))
    writer = csv.DictWriter(sys.stdout, fieldnames=rows[0].keys(), lineterminator="\n")
    writer.writeheader()
    writer.writerows(rows)


if __name__ == "__main__":
    main()
