"""Audit World 2000 force allocation using daily rosters in front-audit JSON."""
import csv
from collections import Counter, defaultdict
from datetime import date
from pathlib import Path
from statistics import mean

# Historical observations are sparse. Index the source windows by month of
# conflict. Keep opening deployments distinct from totals across a campaign.
OBSERVATIONS = {
    ("ARG", "GBR", 83, "ARG"): (2, "ground"),
    ("ARG", "GBR", 83, "GBR"): (3, "firstBeach"),
    ("USA", "IRQ", 45, "USA"): (1, "theatre"),
    ("USA", "IRQ", 45, "GBR"): (1, "theatre"),
    ("IRQ", "KWT", 253, "USA"): (1, "theatre"),
    ("RUS", "UKR", 1096, "RUS"): (1, "theatre"),
}
ROLES = ("Waiting", "Travelling", "Front", "Second", "Reserve", "Rear")
COUNTS = ("ActivePersonnel", "Requested", "Allocated", "Assigned", *ROLES,
          "MovementCapacity", "MovementUsed", "unused", "theatre", "ground")


def by_month(data, references):
    months = defaultdict(list)
    first = {}
    seen = set()
    for day in data.get("deployment", []):
        country = day["country"]
        key = country, day["Date"]
        if key in seen or min(day[k] for k in COUNTS) < 0:
            raise ValueError(f"Invalid deployment day {key}")
        seen.add(key)
        if day["MovementUsed"] + day["unused"] != day["MovementCapacity"]:
            raise ValueError(f"Movement capacity exceeded {key}")
        if sum(day[k] for k in ROLES) != day["Assigned"] or day["Allocated"] > day["Requested"]:
            raise ValueError(f"Inconsistent roster {key}")
        if day["beach"]:
            first.setdefault(country, day)
        when = date.fromisoformat(day["Date"])
        month = (when.year - 2000) * 12 + when.month
        months[country, month].append(day)
    for (country, month), days in sorted(months.items()):
        key = data["a"], data["b"], data["days"], country
        obs, metric = OBSERVATIONS.get(key, (0, None))
        source = references.get(key) if month == obs else None
        observed = None
        if source:
            if metric == "firstBeach":
                observed = first[country]["beach"] if first.get(country) in days else None
            else:
                observed = max(d[metric] for d in days)
        def causes(field):
            return "|".join(f"{cause}={count}" for cause, count in sorted(
                Counter(d[field] for d in days if d[field]).items()))
        yield dict(a=data["a"], b=data["b"], days=data["days"], seed=data["seed"],
                   country=country, month=month, samples=len(days), scale=days[-1]["Scale"],
                   **{k: round(mean(d[k] for d in days), 1) for k in COUNTS},
                   deployedPct=round(100 * sum(d["theatre"] for d in days) /
                                     max(1, sum(d["ActivePersonnel"] for d in days)), 2),
                   constraint=causes("Constraint"), interruption=causes("Interruption"),
                   historicalMetric=metric if source else None, observed=observed,
                   low=source["low"] if source else None, high=source["high"] if source else None)


def export(reports, out):
    with (Path(__file__).resolve().parents[1] / "docs/calibration/field-strength.csv").open(encoding="utf-8") as file:
        references = {(r["attacker"], r["defender"], int(r["days"]), r["country"]): r
                      for r in csv.DictReader(file)}
    with (out / "deployment.csv").open("w", newline="", encoding="utf-8") as file:
        writer = None
        for report in reports:
            for row in by_month(report, references):
                if writer is None:
                    writer = csv.DictWriter(file, fieldnames=row, lineterminator="\n")
                    writer.writeheader()
                writer.writerow(row)
