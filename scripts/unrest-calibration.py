#!/usr/bin/env python3
"""Compare country-months in unforced World 2000 runs and MMAD-RA (2003–2012).

Provide the published zip archives, not an extract of individual news stories.
Only the offline diagnostic uses this crosswalk. The fixed panel excludes South
Sudan, which does not exist throughout the window in World 2000.
"""
import argparse
import csv
import io
import statistics
import sys
import zipfile
from collections import defaultdict
from datetime import date
from pathlib import Path


PANEL = dict(zip(
    "700 615 540 371 373 771 370 571 439 811 471 482 483 710 484 490 40 437 651 572 530 481 "
    "420 372 438 404 41 630 663 705 690 703 812 450 620 580 820 435 600 541 775 565 790 731 "
    "698 770 365 517 670 830 625 652 702 510 800 461 616 701 500 696 704 101 816 679 551 552".split(),
    "AFG DZA AGO ARM AZE BGD BLR BWA BFA KHM CMR CAF TCD CHN COG COD CUB CIV EGY SWZ ETH GAB GMB GEO GIN GNB HTI IRN JOR KAZ KWT KGZ LAO LBR LBY MDG MYS MRT MAR MOZ MMR NAM NPL PRK OMN PAK RUS RWA SAU SGP SDN SYR TJK TZA THA TGO TUN TKM UGA ARE UZB VEN VNM YEM ZMB ZWE".split(), strict=True))
STATES = set(PANEL.values())


def read_reference(path, reports=False, aggregate=sum):
    name = "mmad_ra_eventreports.csv" if reports else "mmad_ra_events.csv"
    months = defaultdict(list)
    with zipfile.ZipFile(path) as archive, archive.open(name) as raw:
        for row in csv.DictReader(io.TextIOWrapper(raw, encoding="utf-8-sig", newline="")):
            if row["cowcode"] == "626" or row["sec_engagement_MMAD"] not in ("2", "3"):
                continue
            country = PANEL[row["cowcode"]]
            day = date.fromisoformat(row["event_date"])
            months[country, day.year, day.month].append(row)

    result = {}
    for key, events in months.items():
        # One record per country-month. Military takes precedence over other
        # forces, but never attribute separate police incidents to the army.
        army = [r for r in events if r["military"] == "1"]
        selected = army or events
        item = {"military": bool(army),
                "lethal": any(r["sec_engagement_MMAD"] == "3" for r in selected)}
        if not reports:
            for column, field in (("deaths", "killed"), ("injuries", "injured")):
                values = [r[f"number_of_people_{field}_num_min"] for r in selected]
                known = [int(float(x)) for x in values if x not in ("", "NA")]
                item[column] = aggregate(known) if known else None
        result[key] = item
    return result


def read_run(path, start, end):
    seen = set()
    seed = None
    months = {}
    with path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        required = {"seed", "state", "month", "cohort", "response", "arrests", "deaths", "injuries", "curfews", "sanction"}
        if not required.issubset(reader.fieldnames or ()):
            raise ValueError(f"{path}: expected an unrest-audit CSV")
        for row in reader:
            if seed is None:
                seed = int(row["seed"])
            if None in row or None in row.values() or seed != int(row["seed"]) or row["cohort"]:
                raise ValueError(f"{path}: mixed seeds, malformed input or imposed shock")
            year, month = divmod(int(row["month"]) - 1, 12)
            year += 2000
            month += 1
            if row.get("period", f"{year}-{month:02}") != f"{year}-{month:02}":
                raise ValueError(f"{path}: closing date/period mismatch")
            key = row["state"], year, month
            if key in seen:
                raise ValueError(f"{path}: duplicate {key}")
            seen.add(key)
            if row["response"] not in ("", "dialogue", "concessions", "militaryAid", "policing"):
                raise ValueError(f"{path}: unknown response at {key}")
            force = row["response"] in ("militaryAid", "policing")
            losses = {k: int(row[k]) for k in ("arrests", "deaths", "injuries", "curfews")}
            if min(losses.values()) < 0 or (not force and any(losses.values())):
                raise ValueError(f"{path}: inconsistent effects at {key}")
            if row["state"] in STATES and start <= year <= end and force:
                months[key] = dict(military=row["response"] == "militaryAid", lethal=losses["deaths"] > 0,
                                   sanctions=row["sanction"] == "True", **losses)
    expected = {(c, y, m) for c in STATES for y in range(start, end + 1) for m in range(1, 13)}
    if expected - seen:
        raise ValueError(f"{path}: incomplete sample, missing {len(expected - seen)} country-months")
    return seed, months


def describe(source, start, end, records):
    window = {k: r for k, r in records.items() if start <= k[1] <= end}
    army = {k: r for k, r in window.items() if r["military"]}
    result = dict(source=source, start=start, end=end, interventions=len(window), military=len(army),
                  countries=len({k[0] for k in army}), lethal=sum(r["lethal"] for r in army.values()))
    for field in ("deaths", "injuries", "arrests", "curfews", "sanctions"):
        known = [r[field] for r in army.values() if r.get(field) is not None]
        positive = [n for n in known if n > 0]
        result[field] = sum(known) if known else ""
        if field in ("deaths", "injuries"):
            result[field + "_known"] = len(known)
            result[field + "_positive"] = len(positive)
            result[field + "_median_positive"] = statistics.median(positive) if positive else ""
            result[field + "_top5_share"] = (round(sum(sorted(positive)[-5:]) / sum(positive), 4)
                                              if positive else "")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--events", type=Path)
    parser.add_argument("--reports", type=Path)
    parser.add_argument("--start", type=int, default=2003)
    parser.add_argument("--end", type=int, default=2012)
    parser.add_argument("--annual", action="store_true")
    parser.add_argument("runs", type=Path, nargs="*")
    args = parser.parse_args()
    if not 2003 <= args.start <= args.end <= 2012:
        parser.error("MMAD-RA covers 2003–2012")
    sources = {}
    if args.events:
        sources["MMAD-RA events"] = read_reference(args.events)
        # Later records can repeat tolls from an earlier day. Taking the
        # largest report is a sensitivity check, not a count of unique people.
        sources["MMAD-RA monthly maximum"] = read_reference(args.events, aggregate=max)
    if args.reports:
        sources["MMAD-RA reports"] = read_reference(args.reports, reports=True)
    for path in args.runs:
        seed, data = read_run(path, args.start, args.end)
        if seed in sources:
            parser.error(f"repeated seed {seed}")
        sources[seed] = data
    if not sources:
        parser.error("supply at least one reference archive or run")
    writer = csv.DictWriter(sys.stdout, fieldnames=describe("", 0, 0, {}).keys(), lineterminator="\n")
    writer.writeheader()
    for source, records in sources.items():
        writer.writerow(describe(source, args.start, args.end, records))
        if args.annual:
            for year in range(args.start, args.end + 1):
                writer.writerow(describe(source, year, year, records))


if __name__ == "__main__":
    main()
