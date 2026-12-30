"""Rebuild the year 2000 endowments from local World Bank JSON and FAOSTAT ZIP downloads."""
import csv
import json
import sys
import zipfile
from collections import defaultdict
from pathlib import Path

root = Path(__file__).resolve().parents[1] / 'data/catalogs'
raw = Path(sys.argv[1])
iso = {r['numeric']: r['alpha_3'] for r in json.loads(
    Path('/usr/share/iso-codes/json/iso_3166-1.json').read_text())['3166-1']}
rows = defaultdict(dict)
for series, key in {
    'AG.LND.ARBL.HA': 'arable', 'AG.LND.AGRI.K2': 'farms', 'AG.LND.CROP.ZS': 'perennials',
    'AG.LND.TOTL.K2': 'area', 'AG.LND.FRST.K2': 'forest', 'ER.FSH.AQUA.MT': 'aquaculture',
    'ER.FSH.PROD.MT': 'fish', 'AG.CON.FERT.ZS': 'intensity'
}.items():
    for item in json.loads((raw / (series + '.json')).read_text())[1]:
        code = item['countryiso3code']
        if code in iso.values() and item['date'] == '2000' and item['value'] is not None:
            rows[code][key] = round(max(0, item['value']), 4)

def extract(prefix, columns):
    with zipfile.ZipFile(next(raw.glob(prefix + '*.zip'))) as archive:
        with archive.open(next(k for k in archive.namelist() if '(Normalized)' in k)) as stream:
            for line in stream:
                if b',"2000","2000",' not in line or (prefix == 'FoodBalance' and b',"29' not in line):
                    continue
                data = next(csv.reader([line.decode('utf-8', 'replace')]))
                code = iso.get(data[1].lstrip("'"))
                extra = int(prefix in ('Value', 'FoodBalance'))
                key = columns.get((data[3], data[5 + extra]))
                if code and key and data[10 + extra]:
                    rows[code][key] = round(max(0, float(data[10 + extra])), 4)

extract('timber', {('1861','5127'): 'logs', ('1861','5616'): 'logImports', ('1861','5916'): 'logExports',
                   ('1864','5127'): 'fuel', ('1875','5510'): 'pulp', ('1876','5510'): 'paper',
                   ('1872','5516'): 'sawn'})
extract('Inputs', {('3102','5157'): 'nitrogen', ('3102','5510'): 'ammonia'})
extract('Value', {('2044','57'): 'animals', ('2041','57'): 'crops'})
extract('FoodBalance', {('2905','5521'): 'feed', ('2905','5301'): 'grainUse',
                        ('2905','5511'): 'grain', ('2905','5611'): 'grainImports',
                        ('2905','5911'): 'grainExports', ('2960','664'): 'fishKcal',
                        ('2901','664'): 'kcal', ('2941','664'): 'animalKcal'})
for r in rows.values():
    if 'area' in r:
        r['perennials'] = round(r.get('perennials', 0) * r['area'], 2)
        r['farms'] = round(100 * r.get('farms', 0), 2)
        r['area'] = round(100 * r['area'], 2)
    if 'forest' in r:
        r['forest'] = round(100 * r['forest'], 2)
    if 'nitrogen' in r and 'ammonia' not in r:
        r['ammonia'] = 0
result = {k:v for k,v in sorted(rows.items()) if v}
(root / 'primary-2000.json').write_text('{\n' + ',\n'.join(
    '  "' + k + '": ' + json.dumps(v, sort_keys=True, separators=(',', ':')) for k,v in result.items()) + '\n}\n')
print({k:sum(k in v for v in rows.values()) for k in sorted(set().union(*rows.values()))})
