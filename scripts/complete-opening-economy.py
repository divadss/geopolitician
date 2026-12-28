"""Complete the 12 opening series without using any post-2000 game or audit results."""
import argparse
import csv
import io
import json
import math
import statistics
import zipfile
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CAT = ROOT / "data/catalogs"
FIELDS = ("consumptionShare", "investmentShare", "grossSavingShare", "preOpeningGrowth", "openingGrowth",
          "monthlyHours", "productivity", "incomeShares", "researchOutputShare", "privateCreditShare",
          "bankCapitalShare", "nonperformingShare")
GROWTH = {"openingGrowth", "preOpeningGrowth"}
BANK = {"bankCapitalShare", "nonperformingShare", "privateCreditShare"}
NAMES = {"China": "CHN", "Czech Republic": "CZE", "Côte d'Ivoire": "CIV", "Gambia": "GMB",
         "Korea": "KOR", "Micronesia": "FSM", "Palestinian Territories": "PSX", "St. Kitts and Nevis": "KNA",
         "St. Lucia": "LCA", "St. Vincent and Grenadines": "VCT", "United States": "USA"}
ALIASES = {"PSE": "PSX", "XKX": "KOS"}


def catalog(name):
    return json.loads((CAT / f"{name}-2000.json").read_text())


def series(path, name, indicators):
    result = {}
    with zipfile.ZipFile(path) as archive, io.TextIOWrapper(archive.open(name), encoding="utf-8-sig") as file:
        for row in csv.DictReader(file):
            code, key = row["Country Code"], row["Indicator Code"]
            if key not in indicators:
                continue
            code = ALIASES.get(code, code)
            for year in range(1995, 2001):
                if row[str(year)]:
                    result[code, key, year] = float(row[str(year)])
    if {k for _, k, _ in result} != indicators:
        raise ValueError(f"Missing series from {name}")
    return result


def quintiles(gini):
    # For a lognormal distribution G = 2 Phi(sigma / sqrt(2)) - 1.
    # Integrate the Lorenz curve over equal population fifths.
    if not 0 < gini < 1:
        raise ValueError(gini)
    normal = statistics.NormalDist()
    sigma = math.sqrt(2) * normal.inv_cdf((1 + gini) / 2)
    limits = [0] + [normal.cdf(normal.inv_cdf(i / 5) - sigma) for i in range(1, 5)] + [1]
    return [b - a for a, b in zip(limits, limits[1:])]


def income(path, countries):
    codes = {c["name"]: k for k, c in countries.items()} | NAMES
    latest = {}
    with zipfile.ZipFile(path) as z, io.TextIOWrapper(z.open("swiid9_92/swiid9_92_summary.csv")) as f:
        for row in csv.DictReader(f):
            code = codes.get(row["country"])
            # Modern national samples do not cover the whole historical union.
            year = int(row["year"])
            if (1995 <= year <= 2000 and row["gini_disp"] and code in countries and code not in {"SRB", "SDN"}
                    and (code not in latest or year > latest[code][0])):
                latest[code] = (year, round(float(row["gini_disp"]) / 100, 6))
    for code, (year, gini) in latest.items():
        yield code, year, gini


def hours(folder):
    observations = {}
    with (folder / "ilo-total.csv").open() as f:
        for r in csv.DictReader(f):
            if (r["indicator"] != "HOW_TEMP_SEX_NB" or r["sex"] != "SEX_T" or not r["obs_value"]
                    or r["obs_status"] not in {"", "B"} or not "1995" <= r["time"] <= "2000"):
                continue
            code, year = r["ref_area"], int(r["time"])
            if code not in observations or observations[code][0] < year:
                observations[code] = (year, float(r["obs_value"]), r["obs_status"])
    for code, (year, weekly, flag) in observations.items():
        yield code, year, "ILO-B" if flag == "B" else "ILO", weekly * 52 / 12
    # In Azerbaijan the distribution, but no overall mean, is reported.
    with (folder / "bands.csv").open() as f:
        counts = {r["classif1"].removeprefix("HOW_BANDS_"): float(r["obs_value"]) for r in csv.DictReader(f)
                  if r["indicator"] == "EMP_TEMP_SEX_HOW_NB" and r["ref_area"] == "AZE" and r["time"] == "2000"
                  and r["sex"] == "SEX_T" and r["source"] == "BA:125" and r["obs_value"]}
    midpoint = {"H00": 0, "H01-14": 7.5, "H15-29": 22, "H30-34": 32, "H35-39": 37, "H40-48": 44, "HGE49": 55}
    total = sum(counts[k] for k in midpoint)
    if not math.isclose(total, counts["TOTAL"], abs_tol=.01):
        raise ValueError("Incomplete working time distribution")
    yield "AZE", 2000, "ILO-bands", sum(midpoint[k] * counts[k] for k in midpoint) / total * 52 / 12


def capital(data, code):
    # After-tax ROA / ROE approximates equity / assets. Discard unstable
    # ratios and require agreement with the independently reported pre-tax pair.
    for year in (2000, 1999):
        a, b, x, y = [data.get((code, f"GFDD.EI.{n:02}", year)) for n in (5, 6, 9, 10)]
        if not all((a, b, x, y)) or min(abs(b), abs(y)) < 1:
            continue
        if .015 <= a / b <= .30 and .015 <= x / y <= .30 and abs(a / b - x / y) < .03:
            return year, a / b


def features(countries, wdi):
    urban, rural = catalog("urban"), catalog("rural")
    result = {}
    for code, country in countries.items():
        opening = country["opening"]
        regions = country["regions"]
        population = sum(r["population"] for r in regions)
        center = max(regions, key=lambda x: x["population"])
        # Comparable volume per job is only a predictor for total factor productivity.
        # It is never assigned directly to the technology index.
        per_job = wdi.get((code, "SL.GDP.PCAP.EM.KD", 2000))
        result[code] = dict(
            income=math.log(opening["purchasingPower"]), output=math.log(per_job) if per_job else None,
            participation=wdi.get((code, "SL.TLF.CACT.FM.ZS", 2000)),
            self_employed=wdi.get((code, "SL.EMP.SELF.ZS", 2000)),
            education=opening["educationCoverage"], employed=opening["employment"],
            urban=urban.get(code), farm=rural.get(code, {}).get("farm"),
            industry=sum(r["population"] * r["industrialShare"] for r in regions) / population,
            size=math.log(population), latitude=math.radians(center["latitude"]),
            longitude=math.radians(center["longitude"]))
    return result


def neighbours(code, key, sample, profiles):
    # Distances in characteristic units. Longitude wraps across the date line.
    scales = dict(income=.8, size=3, industry=.16, urban=.35, education=.20, farm=.30, employed=.15)
    if key == "productivity":
        scales.update(output=.42)
    if key == "monthlyHours":
        scales = dict(income=1.2, participation=30, self_employed=28)
    if key == "incomeShares":
        scales.update(employed=.08, farm=.20)
    if key == "pensionCoverage":
        scales.update(seniors=.04, insurance=3, farm=.2)
    if key in ("researchOutputShare", "publicResearchShare"):
        scales.update(education=.11, income=.50)
    proximity = {"incomeShares": .65, "monthlyHours": .5}.get(key, .25)
    if key in GROWTH:
        scales = dict(income=1.5, size=5)
        proximity = 2

    def distance(other):
        a, b = profiles[code], profiles[other]
        terms = [((a[k] - b[k]) / scale) ** 2 for k, scale in scales.items()
                 if a[k] is not None and b[k] is not None]
        lat = math.sin((b["latitude"] - a["latitude"]) / 2)
        lon = math.sin((b["longitude"] - a["longitude"]) / 2)
        geo = lat**2 + math.cos(b["latitude"]) * math.cos(a["latitude"]) * lon**2
        return sum(terms) / len(terms) + geo * proximity

    ranked = sorted((distance(k), k) for k in sample if k != code)
    if len(ranked) < 7:
        raise ValueError(f"Too few comparable observations for {key}")
    peers = ranked[:7]
    weights = [1 / (.1 + d) for d, _ in peers]

    def average(values):
        # Winsorise the two endpoints of the local sample before weighting.
        lo, hi = sorted(values)[1], sorted(values)[-2]
        return sum(max(lo, min(hi, v)) * w for v, w in zip(values, weights, strict=True)) / sum(weights)

    values = [sample[k] for _, k in peers]
    if key == "incomeShares":
        value = [average(q) for q in zip(*values, strict=True)]
        value = [v / sum(value) for v in value]
    elif key == "researchOutputShare":
        # R&D intensity is strongly skewed. The local median reduced both
        # typical and tail errors in leave-one-economy-out validation.
        value = statistics.median(values)
    else:
        value = average(values)
        if key in GROWTH:
            # Regional business cycles only explain part of a year's growth.
            median = statistics.median(v for k, v in sample.items() if k != code)
            value = (median + value) / 2
    return value, [k for _, k in peers]


def evaluate(key, sample, profiles):
    """Leave one country out at a time, keeping the input pool fixed."""
    def measure(x):
        return x[-1] if key == "incomeShares" else x

    errors, constants = [], []
    for code, observed in sample.items():
        guess, _ = neighbours(code, key, sample, profiles)
        errors.append(abs(measure(guess) - measure(observed)))
        prior = statistics.median(measure(v) for k, v in sample.items() if k != code)
        constants.append(abs(prior - measure(observed)))
    print(key, len(errors), round(statistics.median(constants), 6), round(statistics.median(errors), 6))


def msti():
    with (ROOT / "data/research/fiscal-opening.tsv").open() as stream:
        for row in csv.DictReader(stream, delimiter="\t"):
            if row["mstiGerd"] == "-":
                continue
            value, year = row["mstiGerd"].split("@")
            if not 1997 <= int(year) <= 2000 or not 0 <= float(value) <= 100:
                raise ValueError(f'Invalid research intensity for {row["id"]}')
            yield row["id"], int(year), float(value) / 100


def build(folder, prior, check=False):
    world = json.loads((ROOT / "data/scenarios/00-world.json").read_text())
    countries = {c["id"]: c for c in world["countries"] if c["id"] not in ("MNE", "SDS")}
    existing = catalog("opening-calibration")["countries"]
    known = {k: dict(existing.get(k, {})) for k in countries}
    for r in catalog("opening-economy"):
        known[r["country"]][r["field"]] = r["values"] if r["field"] == "incomeShares" else r["values"][0]
    banks = {r["countryId"] for r in catalog("banking")}
    gaps = {(code, key) for code, vals in known.items() for key in FIELDS
            if key not in vals and not (key in BANK and code in banks)}
    records = {}

    def add(code, key, source, year, value, **basis):
        pair = code, key
        if pair not in gaps:
            return
        values = value if isinstance(value, list) else [value]
        if pair in records or not 1995 <= year <= 2000 or not all(math.isfinite(x) for x in values):
            raise ValueError((pair, year, value))
        records[pair] = dict(country=code, field=key, source=source, year=year,
                             values=[round(x, 9) for x in values], **basis)

    for code, year, value in msti():
        add(code, "researchOutputShare", "OECD-MSTI", year, value)

    wdi = series(prior / "wdi.zip", "WDICSV.csv",
                 {"SL.GDP.PCAP.EM.KD", "FB.BNK.CAPA.ZS", "SL.TLF.CACT.FM.ZS", "SL.EMP.SELF.ZS"})
    gfdd = series(prior / "gfdd.zip", "GFDDData.csv", {f"GFDD.EI.{i:02}" for i in (5, 6, 9, 10)} | {"GFDD.SI.03"})
    income_errors, capital_errors = [], []
    for code, year, source, value in hours(folder):
        add(code, "monthlyHours", source, year, value)
    for code, year, gini in income(folder / "swiid.zip", countries):
        shares = quintiles(gini)
        if check and "incomeShares" in known[code]:
            income_errors.append(abs(shares[-1] - known[code]["incomeShares"][-1]))
        add(code, "incomeShares", "SWIID", year, shares, gini=gini)
    for code in countries:
        ratio = capital(gfdd, code)
        if check and ratio and (code, "GFDD.SI.03", ratio[0]) in gfdd:
            capital_errors.append(abs(ratio[1] - gfdd[code, "GFDD.SI.03", ratio[0]] / 100))
        if code in {"SDN", "SRB"}:
            continue
        if (code, "FB.BNK.CAPA.ZS", 2000) in wdi:
            add(code, "bankCapitalShare", "WDI-capital", 2000, wdi[code, "FB.BNK.CAPA.ZS", 2000] / 100)
        elif ratio:
            add(code, "bankCapitalShare", "GFDD-returns", *ratio)
    if check:
        for name, errors in (("SWIID", income_errors), ("GFDD-returns", capital_errors)):
            print(name, len(errors), round(statistics.median(errors), 6) if errors else None)

    profiles = features(countries, wdi)
    for key in FIELDS:
        # Freeze the pool before prediction. No peer can depend on another
        # predicted value, and no observations from after the start enter it.
        sample = {code: vals[key] for code, vals in known.items() if key in vals and code != "PRK"}
        for (code, field), r in records.items():
            if field == key and r["source"] in ("SWIID", "ILO", "ILO-B", "ILO-bands", "WDI-capital", "OECD-MSTI"):
                sample[code] = r["values"] if key == "incomeShares" else r["values"][0]
        if check:
            evaluate(key, sample, profiles)
        for code in countries:
            if (code, key) not in gaps or (code, key) in records:
                continue
            value, refs = neighbours(code, key, sample, profiles)
            add(code, key, "peers", 1999 if key == "preOpeningGrowth" else 2000, value, peers=refs)

    if set(records) != gaps:
        raise ValueError(f"Incomplete economic coverage: {gaps - set(records)}")
    return [records[k] for k in sorted(records)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--prior", type=Path, help="Directory containing WDI and GFDD archives")
    parser.add_argument("--out", type=Path, default=CAT / "opening-economy-completion-2000.json")
    parser.add_argument("--check", action="store_true", help="Compare median absolute errors with the leave-one-out median")
    args = parser.parse_args()
    records = build(args.folder, args.prior or args.folder, args.check)
    print(len(records), len({r["country"] for r in records}), Counter(r["source"] for r in records))
    args.out.write_text("[\n  " + ",\n  ".join(json.dumps(r) for r in records) + "\n]\n")


if __name__ == "__main__":
    main()
