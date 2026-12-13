"""Summarize monthly party-audit.cs observations. No simulation input is written."""
import argparse
import csv
import json
from collections import Counter, defaultdict
from datetime import date
from pathlib import Path
from statistics import mean

FOCUS = "CZE DEU USA FRA IND BRA NGA ZAF FJI CHN SAU".split()


def difference(previous, current):
    return sum(abs(previous.get(k, 0) - current.get(k, 0)) for k in previous.keys() | current.keys()) / 2


def measure(rows):
    started = {}
    finished = []
    poll, past, end, formation = None, None, None, None
    samples = defaultdict(list)
    events = Counter()
    for r in rows:
        t = r["month"]
        active = {p for p in r["parties"] if not p.startswith("civic-")}
        if past:
            for p in past - active:
                if p in started:
                    finished.append(t - started.pop(p))
            for p in active - past:
                started[p] = t
        past = active
        events.update(r["actions"])
        events["early"] += r["early"]
        events["crisisMonths"] += int(r["crisis"] > 0)
        events["coalitionMonths"] += int(len(r["cabinet"] or []) > 1)
        if end:
            events["changes"] += int(end["Term"] != r["Term"])
            events["regimeChanges"] += int(r["Regime"] != end["Regime"])
            events["alternations"] += int(bool(end["cabinet"] and r["cabinet"] and
                end["cabinet"][0] != r["cabinet"][0] and not r["pending"]))
        if r["votes"] and sum(r["votes"].values()) > 0:
            shares = {k: 100 * v / sum(r["votes"].values()) for k, v in r["votes"].items()}
            if poll:
                samples["swing"].append(difference(poll, shares))
            poll = shares
            events["elections"] += 1
            if r["effective"] is not None:
                samples["effective"].append(r["effective"])
            if r["turnout"] is not None:
                samples["turnout"].append(r["turnout"])
            formation = date.fromisoformat(r["election"])
        for appointment in r["cabinets"]:
            if formation and not r["caretaker"]:
                days = (date.fromisoformat(appointment) - formation).days
                if days >= 0:
                    samples["formation"].append(days)
                    formation = None
        end = r
    return dict(seed=end["seed"], country=end["id"], months=len(rows),
                regime_start=rows[0]["Regime"], regime_end=end["Regime"],
                competition_pp=round(end["Competition"]-rows[0]["Competition"], 3),
                government_changes=events["changes"], lead_party_changes=events["alternations"],
                early_calls=events["early"], elections=events["elections"],
                new_parties=events["New party"], splits=events["Party split"], mergers=events["Merger"],
                dissolutions=events["Dissolution"], restored=events["Restoration"], defections=events["Floor crossing"],
                ended_cohorts=len(finished), censored=len(started), lifetime_months=round(mean(finished), 3) if finished else None,
                coalition_months=events["coalitionMonths"], coalition_exits=events["Coalition exit"],
                confidence_votes=events["Confidence vote"], crisis_months=events["crisisMonths"],
                regime_changes=events["regimeChanges"],
                **{f"{k}{suffix}": (len(samples[k]) if suffix else round(mean(samples[k]), 4) if samples[k] else None)
                   for k in ("formation", "effective", "swing", "turnout") for suffix in ("", "_n")})


def read(path, months):
    groups = defaultdict(list)
    seeds = set()
    for line in path.read_text().splitlines():
        row = json.loads(line)
        groups[row["id"]].append(row)
        seeds.add(row["seed"])
    if len(seeds) != 1 or len([a for a in groups.values() if a[0]["month"] == 1]) != 198:
        raise ValueError(f"{path}: expected one seed with all 198 opening countries")
    for code, rows in groups.items():
        first = rows[0]["month"]
        if [r["month"] for r in rows] != list(range(first, months + 1)):
            raise ValueError(f"{path}: incomplete or repeated observations for {code}")
    return [measure(groups[k]) for k in sorted(groups) if groups[k][0]["month"] == 1]


def show(data, title):
    def total(k):
        return sum(x[k] for x in data)
    print(title, len(data), "country runs")
    print(" ".join(f"{k}={total(k)}" for k in ("government_changes", "lead_party_changes", "early_calls", "elections",
        "new_parties", "splits", "mergers", "dissolutions", "restored", "defections", "ended_cohorts", "censored",
        "coalition_exits", "coalition_months", "confidence_votes", "crisis_months", "regime_changes")))
    for k in ["formation", "effective", "swing", "turnout", "lifetime_months"]:
        count = "ended_cohorts" if k == "lifetime_months" else k + "_n"
        n = total(count)
        print(k, round(sum((x[k] or 0) * x[count] for x in data)/n, 3) if n else "—", "n", n)
    print("Changes in competition by opening regime")
    for regime in sorted({x["regime_start"] for x in data}):
        rows = [x for x in data if x["regime_start"] == regime]
        print(regime, len(rows), round(mean(x["competition_pp"] for x in rows), 2))


def compare_history(source, panels):
    """External comparison only. Election results here never enter the simulation."""
    research = Path(__file__).resolve().parents[1] / "data/research/parlgov-opening.csv"
    with research.open(encoding="utf-8") as file:
        countries = {r["country"] for r in csv.DictReader(file)} | {"CZE", "DEU"}
    contests = defaultdict(list)
    with source.open(encoding="utf-8-sig") as file:
        for r in csv.DictReader(file):
            code, day = r["country_name_short"], r["election_date"]
            if code in countries and r["election_type"] == "parliament" and "2000-01-01" <= day < "2010-01-01":
                contests[code, day].append(r)
    effective, swing, past, covered = [], [], {}, set()
    for (code, _), rows in sorted(contests.items()):
        seats, votes = Counter(), Counter()
        for r in rows:
            votes[r["party_id"]] += float(r["vote_share"] or 0)
            seats[r["party_id"]] += int(r["seats"] or 0)
        if sum(seats.values()) != int(rows[0]["seats_total"]) or not 95 <= sum(votes.values()) <= 102:
            past.pop(code, None)
            continue
        covered.add(code)
        effective.append(sum(seats.values()) ** 2 / sum(s ** 2 for s in seats.values()))
        shares = {k: 100 * v / sum(votes.values()) for k, v in votes.items()}
        if code in past:
            swing.append(difference(past[code], shares))
        past[code] = shares
    if not swing:
        raise ValueError("No matching ParlGov elections with consecutive results")
    print("ParlGov 2000–09", len(covered), "countries")
    print("effective", round(mean(effective), 3), "n", len(effective), "swing", round(mean(swing), 3), "n", len(swing))
    for title, panel in panels:
        if not panel:
            continue
        sample = [r for r in panel.values() if r["country"] in covered]
        print(title, len(sample), "country runs in the reference sample")
        for key in ("effective", "swing"):
            n = sum(r[key + "_n"] for r in sample)
            if n:
                print(key, round(sum((r[key] or 0) * r[key + "_n"] for r in sample) / n, 3), "n", n)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports", type=Path, nargs="+")
    parser.add_argument("--baseline", type=Path, nargs="+")
    parser.add_argument("--months", type=int, default=120)
    parser.add_argument("--csv", type=Path)
    parser.add_argument("--parlgov", type=Path, help="Optional original ParlGov 2024 view_election CSV")
    args = parser.parse_args()
    def panel(paths):
        rows = [r for f in paths for r in read(f, args.months)]
        indexed = {(x["seed"], x["country"]): x for x in rows}
        if len(indexed) != len(rows):
            raise ValueError("Repeated seed")
        return indexed
    after = panel(args.reports)
    before = panel(args.baseline) if args.baseline else {}
    if before and before.keys() != after.keys():
        parser.error("Seed or country panels differ")
    if before:
        show(before.values(), "Baseline")
    show(after.values(), "Candidate")
    if args.parlgov:
        if args.months != 120:
            parser.error("ParlGov comparison requires a 10-year simulation")
        compare_history(args.parlgov, [("Baseline", before), ("Candidate", after)])
    for code in FOCUS:
        rows = [r for r in after.values() if r["country"] == code]
        print(code, [(r["seed"], r["elections"], r["swing"], r["effective"], r["early_calls"], r["crisis_months"]) for r in rows])
    if args.csv:
        rows = [dict(r, **{"before_" + k: v for k, v in before.get(i, {}).items() if k not in ("seed", "country")})
                for i, r in sorted(after.items())]
        with args.csv.open("w", newline="", encoding="utf-8") as file:
            writer = csv.DictWriter(file, fieldnames=rows[0].keys(), lineterminator="\n")
            writer.writeheader()
            writer.writerows(rows)


if __name__ == "__main__":
    main()
