"""Reproduce the historical inputs for World 2000 political calibration.

Run from the repository root with the OWID political-regime CSV and the
Powell & Thyne dataset from datasets/coups. Without --write this checks all
artifacts byte for byte.
"""
import argparse
import csv
import io
import json
from collections import Counter, defaultdict
from pathlib import Path


LEVELS = ("Closed autocracy", "Electoral autocracy", "Electoral democracy", "Liberal democracy")


def legacy(rows):
    groups = defaultdict(list)
    for code, series in sorted(rows.items()):
        if 1999 not in series:
            continue
        years = 0
        while years < 20 and series.get(1998 - years) == series[1999]:
            years += 1
        changes = sum(series[y] != series[y - 1] for y in series if y - 1 in series)
        groups[years, changes].append(code)
    lines = []
    for key, codes in sorted(groups.items()):
        for start in range(0, len(codes), 7):
            cases = " or ".join(json.dumps(code) for code in codes[start:start + 7])
            lines.append(f"        {cases} => {key},")
    return """namespace WorldSim.Simulation;

// V-Dem v16 via OWID, 1979–1999 only. Completed years of continuity
// and category changes within the preceding twenty observed intervals.
internal static class RegimeLegacy
{
    internal static (int Years, int Changes) Before2000(string id) => id switch
    {
""" + "\n".join(lines) + """
        _ => (0, 0)
    };
}
"""


def benchmark(rows):
    world = json.loads(Path("data/scenarios/00-world.json").read_text(encoding="utf-8"))
    # Montenegro and South Sudan belong to their predecessors on the opening map.
    ids = {c["id"] for c in world["countries"] if c.get("regime") in LEVELS} - {"SDS", "MNE"}
    output = io.StringIO()
    writer = csv.writer(output, lineterminator="\n")
    writer.writerow(("country", "changes", "openings", "closures", "democratizations", "autocratizations"))
    for code in sorted(ids):
        series = rows.get(code, {})
        if len(series) != 26:
            continue
        pairs = [(series[y - 1], series[y]) for y in range(2001, 2026) if series[y] != series[y - 1]]
        writer.writerow((code, len(pairs), sum(a < b for a, b in pairs), sum(a > b for a, b in pairs),
                         sum(a < 2 <= b for a, b in pairs), sum(b < 2 <= a for a, b in pairs)))
    return output.getvalue()


def coups(path):
    world = json.loads(Path("data/scenarios/00-world.json").read_text(encoding="utf-8"))
    ids = {c["name"]: c["id"] for c in world["countries"]}
    ids.update({"Gambia": "GMB", "Sao Tome and Principe": "STP"})
    prior, observed = defaultdict(list), Counter()
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for record in csv.DictReader(stream):
            year = int(record["year"])
            if 1990 <= year < 2000:
                prior[ids[record["country"]]].append(year)
            elif 2000 <= year <= 2025:
                observed[record["outcome"]] += 1
    print("Coup attempts in 2000–2025:", dict(observed))
    lines = [f'        "{code}" => ({max(years)}, {len(years)}),'
             for code, years in sorted(prior.items())]
    return """namespace WorldSim.Simulation;

internal static class CoupHistory
{
    // Powell & Thyne (2026), including defeated attempts. Years and counts
    // are censored at the scenario start, independently of regime classification.
    internal static (int Year, int Attempts) PriorCoups(string country) => country switch
    {
""" + "\n".join(lines) + """
        _ => (0, 0)
    };
}
""", observed


def summarize(paths, reference, attempts):
    panel = list(csv.DictReader(io.StringIO(reference)))
    totals = [sum(int(row[key]) for row in panel) for key in
              ("changes", "openings", "closures", "democratizations", "autocratizations")]
    print("seed changes countries up down to-democracy to-autocracy successful failed median-junta median-interim")
    print("reference", totals[0], sum(int(r["changes"]) > 0 for r in panel), *totals[1:],
          attempts["successful"], attempts["failed"], "-", "-")
    for path in paths:
        years = defaultdict(list)
        for line in path.read_text(encoding="utf-8").splitlines():
            row = json.loads(line)
            if "seed" in row:
                years[row["seed"]].append(row)
        if not years:
            raise ValueError(f"No observations in {path}")
        for seed, series in years.items():
            if [r["year"] for r in series] != list(range(2000, 2026)):
                raise ValueError(f"Incomplete time series for {seed} in {path}")
            row = series[-1]
            events = Counter(row["events"])
            durations = row["durations"]
            print(seed, *(row[key] for key in ("changes", "countries", "openings", "closures",
                                               "democratizations", "autocratizations")),
                  events["Military coup"] + events["Rival officers seized power"], events["Coup attempt defeated"],
                  *(durations.get(kind, {}).get("medianMonths", "-")
                    for kind in ("Military junta", "Provisional government")))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv", type=Path)
    parser.add_argument("coups", type=Path)
    parser.add_argument("audits", type=Path, nargs="*")
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    prior, observed = defaultdict(dict), defaultdict(dict)
    with args.csv.open(encoding="utf-8-sig", newline="") as stream:
        for record in csv.DictReader(stream):
            code, year = record["Code"], int(record["Year"])
            if not (1979 <= year <= 2025 and len(code) == 3 and code.isalpha() and code.isupper()):
                continue
            target = prior if year < 2000 else observed
            if year in target[code]:
                raise ValueError(f"Duplicate observation for {code} {year}")
            target[code][year] = LEVELS.index(record["Political regime"])
    history, attempts = coups(args.coups)
    reference = benchmark(observed)
    for path, content in ((Path("src/WorldSim.Simulation/RegimeLegacy.cs"), legacy(prior)),
                          (Path("src/WorldSim.Simulation/CoupHistory.cs"), history),
                          (Path("docs/calibration/regime-benchmark.csv"), reference)):
        if args.write:
            path.write_bytes(content.encode("utf-8"))
        elif path.read_bytes() != content.encode("utf-8"):
            raise SystemExit(f"Unexpected data in {path}")
        print(path)
    if args.audits:
        summarize(args.audits, reference, attempts)


if __name__ == "__main__":
    main()
