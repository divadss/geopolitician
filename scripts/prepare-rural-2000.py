"""Rebuild World 2000 rural, utilities and child survival inputs from WDI bulk archives."""
import csv
import io
import json
import sys
import zipfile
from pathlib import Path
from urllib.request import urlopen

root = Path(__file__).resolve().parents[1]
cache = Path(sys.argv[1]) if len(sys.argv) > 1 else None
countries = {r["id"] for r in json.loads((root / "data/scenarios/00-world.json").read_text())["countries"]}
data = {code: {} for code in sorted(countries)}
series = {"farm": "SL.AGR.EMPL.ZS", "industry": "SL.IND.EMPL.ZS", "services": "SL.SRV.EMPL.ZS",
          "electricity": "EG.ELC.ACCS.ZS", "water": "SH.H2O.BASW.ZS", "mortality": "SH.DYN.MORT",
          "farmOutput": "NV.AGR.TOTL.ZS"}
for key, indicator in series.items():
    path = cache / (indicator + ".csv.zip") if cache else None
    if path and path.exists():
        content = path.read_bytes()
    else:
        with urlopen(f"https://api.worldbank.org/v2/en/indicator/{indicator}?downloadformat=csv", timeout=90) as response:
            content = response.read()
    with zipfile.ZipFile(io.BytesIO(content)) as archive:
        raw = archive.read(next(n for n in archive.namelist() if n.startswith("API_"))).decode("utf-8-sig")
    for row in csv.DictReader(io.StringIO(raw[raw.index('"Country Name"'):])):
        code = row["Country Code"]
        if code not in data or not row["2000"]:
            continue
        if key == "mortality":
            data[code][key] = [round(float(row[str(y)]) / 1000, 7) for y in range(2000, 2025) if row.get(str(y))]
            assert all(row[str(y)] for y in range(2000, 2000 + len(data[code][key])))
        else:
            data[code][key] = round(min(1, max(0, float(row["2000"]) / 100)), 7)
for row in data.values():
    if all(key in row for key in ("farm", "industry", "services")):
        total = sum(row[key] for key in ("farm", "industry", "services"))
        assert abs(total - 1) < .02
        for key in ("farm", "industry", "services"):
            row[key] = round(row[key] / total, 7)
for key in series:
    print(key, sum(key in row for row in data.values()))
(root / "data/catalogs/rural-2000.json").write_text(json.dumps({k: v for k, v in data.items() if v}, indent=2) + "\n")
