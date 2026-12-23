"""Nine World 2000 trials. Keep raw daily audit output outside version control."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import csv
from importlib import import_module
import json
from pathlib import Path
import subprocess

validate = import_module("ground-calibration").validate
ROOT = Path(__file__).resolve().parents[1]
CLI = ROOT / "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll"
CASES = [
    ("coalition", "RUS", "USA", 180, []),
    ("strait", "CHN", "TWN", 120, []),
    ("iraq", "USA", "IRQ", 45, []),
    ("iraq_extended", "USA", "IRQ", 83, []),
    ("ukraine", "RUS", "UKR", 90, []),
    ("korea", "PRK", "KOR", 60, []),
    ("lebanon", "ISR", "LBN", 45, []),
    ("kashmir", "IND", "PAK", 71, []),
    ("open", "IND", "PAK", 71, ["--terrain", "open"]),
    ("broken", "IND", "PAK", 71, ["--terrain", "broken"]),
    ("modern", "RUS", "UKR", 90, ["--air-year", "2025"]),
]


def run(job):
    name, a, b, days, args = job
    path = opts.out / (name + ".json")
    if not opts.resume or not path.exists():
        cmd = ["dotnet", str(CLI), "front-audit", "data/scenarios/00-world.json",
               str(days), str(opts.seed), "--losses", a, b, *args]
        raw = subprocess.check_output(cmd, cwd=ROOT, text=True)
        path.write_text(raw, encoding="utf-8")
    data = json.loads(path.read_text(encoding="utf-8"))
    expected = (a, b, days, opts.seed, 2025 if name == "modern" else 2000,
                name if name in ("open", "broken") else None)
    if tuple(data.get(k) for k in ("a", "b", "days", "seed", "airYear", "terrain")) != expected:
        raise ValueError(f"{name} incompatible saved trial. Run again without --resume")
    validate(data)
    mat = data["material"]
    if not mat["CohortChecks"] or mat["Breakdowns"] > mat["Damaged"]:
        raise ValueError(f"{name} invalid equipment accounting")
    if not mat["Samples"]:
        raise ValueError(f"{name} no field observations")
    for key in ["Mobility", "AttackDrones", "Fpv", "Firepower"]:
        mat[key] = round(mat[key] / mat["Samples"], 6)
    row = dict(case=name, **{k: data[k] for k in ("a", "b", "days", "seed", "through", "opposedDays",
               "groundDeaths", "ServiceDeaths", "reinforcements", "peakFronts", "maxAdvance")}, **mat)
    for key in ["opposedPersonDays", "peakDaily", "first", "airReinforcements", "seaReinforcements"]:
        row[key] = data[key]
    for key in ["firstBeach", "peakBeach", "peakGround"]:
        row[key + "A"] = data[key].get(a, 0)
    row["peakGroundB"] = data["peakGround"].get(b, 0)
    row["shoreTons"] = round(data["shoreTons"], 2)
    row["peakShoreQueueTons"] = round(data["peakShoreQueueTons"], 2)
    print(name, row["opposedDays"], row["groundDeaths"], mat["Destroyed"], flush=True)
    return row


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--seed", type=int, default=17)
    parser.add_argument("--jobs", type=int, default=3)
    parser.add_argument("--resume", action="store_true")
    opts = parser.parse_args()
    opts.out.mkdir(exist_ok=True, parents=True)
    with ThreadPoolExecutor(opts.jobs) as executor:
        rows = list(executor.map(run, CASES))
    by_name = {r["case"]: r for r in rows}
    if not by_name["open"]["Mobility"] > by_name["broken"]["Mobility"]:
        raise ValueError("Terrain had no observable effect on mobility")
    if not by_name["modern"]["Fpv"] > by_name["ukraine"]["Fpv"] == 0:
        raise ValueError("Technology trial failed")
    with (opts.out / "summary.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
