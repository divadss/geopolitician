"""Check the combat ledger against the event stream and summarize independent runs."""
from collections import Counter, defaultdict
from datetime import date

BRANCHES = ("Ground", "Air", "Naval", "Missile")
EVENTS = ("political_crisis", "domestic_crisis", "international_crisis", "war_declared",
          "reserve_callup", "mandate_opened", "war_mandate_expired", "crisis_spreads", "coalition_joined",
          "war_entry", "campaign_joined")
STARTS = ("war_opened", "war_renewed")
KINDS = ("interstate", "domestic")
BANDS = ("0-24", "25-999", "1000+")


def severity(row):
    deaths = row["military"] + row["civilian"]
    return BANDS[int(deaths >= 25) + int(deaths >= 1000)]


def validate(sample, previous):
    ledger = sample["conflicts"]
    totals = Counter(ledger["events"])
    starts = Counter()
    seen = set()
    for row in ledger["episodes"]:
        key = row["dispute"], row["firstContact"]
        if key in seen or row["status"] not in (*STARTS, "ongoing"):
            raise ValueError(f"Duplicate or invalid episode {key}")
        seen.add(key)
        if not (0 <= row["days"] <= 366 and 0 <= row["peakIntensity"] <= 3
                and row["participants"] >= 2 and row["peakFronts"] >= 0
                and min(row["military"], row["civilian"]) >= 0):
            raise ValueError(f"Inconsistent intensity or losses for {key}")
        if row["status"] == "ongoing":
            continue
        opening = date.fromisoformat(row["firstContact"])
        end = date.fromisoformat(sample["date"])
        if not (end.replace(year=end.year - 1) < opening <= end and row["days"]
                and set(row["actions"].split(", ")) <= set(BRANCHES)):
            raise ValueError(f"Invalid first contact {key}")
        starts[row["status"], KINDS[int(row["domestic"])]] += 1
    for status in STARTS:
        if sum(starts[status, kind] for kind in KINDS) != totals[status]:
            raise ValueError(f"{sample['date']}: unmatched {status}")
    checks = {"episodes": totals["war_opened"], "renewals": totals["war_renewed"],
              "expansions": totals["crisis_spreads"], "mandates": totals["mandate_opened"],
              "domestic": starts["war_opened", "domestic"], "crises": sum(totals[key] for key in EVENTS[:3])}
    for key, actual in checks.items():
        if sample[key] - previous.get(key, 0) != actual:
            raise ValueError(f"{sample['date']}: inconsistent {key}")
    return totals, starts


def write_conflicts(reports, annual, folder, write):
    years, blocks, openings = [], [], {}
    outcomes = defaultdict(Counter)
    scale = defaultdict(Counter)
    count = 0
    for report in sorted(reports, key=lambda r: r["eventSeed"]):
        seed = report["eventSeed"]
        previous = {}
        for year, sample in sorted(annual(report).items()):
            count += 1
            if sample.get("conflicts") is None:
                continue
            totals, starts = validate(sample, previous)
            previous = sample
            years.append([seed, year, *(totals[key] for key in EVENTS),
                          *(starts[status, kind] for status in STARTS for kind in KINDS)])
            ledger = sample["conflicts"]
            for kind, field in zip(KINDS, ("internationalBlocks", "domesticBlocks")):
                for reason, n in sorted(ledger[field].items()):
                    if not reason or not isinstance(n, int) or n < 1:
                        raise ValueError("Invalid escalation block")
                    blocks.append([seed, year, kind, reason, n])
            for row in ledger["episodes"]:
                kind = KINDS[int(row["domestic"])]
                key = seed, row["dispute"], row["firstContact"]
                if row["status"] != "ongoing":
                    if key in openings:
                        raise ValueError(f"Repeated first contact {key}")
                    actions = row["actions"].split(", ")
                    openings[key] = [seed, year, row["dispute"], row["firstContact"], kind, row["status"],
                                     *[int(branch in actions) for branch in BRANCHES], int(row["acute"])]
                if key in openings:
                    outcome = outcomes[key]
                    outcome.update(activeYears=int(row["days"] > 0), contactDays=row["days"],
                                   military=row["military"], civilian=row["civilian"])
                    outcome["peakAnnualDeaths"] = max(outcome["peakAnnualDeaths"], row["military"] + row["civilian"])
                    for field in ("peakIntensity", "peakFronts", "participants"):
                        outcome[field] = max(outcome[field], row[field])
                # Only years with combat contribute to conflict frequency. An old
                # injury can still result in a death in a year without contact.
                if row["days"] == 0:
                    continue
                bucket = scale[seed, kind, severity(row)]
                bucket.update(activeYears=1, contactDays=row["days"], military=row["military"], civilian=row["civilian"],
                              highIntensity=int(row["peakIntensity"] == 3), multiFront=int(row["peakFronts"] >= 2),
                              multiParty=int(row["participants"] >= 3))
    if not years:
        return  # Pre-ledger reports remain readable.
    if len(years) != count:
        raise ValueError("Incomplete annual conflict ledger")
    write(folder / "conflicts.csv", "seed year " + " ".join(EVENTS) +
          " interstate domestic interstateRenewed domesticRenewed", years)
    write(folder / "conflict-blocks.csv", "seed year kind reason reviews", blocks)
    measures = "activeYears contactDays military civilian peakAnnualDeaths peakIntensity peakFronts participants"
    write(folder / "conflict-openings.csv", "seed year dispute firstContact kind status " +
          " ".join(BRANCHES) + " acuteAtContact " + measures,
          ([*opening, *(outcomes[key][field] for field in measures.split())] for key, opening in openings.items()))
    fields = "activeYears contactDays military civilian highIntensity multiFront multiParty"
    write(folder / "conflict-scale.csv", "seed kind deaths " + fields,
          ([seed, kind, band, *(scale[seed, kind, band][key] for key in fields.split())]
           for seed in sorted(r["eventSeed"] for r in reports) for kind in KINDS for band in BANDS))
