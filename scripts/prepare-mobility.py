"""Rebuild the reduced 2000 matrix. Usage: python scripts/prepare-mobility.py [file.feather] (pyarrow)."""
from collections import Counter, defaultdict
from pathlib import Path
import json
import sys
import urllib.request

import pyarrow.feather

ROOT = Path(__file__).resolve().parents[1]
SOURCE = 'https://catalog.ourworldindata.org/garden/un/2025-03-12/migrant_stock/migrant_stock_dest_origin.feather'
names = {x['name']: x['id'] for x in json.loads((ROOT / 'web/public/maps/atlas.json').read_text())['countries']}
names.update({
    'Bahamas': 'BHS', 'China': 'CHN', 'Congo': 'COG', "Cote d'Ivoire": 'CIV',
    'Democratic Republic of Congo': 'COD', 'Eswatini': 'SWZ', 'Gambia': 'GMB',
    'Micronesia (country)': 'FSM', 'Montenegro': 'SRB', 'North Macedonia': 'MKD',
    'Sao Tome and Principe': 'STP', 'Serbia': 'SRB', 'South Sudan': 'SDN',
    'United States': 'USA', 'Vatican': 'VAT',
})
if len(sys.argv) > 1:
    source = sys.argv[1]
else:
    from io import BytesIO
    source = BytesIO(urllib.request.urlopen(SOURCE, timeout=60).read())
matrix = Counter()
for row in pyarrow.feather.read_table(source).to_pylist():
    home, host = names.get(row['country_origin']), names.get(row['country_destination'])
    if row['year'] == 2000 and home and host and home != host and row['migrants_all_sexes']:
        matrix[home, host] += row['migrants_all_sexes']

# Bound the monthly network cost, retaining small origins and destinations.
kept = set()
for i, limit in [(0, 4), (1, 10)]:
    groups = defaultdict(list)
    for pair, n in matrix.items():
        groups[pair[i]].append((-n, pair))
    for group in groups.values():
        kept.update(pair for _, pair in sorted(group)[:limit])
rows = [dict(home=a, host=b, residents=matrix[a, b]) for a, b in sorted(kept)]
print(len(rows), sum(row['residents'] for row in rows), '/', sum(matrix.values()))
(ROOT / 'data/catalogs/migrant-stock-2000.json').write_text('[\n' + ',\n'.join(json.dumps(row, separators=(',', ':')) for row in rows) + '\n]\n')
