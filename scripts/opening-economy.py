"""Rebuild sparse World 2000 economic inputs from the extracts in opening-economy.md."""
import argparse
import csv
import io
import json
import math
import statistics
import zipfile
from collections import defaultdict
from pathlib import Path

import openpyxl

ROOT = Path(__file__).resolve().parents[1]
CATALOG = ROOT / "data/catalogs"
QUINTILES = [f"SI.DST.{n}.20" for n in ("FRST", "02ND", "03RD", "04TH", "05TH")]
GDP = "Gross Domestic Product (GDP)"
CONSUMPTION = "Household consumption expenditure (including Non-profit institutions serving households)"
INVESTMENT = "Gross fixed capital formation (including Acquisitions less disposals of valuables)"


def spreadsheet(path, sheet, skip=0):
    book = openpyxl.load_workbook(path, read_only=True, data_only=True)
    try:
        rows = (book[sheet] if sheet else book.worksheets[0]).values
        for _ in range(skip):
            next(rows)
        yield from rows
    finally:
        book.close()


def annual(path, indicators, panel):
    data = defaultdict(dict)
    with zipfile.ZipFile(path) as archive:
        name = "WDICSV.csv" if "WDICSV.csv" in archive.namelist() else "GFDDData.csv"
        with io.TextIOWrapper(archive.open(name), encoding="utf-8-sig") as file:
            for r in csv.DictReader(file):
                code, series = r["Country Code"], r["Indicator Code"]
                code = {"PSE": "PSX", "XKX": "KOS"}.get(code, code)
                if series not in indicators or code not in panel:
                    continue
                if series in data[code]:
                    raise ValueError((code, series))
                data[code][series] = {y: float(r[str(y)]) for y in range(1995, 2001) if r[str(y)]}
    if not indicators <= set().union(*(row.keys() for row in data.values())):
        raise ValueError(f"Missing series in {path}")
    return data


def income_surveys(path):
    # The same WDI indicator also covers consumption surveys and subnational samples.
    with zipfile.ZipFile(path) as archive, io.TextIOWrapper(archive.open("WDIfootnote.csv"), encoding="utf-8-sig") as f:
        return {(r["CountryCode"], int(r["Year"][2:])) for r in csv.DictReader(f)
                if r["SeriesCode"] == QUINTILES[0] and "YR1995" <= r["Year"] <= "YR2000"
                and r["DESCRIPTION"].endswith("income data.")}


def national_accounts(folder, codes):
    accounts = defaultdict(dict)
    for name in ("un2.xlsx", "un6.xlsx"):
        rows = spreadsheet(folder / name, None)
        price = "current prices" if name == "un2.xlsx" else "constant 2020 prices"
        if f"{price} in US Dollars" not in next(rows)[0]:
            raise ValueError(name)
        next(rows)
        years = next(rows)[3:]
        for number, _, indicator, *values in rows:
            if number not in codes or indicator not in (GDP, CONSUMPTION, INVESTMENT):
                continue
            if name == "un6.xlsx" and indicator != GDP:
                continue
            key = "real" if name == "un6.xlsx" else indicator
            entry = accounts[codes[number]]
            if key in entry:
                raise ValueError((number, key))
            entry[key] = {y: v for y, v in zip(years, values, strict=True)
                          if y and 1995 <= y <= 2000 and v is not None}
    return accounts


def build(folder, iso):
    countries = json.loads((CATALOG / "opening-calibration-2000.json").read_text())["countries"]
    panel = set(countries) - {"MNE", "SDS"}
    banks = {r["countryId"] for r in json.loads((CATALOG / "banking-2000.json").read_text())}
    records = {}

    def add(code, field, source, value, year=2000):
        if code not in panel or field in countries[code] or value is None:
            return
        values = value if isinstance(value, list) else [value]
        if (code, field) in records or not all(math.isfinite(x) for x in values):
            raise ValueError((code, field, value))
        records[code, field] = dict(country=code, field=field, source=source, year=year,
                                    values=[round(x, 9) for x in values])

    codes = {int(r["numeric"]): r["alpha_3"] for r in json.loads(iso.read_text())["3166-1"]}
    codes.update({412: "KOS", 275: "PSX"})
    accounts = national_accounts(folder, codes)
    for code, entry in accounts.items():
        gdp = entry.get(GDP, {}).get(2000)
        if gdp and gdp > 0:
            for item, field in ((CONSUMPTION, "consumptionShare"), (INVESTMENT, "investmentShare")):
                value = entry.get(item, {}).get(2000)
                if value and .01 <= value / gdp <= 2:
                    add(code, field, "UNSD-2", value / gdp)
        real = entry.get("real", {})
        rates = {y: real[y] / real[y - 1] - 1 for y in range(1996, 2001)
                 if real.get(y) and real.get(y - 1)}
        if 2000 in rates:
            add(code, "openingGrowth", "UNSD-6", rates.pop(2000))
        if len(rates) >= 3:
            add(code, "preOpeningGrowth", "UNSD-6", statistics.median(rates.values()), max(rates))

    rows = spreadsheet(folder / "na11.xlsx", "Data")
    columns = next(rows)
    for row in rows:
        a = dict(zip(columns, row, strict=True))
        if a["countrycode"] == "TWN" and a["year"] == 2000:
            add("TWN", "consumptionShare", "PWT11-NA", a["v_c"] / a["v_gdp"])
            add("TWN", "investmentShare", "PWT11-NA", a["v_gfcf"] / a["v_gdp"])
    rates = json.loads((folder / "growth.json").read_text())["values"]["NGDP_RPCH"]["TWN"]
    add("TWN", "preOpeningGrowth", "WEO", statistics.median(rates[str(y)] for y in range(1996, 2000)) / 100, 1999)
    add("TWN", "openingGrowth", "WEO", rates["2000"] / 100)
    rows = spreadsheet(folder / "pwt11.xlsx", "Data")
    columns = next(rows)
    for row in rows:
        a = dict(zip(columns, row, strict=True))
        if a["year"] == 2000:
            add(a["countrycode"], "productivity", "PWT11", a["ctfp"])

    with (folder / "hours.csv").open() as f:
        for row in csv.DictReader(f):
            if (row["time"] == "2000" and row["indicator"] == "HOW_TEMP_SEX_ECO_NB"
                    and row["sex"] == "SEX_T" and row["classif1"] == "ECO_SECTOR_TOTAL"
                    and row["obs_status"] in {"", "E"} and row["obs_value"]):
                add(row["ref_area"], "monthlyHours", "ILOSTAT", float(row["obs_value"]) * 52 / 12)

    wdi = annual(folder / "wdi.zip", {"FD.AST.PRVT.GD.ZS", "NY.GNS.ICTR.ZS", "GB.XPD.RSDV.GD.ZS", *QUINTILES}, panel)
    gfdd = annual(folder / "gfdd.zip", {"GFDD.DI.01", "GFDD.SI.02", "GFDD.SI.03"}, panel)
    surveys = income_surveys(folder / "wdi.zip")
    for code in sorted(panel):
        # Exclude later breakaway territories and surveys for only one part of a union.
        if code in {"SDN", "SRB"}:
            continue
        obs, bank = defaultdict(dict, wdi[code]), gfdd[code]
        if code not in banks:
            credit = obs["FD.AST.PRVT.GD.ZS"].get(2000)
            if credit is not None:
                add(code, "privateCreditShare", "WDI-bank", credit / 100)
            elif bank.get("GFDD.DI.01"):
                year = max(bank["GFDD.DI.01"])
                if year >= 1997:
                    add(code, "privateCreditShare", "GFDD-bank", bank["GFDD.DI.01"][year] / 100, year)
            for series, field in (("GFDD.SI.03", "bankCapitalShare"), ("GFDD.SI.02", "nonperformingShare")):
                ratio = bank.get(series, {}).get(2000)
                if ratio is not None:
                    add(code, field, "GFDD", round(ratio, 1) / 100)
        research = obs["GB.XPD.RSDV.GD.ZS"]
        if research and max(research) >= 1997:
            add(code, "researchOutputShare", "WDI", research[max(research)] / 100, max(research))
        if 2000 in obs["NY.GNS.ICTR.ZS"]:
            add(code, "grossSavingShare", "WDI", obs["NY.GNS.ICTR.ZS"][2000] / 100)
        for year in range(2000, 1994, -1):
            if (code, year) not in surveys or not all(year in obs[key] for key in QUINTILES):
                continue
            shares = [obs[key][year] / 100 for key in QUINTILES]
            if min(shares) <= 0 or sorted(shares) != shares or abs(1 - sum(shares)) > .003:
                raise ValueError((code, year, shares))
            add(code, "incomeShares", "WDI", shares, year)
            break

    with (folder / "saving.csv").open() as file:
        for r in csv.DictReader(file):
            if not r["OBS_VALUE"]:
                continue
            if (r["INDICATOR"], r["TIME_PERIOD"], r["FREQUENCY"], r["SCALE"]) != ("NGSD_NGDP", "2000", "A", "0"):
                raise ValueError("Unexpected IMF series")
            code = r["COUNTRY"]
            if (code, "grossSavingShare") not in records and code not in {"SDN", "SRB"}:
                add(code, "grossSavingShare", "WEO", float(r["OBS_VALUE"]) / 100)
    sources = {r["source"] for r in records.values()}
    if not {"GFDD", "GFDD-bank", "ILOSTAT", "PWT11", "PWT11-NA", "UNSD-2",
            "UNSD-6", "WDI", "WDI-bank", "WEO"} <= sources:
        raise ValueError(f"Incomplete opening survey, only found {sources}")
    return [records[k] for k in sorted(records)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--iso", type=Path, default=Path("/usr/share/iso-codes/json/iso_3166-1.json"))
    parser.add_argument("--out", type=Path, default=CATALOG / "opening-economy-2000.json")
    args = parser.parse_args()
    records = build(args.folder, args.iso)
    args.out.write_text("[\n  " + ",\n  ".join(json.dumps(r) for r in records) + "\n]\n")


if __name__ == "__main__":
    main()
