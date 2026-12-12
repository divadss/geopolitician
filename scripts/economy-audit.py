"""Audit World 2000 daily runs against accounting rules and historical benchmarks."""
import argparse
import datetime
import json
from pathlib import Path
from statistics import pstdev
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
CLI = ROOT / "src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll"
WORLD = ROOT / "data/scenarios/00-world.json"
WDI = ROOT / "data/research/inbox/m5-real-economy/wdi-world-gdp-and-merchandise-2000-2024/packet.json"
DEFAULTS = ROOT / "data/research/inbox/m5-finance-events/boc-boe-default-transitions-2000-2023/packet.json"
DEBT = ROOT / "data/research/inbox/m5-finance-events/imf-government-gross-debt-2000-2024/packet.json"
CHECKPOINTS = (1, 5, 10, 25, 50)
START = datetime.date(2000, 1, 1)
MIX = ROOT / "data/research/inbox/m5-bilateral-trade/wits-wto-global-product-mix-2000-2023/packet.json"
# Within-group weights from the four BACI directions in 2000, thousand current USD.
STEEL_SHARE = 7_985_795.885 / 33_532_090.276  # HS 72 among 72–83
VEHICLE_SHARE = 91_118_934.65 / 100_431_298.855  # HS 87 among 86–89
INTERMEDIATE_SHARE = .12


def benchmarks():
    observations = json.loads(WDI.read_text(encoding="utf-8"))["records"]
    values = {(int(r["period"]["start"][:4]), r["metric"]): r["value"] for r in observations}
    shares = {}
    for item in json.loads(MIX.read_text(encoding="utf-8"))["records"]:
        if item["metric"].startswith("exports.share."):
            year = int(item["period"]["start"][:4])
            shares.setdefault(year, {})[item["metric"]] = item["value"]
    result = {}
    volume = 1.0
    for year in range(2000, 2025):
        if year > START.year:
            volume *= 1 + values[year, "gdp.real.growth"] / 100
        exports = values[year, "trade.merchandise.exports"] / 1_000_000
        # Carry forward the latest observed export mix, including 2023 for 2024.
        mix = shares[max(y for y in shares if y <= year)]
        basket = (mix["exports.share.machinery"] + STEEL_SHARE * mix["exports.share.metals"] +
                  VEHICLE_SHARE * mix["exports.share.transport"]) / 100
        result[year] = (volume, exports * basket * INTERMEDIATE_SHARE)
    return result


def check(report, seed, years):
    history = benchmarks()
    # The BoC–BoE series covers more types of arrears and reporting entities.
    # Display it as context over matching years, never as a pass/fail target.
    defaults = {int(r["period"]["start"][:4]): r["value"]
                for r in json.loads(DEFAULTS.read_text(encoding="utf-8"))["records"]}
    debt = {(int(r["period"]["start"][:4]), r["metric"]): r["value"]
            for r in json.loads(DEBT.read_text(encoding="utf-8"))["records"]}
    end = START.replace(year=START.year + years)
    samples = {row["date"]: row for row in report["samples"]}
    passed = (report["passed"] and report["months"] == years * 12 and
              report["eventSeed"] == seed and report["date"] == end.isoformat())
    base = samples["2001-01-01"]["annualRealOutputRatio"]
    if not .98 <= base <= 1.02:
        print(f"Seed {seed} outside the year-one calibration band", file=sys.stderr)
        passed = False

    for checkpoint in CHECKPOINTS:
        if checkpoint > years:
            break
        year = START.year + checkpoint - 1
        row = samples[f"{year + 1}-01-01"]
        normalized = row["annualRealOutputRatio"] / base if base > 0 else 0
        record = {"seed": seed, "years": checkpoint, **row, "realOutputRelativeTo2000": normalized}
        annual = [samples[f"{y + 1}-01-01"] for y in range(START.year, year + 1)]
        growth = [sample["annualRealGrowth"] for sample in annual[1:]]
        record.update(cumulativeDefaultEntries=sum(sample["annualDefaultEntries"] for sample in annual),
                      yearsOfContraction=sum(g < 0 for g in growth))
        worst = max(annual, key=lambda s: s["annualUnmetFoodShare"])
        record.update(worstFoodYear=int(worst["date"][:4]) - 1,
                      worstAnnualUnmetFoodShare=worst["annualUnmetFoodShare"])
        if any(not (0 <= s["annualUnaffordableFoodShare"] <= s["annualUnmetFoodShare"] <= 1
                    and s["foodStockMonths"] >= 0 and s["medianDebtRatio"] >= 0) for s in annual):
            print(f"Seed {seed} invalid food or debt indicators through {year}", file=sys.stderr)
            passed = False
        if (year, "gross.debt.median") in debt:
            # IMF general government coverage and GDP periods differ from the game.
            # Report distribution differences separately from the accounting checks.
            median = debt[year, "gross.debt.median"]
            record.update(imfDebtCountries=debt[year, "gross.debt.coverage"],
                          imfCountriesWithDebtOver40Percent=debt[year, "gross.debt.above-forty"],
                          imfMedianDebtRatio=median / 100, medianDebtGapPp=100 * row["medianDebtRatio"] - median)
        overlap = min(year, max(defaults))
        record.update(defaultComparisonThrough=overlap,
                      bocZeroToPositive=sum(defaults[y] for y in range(START.year, overlap + 1)),
                      simulatedEntriesInPeriod=sum(s["annualDefaultEntries"]
                                                   for s in annual[:overlap - START.year + 1]))
        if growth:
            record["growthStdDevPp"] = 100 * pstdev(growth)
        if year in history:
            volume, trade = history[year]
            output_gap = normalized / volume - 1
            trade_gap = row["annualIndustrialTradeUsd"] / trade - 1
            record.update(wdiRealOutputRelativeTo2000=volume, estimatedInputsUsd=trade,
                          relativeOutputGap=output_gap, relativeTradeGap=trade_gap)
            if checkpoint > 1:
                # A plausible final level can mask implausible year-to-year movements.
                observed = [history[y][0] / history[y - 1][0] - 1 for y in range(START.year + 1, year + 1)]
                errors = [abs(g - o) for g, o in zip(growth, observed)]
                record.update(meanAbsoluteGrowthErrorPp=100 * sum(errors) / len(errors),
                              wdiYearsOfContraction=sum(g < 0 for g in observed),
                              wdiGrowthStdDevPp=100 * pstdev(observed))
            # Simulation regression bands, not confidence intervals.
            if abs(output_gap) > .08 or abs(trade_gap) > .25:
                print(f"Seed {seed}, {year} outside the historical calibration bands "
                      f"(output {output_gap:+.2%}, inputs {trade_gap:+.2%})", file=sys.stderr)
                passed = False
        print(json.dumps(record), flush=True)
    for issue in report["issues"]:
        print(f"Seed {seed} {issue}", file=sys.stderr)
    return passed


def audit(seed, years):
    days = (START.replace(year=START.year + years) - START).days
    result = subprocess.run(["dotnet", str(CLI), "audit", str(WORLD), str(days), str(seed)],
                            cwd=ROOT, stdout=subprocess.PIPE, text=True, check=False)
    if not result.stdout:
        raise RuntimeError(f"No audit report for seed {seed}")
    return check(json.loads(result.stdout), seed, years) and result.returncode == 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--years", type=int, choices=CHECKPOINTS, default=50)
    parser.add_argument("--seeds", type=int, nargs="+", default=[2000, 2047])
    options = parser.parse_args()
    outcomes = [audit(seed, options.years) for seed in options.seeds]
    sys.exit(0 if all(outcomes) else 1)
