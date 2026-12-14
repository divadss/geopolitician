"""Rebuild the opening cross-country exposure data from WDI. Optional cache directory."""
import json
from pathlib import Path
import sys
from urllib.request import urlopen

root = Path(__file__).resolve().parents[1]
cache = Path(sys.argv[1]) if len(sys.argv) > 1 else None
countries = json.loads((root / 'data/scenarios/00-world.json').read_text())['countries']
codes = {'PSX': 'PSE', 'KOS': 'XKX', 'SDS': 'SSD'}


def series(code):
    path = cache / (code + '.json') if cache else None
    if path and path.exists():
        data = json.loads(path.read_text())
    else:
        with urlopen(f'https://api.worldbank.org/v2/country/all/indicator/{code}?date=2000:2005&format=json&per_page=2000', timeout=60) as response:
            data = json.load(response)
    assert data[0]['pages'] == 1 and data[1][0]['indicator']['id'] == code
    return {r['countryiso3code']: r['value'] for r in data[1] if r['date'] == '2000' and r['value'] is not None}


fields = dict(arrivals='ST.INT.ARVL', departures='ST.INT.DPRT', spending='ST.INT.TVLR.CD',
              agriculture='NV.AGR.TOTL.ZS', manufacturing='NV.IND.MANF.ZS',
              stress='ER.H2O.FWST.ZS', digital='BX.GSR.CCIS.CD', royalties='BX.GSR.ROYL.CD',
              electronics='TX.VAL.ICTG.ZS.UN')
data = {k: series(v) for k, v in fields.items()}
gdp = series('NY.GDP.MKTP.CD')
output = {}
for country in countries:
    name = country['id']
    iso = codes.get(name, name)
    row = {}
    for key, values in data.items():
        value = values.get(iso)
        if value is None or value < 0:
            continue
        if key in ['digital', 'royalties']:
            if not gdp.get(iso):
                continue
            row[key] = round(value / gdp[iso], 7)
        elif key in ['arrivals', 'departures', 'spending']:
            row[key] = round(value)
        else:
            row[key] = round(value / 100, 7)
    output[name] = row
(root / 'data/catalogs/exposure-2000.json').write_text(json.dumps(output, sort_keys=True, indent=2) + '\n')
