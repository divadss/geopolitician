"""Rebuild Russian regional inputs. Optionally supply a folder with economy.zip and demog.zip."""
import csv
import io
import json
import sys
import zipfile
from pathlib import Path
from urllib.request import urlopen

root = Path(__file__).resolve().parents[1]
catalog = root / 'data/catalogs'
economy = 'valentinateslenko/characteristics-of-russian-regions'
demography = 'dwdkills/russian-demography'
source = 'https://www.kaggle.com/datasets/'


def rows(name, slug, delimiter):
    if len(sys.argv) > 1:
        data = (Path(sys.argv[1]) / (name + '.zip')).read_bytes()
    else:
        with urlopen('https://api.kaggle.com/v1/datasets/download/' + slug, timeout=60) as f:
            data = f.read()
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        raw = archive.read(next(n for n in archive.namelist() if n.endswith('.csv')))
    return [v for v in csv.DictReader(io.StringIO(raw.decode('utf-8-sig')), delimiter=delimiter) if v['year'] == '2000']


def update(file, section, extra):
    # Preserve the precision and formatting of unrelated countries.
    path = catalog / (file + '.json')
    text = path.read_text()
    start = text.index('{', text.index('"' + section + '":') if section else 0)
    old, end = json.JSONDecoder().raw_decode(text, start)
    before = text[start:end-1].rstrip()
    for key in extra:
        if key in old:
            pos = before.index('"' + key + '":')
            _, stop = json.JSONDecoder().raw_decode(before, before.index(':', pos)+2)
            before = before[:before.rindex(',', 0, pos)] + before[stop:]
    content = json.dumps(extra, ensure_ascii=False, indent=2)[2:-2]
    space = '  ' if section else ''
    result = text[:start] + before + ',\n' + space + content.replace('\n', '\n' + space) + '\n' + space + text[end-1:]
    assert json.JSONDecoder().raw_decode(result, start)[0] == {**old, **extra}
    path.write_text(result)


world = json.loads((root / 'data/scenarios/00-world.json').read_text())
areas = {t['id']: t for t in next(c for c in world['countries'] if c['id'] == 'RUS')['regions']}
# Keys denote game polygons. In this atlas RU-MOS is the city.
codes = """AD ALT AMU ARK AST BA BEL BRY BU VLA VGG VLG VOR DA YEV ZAB IVA IN IRK KB KGD KL KLU KAM KC KR KEM KIR
KOS KDA KYA KGN KRS LEN LIP MAG ME MO MOS MOW MUR NEN NIZ NGR NVS OMS ORE ORL PNZ PER PRI PSK AL KO TY ROS RYA SAM
SPE SAR SAK SVE SE SMO STA TAM TA TVE TOM TUL TYU UD ULY KHA KK KHM CHE CE CU CHU SA YAN YAR""".split()
vital = [v for v in rows('demog', demography, ',') if v['region'] not in ('Republic of Crimea', 'Sevastopol')]
assert {'RU-' + k for k in codes} == areas.keys() - {'RUS+99?'}
rates, profiles, gdp = {}, {}, {}
accounts = rows('economy', economy, ';')
for code, row in zip(codes, vital, strict=True):
    key = 'RU-' + code
    name = row['region']
    assert areas[key]['name'].split()[0] in name.replace('–', '-') or code in ('BA', 'KB', 'KR', 'KHM', 'SA')
    if row['birth_rate'] and row['death_rate']:
        rates[key] = dict(name=name, source='rus-demography', birthsPerThousand=float(row['birth_rate']),
                          deathsPerThousand=float(row['death_rate']))
    econ_name = name.removeprefix('Republic of ') + (' Republic' if name.startswith('Republic of ') else '')
    # The second row labelled Rostov has the wrong area. Do not silently assign it to Dagestan.
    matches = [q for q in accounts if q['region'].strip() == econ_name and q['vrp']
               and (code != 'ROS' or float(q['square']) > 90)]
    profile = dict(area=key, urban=float(row['urbanization']) / 100) if row['urbanization'] else dict(area=key)
    if matches:
        rec, = matches
        gdp[key] = float(rec['vrp'])
        profile['activity'] = round(min(.75, max(.3, float(rec['occ']) * 1000 / areas[key]['population'])), 6)
    profiles[key] = profile
print('GRP', len(gdp), 'Vital rates', len(rates), 'Excluded GRP', sorted(areas.keys()-gdp.keys()))
assert len(gdp) == 81 and len(rates) == 82
update('regional-output-2000', 'countries', {'RUS': dict(sourceUrl=source+economy, unit='million RUB',
       regionalGdp=gdp, excludedRegions=sorted(areas.keys()-gdp.keys()))})
update('regional-vital-rates-2000', 'sources', {'rus-demography': dict(publisher='Dwdkills', url=source+demography,
       title='Russian Demography Data (1990–2017)', coverage='2000, rates per 1,000 residents, 82 comparable regions')})
update('regional-vital-rates-2000', 'regions', rates)
update('regions-2000', None, profiles)

# Indicative siting of generator fleets. Only relative weights are used, never extra production.
locations = ['KEM KYA IRK NVS PRI CHE SVE ZAB ROS', 'TYU KHM YAN MOW MOS TA SAM SVE SPE PER BA',
             'SAK KAM MAG CHU MUR KHA', 'LEN MUR TVE SMO KRS VOR SAR ULY SVE CHU',
             'IRK KYA KK AMU VGG SAM SAR DA SA', 'KGD KDA MUR', 'KDA STA AST', 'KAM KDA IRK']
mix = {key: [] for key in areas}
for index, group in enumerate(locations):
    nodes = ['RU-' + k for k in group.split()]
    weights = {k: (1.0 if k in nodes else 0.0) + (reg['population'] / 40e6 if index in (0, 1, 2) else 0)
               for k, reg in areas.items()}
    if index == 3:
        weights.update(dict(zip(nodes, [4, 1.76, 2, 3, 4, 1.83, 4, .012, .6, .048], strict=True)))
    if index == 4:
        weights.update(dict(zip(nodes, [11, 6, 6.4, 1.33, 2.54, 2.3, 1.36, 1, .68], strict=True)))
    total = sum(weights.values())
    for k in areas:
        mix[k].append(round(weights[k]/total, 12))
update('energy-network-2000', 'regional', {'RUS': dict(mix=mix, sites=['RU-'+v.split()[0] for v in locations])})
