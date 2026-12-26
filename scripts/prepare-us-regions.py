"""Rebuild USA 2000 state baselines. Python 3 + lxml. Optional directory of cached source files."""
import csv
import io
import json
import re
import sys
import zipfile
from pathlib import Path
from urllib.request import urlopen
from lxml import html

root = Path(__file__).resolve().parents[1]
folder = Path(sys.argv[1]) if len(sys.argv) > 1 else None
bea = 'https://apps.bea.gov/regional/zip/'
census = 'https://www2.census.gov/programs-surveys/decennial/tables/time-series/'
sources = {
    'lab': 'https://download.bls.gov/pub/time.series/la/la.data.2.AllStatesU',
    'gdp.zip': bea + 'SAGDP.zip', 'income.zip': bea + 'SAINC.zip',
    'rent': census + 'coh-grossrents/grossrents-unadj.txt',
    'price': census + 'coh-values/values-unadj.txt',
    'votes96': 'https://en.wikipedia.org/wiki/1996_United_States_presidential_election',
    'sen99': 'https://en.wikipedia.org/wiki/106th_United_States_Congress',
    'historic': 'https://www.archives.gov/electoral-college/1996'
}


def fetch(key):
    if folder and (folder / key).exists():
        return (folder / key).read_bytes()
    with urlopen(sources[key], timeout=90) as response:
        return response.read()


def archive(key, series):
    result = {}
    z = zipfile.ZipFile(io.BytesIO(fetch(key)))
    file = next(n for n in z.namelist() if n.startswith(series + '__ALL_AREAS_') and n.endswith('.csv'))
    for row in csv.DictReader(io.StringIO(z.read(file).decode('latin1')), skipinitialspace=True):
        if row.get('2000') and row['GeoFIPS'].endswith('000'):
            fips = row['GeoFIPS'][:2]
            name = row['GeoName'].strip().rstrip(' *')
            result.setdefault(name, {'id': fips})[int(row['LineCode'])] = float(row['2000']) if row['2000'][0].isdigit() else 0
    return result


gdp = archive('gdp.zip', 'SAGDP2')
personal = archive('income.zip', 'SAINC1')
wages = archive('income.zip', 'SAINC4')
la = {}
for row in fetch('lab').decode().splitlines():
    fields = row.split()
    if fields[0].startswith('LAUST') and fields[1:3] == ['2000', 'M13']:
        la.setdefault(fields[0][5:7], {})[int(fields[0][-2:])] = float(fields[3])


def housing(key):
    return [int(x.replace(',', '')) for x in re.findall(r'^[^$\n]*\$([\d,]+)', fetch(key).decode('latin1'), re.M)]


rent, prices = housing('rent'), housing('price')
assert len(rent) == len(prices) == 52
votes = html.fromstring(fetch('votes96'))
table = next(t for t in votes.xpath('//table') if 'Bob Dole' in t.text_content() and len(t.xpath('.//tr')) > 50)
senate = html.fromstring(fetch('sen99').decode())
classes = {}
for z in senate.xpath('//dl'):
    name = z.getprevious().text_content().split('[')[0].strip() if z.getprevious() is not None else ''
    senators = re.findall(r'▌([123])\. [^\n]*?\(([DR])(?:-NPL|FL)?\)', z.text_content())
    if len(senators) == 2 and len(z.xpath("./dd")) == 2 and name not in classes:
        classes[name] = {n: 'US1' if p == 'D' else 'US8' for n, p in senators}
seats = {}
for row in html.fromstring(fetch('historic')).xpath('//tr'):
    cells = [x.text_content().strip() for x in row.xpath('./td')]
    if len(cells) >= 2 and cells[1].isdigit():
        seats[cells[0]] = int(cells[1])

states = {}
for tr in table.xpath('.//tr'):
    cells = [x.text_content().strip() for x in tr.xpath('./td|./th')]
    if len(cells) < 10 or not re.fullmatch('[A-Z]{2}', cells[-1]) or cells[-1] == 'US':
        continue
    name = 'District of Columbia' if cells[-1] == 'DC' else cells[0].rstrip('†')
    dem, rep = (int(cells[i].replace(',', '')) for i in [2, 5])
    seats96 = seats[name] if name in ('Maine', 'Nebraska') else int(cells[1])
    assert seats96 == seats[name], (name,seats96,seats[name])
    data = gdp[name]
    labor = la[data['id']]
    total = data[1]
    industries = {'Mining': data[6], 'Vehicles': data[21], 'Electronics': data[19],
                  'IT and communications': data[45] + data[62], 'Finance': data[51],
                  'Tourism': data[80], 'Agriculture': data[3], 'Chemicals': data[32],
                  'Machinery': data[18], 'Transport': data[36]}
    def relative(sector):
        us = gdp['United States']
        codes = {'IT and communications': [45, 62], 'Mining': [6], 'Vehicles': [21], 'Electronics': [19],
                 'Finance': [51], 'Tourism': [80], 'Agriculture': [3], 'Chemicals': [32],
                 'Machinery': [18], 'Transport': [36]}
        return industries[sector] / total / (sum(us[k] for k in codes[sector]) / us[1])
    sector = max(industries, key=lambda k: relative(k) * min(1, industries[k] / total * 50))
    index = len(states) + 1
    states['US-' + cells[-1]] = dict(
        seats=seats96 - 2 if cells[-1] != 'DC' else 0, senate=classes.get(name, {}),
        democratic=round(dem / (dem + rep), 6), jobless=round(labor[3] / 100, 4), participation=round(labor[8] / 100, 4),
        laborForce=int(labor[6]), perCapita=int(personal[name][3]),
        earnings=round(wages[name][50] * 1e6 / labor[5]), rent=rent[index], price=prices[index],
        industry=round(sum(data[i] for i in (6, 10, 11, 12)) / total, 6),
        tech=round((data[19] + data[45] + data[62]) / total, 6), lodging=data[80],
        sector=sector, concentration=round(min(8, relative(sector)), 4))
assert len(states) == 51 and sum(r['seats'] for r in states.values()) == 435
assert sum(len(r['senate']) for r in states.values()) == 100
assert [sum(str(k) in r['senate'] for r in states.values()) for k in (1, 2, 3)] == [33, 33, 34]
assert sum(list(r['senate'].values()).count('US1') for r in states.values()) == 45
assert states['US-CA']['rent'] == 747 and states['US-NY']['rent'] == 672
assert all(r['lodging'] and r['perCapita'] and r['earnings'] for r in states.values())
# The previous presidential result, congressional districts and Senate
# classes form a political map. Economic traits can move to another country
# without carrying the former US congressional mandate with them.
members = {}
for code, info in states.items():
    members[code] = dict(seats=info.pop("seats"), senate=info.pop("senate"), firstShare=info.pop("democratic"))
    if code in ("US-ME", "US-NE"):
        members[code]["byDistrict"] = True
    if code == "US-DC":
        members[code]["fixedElectors"] = 3
federal = dict(censusYear=1990, censusInterval=10, first="US1", second="US8", firstShare=.547,
               referenceYear=1996, countMonth=1, countDay=6, states=dict(sorted(members.items())))
path = root / 'data/catalogs/assemblies-2000.json'
lines = path.read_text().splitlines(keepends=True)
assembly = json.loads("".join(lines))["USA"]
assembly["map"] = {"federal": federal}
index = next(n for n, line in enumerate(lines) if line.startswith('  "USA": '))
suffix = ",\n" if lines[index].endswith(",\n") else "\n"
lines[index] = '  "USA": ' + json.dumps(assembly, ensure_ascii=False, separators=(",", ":")) + suffix
path.write_text("".join(lines))
(root / 'data/catalogs/usa-2000.json').write_text(json.dumps(states, indent=2, sort_keys=True) + '\n')
