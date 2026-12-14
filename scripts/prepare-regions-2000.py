"""Rebuild regional weights. Optional argument is a directory of cached Eurostat JSON-stat replies."""
import json
import sys
from pathlib import Path
from urllib.request import urlopen
from collections import defaultdict

root = Path(__file__).resolve().parents[1]
cache = Path(sys.argv[1]) if len(sys.argv) > 1 else None
regions = {r['id']: r for c in json.loads((root / 'data/scenarios/00-world.json').read_text())['countries']
           for r in c['regions']}


def series(query, **selection):
    file = cache / (query.translate(str.maketrans('?&=', '___')) + '.json') if cache else None
    if file and file.exists():
        data = json.loads(file.read_text())
    else:
        with urlopen('https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/' + query, timeout=60) as response:
            data = json.load(response)
    def value(code):
        offset = 0
        for axis, size in zip(data['id'], data['size']):
            index = data['dimension'][axis]['category']['index']
            if axis == 'geo':
                i = index[code]
            elif axis in selection:
                i = index[selection[axis]]
            else:
                assert size == 1
                i = 0
            offset = offset * size + i
        return data['value'].get(str(offset))
    return {k: v for k in data['dimension']['geo']['category']['index'] if (v := value(k)) is not None}


gdp = series('nama_10r_3gdp?time=2000&unit=EUR_HAB')
unemployment = series('lfst_r_lfu3rt?time=2000&sex=T&age=Y15-74&isced11=TOTAL')
activity = series('lfst_r_lfp2actrt?time=2000&sex=T&age=Y15-64')
gva = 'nama_10r_3gva?time=2000&nace_r2=B-E&nace_r2=TOTAL'
output = series(gva, unit='CP_MEUR', nace_r2='TOTAL')
industry = series(gva, unit='CP_MEUR', nace_r2='B-E')
beds = series('tour_cap_nuts3?time=2000&unit=NR&accommod=BEDPL&nace_r2=I551-I553')
visits = series('tour_occ_arn2?time=2000&c_resid=FOR&nace_r2=I551-I553&unit=NR')
nights = series('tour_occ_nin2?time=2000&c_resid=FOR&nace_r2=I551-I553&unit=NR')
mapping = {}


def link(prefix, pairs, country=None):
    for pair in pairs.split():
        area, ids = pair.split(':')
        for suffix in ids.split(','):
            key = prefix + '-' + suffix if '-' not in suffix else suffix
            assert key in regions and key not in mapping, key
            mapping[key] = (country or prefix) + area


# Province of the same name where possible. Prefer the larger area for split historic boundaries.
link('IT', '''C11:TO C12:VC C13:BI C14:VB C15:NO C16:CN C17:AT C18:AL C20:AO C31:IM C32:SV C33:GE C34:SP
C41:VA C42:CO C43:LC C44:SO C46:BG C47:BS C48:PV C49:LO C4A:CR C4B:MN C4C:MI C4D:MB
F11:AQ F12:TE F13:PE F14:CH F21:IS F22:CB F31:CE F32:BN F33:NA F34:AV F35:SA F43:TA F44:BR F45:LE
F46:FG F47:BA F48:BT F51:PZ F52:MT F61:CS F62:KR F63:CZ F64:VV F65:RC
G11:TP G12:PA G13:ME G14:AG G15:CL G16:EN G17:CT G18:RG G19:SR G2:SS,NU,CA,OR,OG,OT,CI,VS
H10:BZ H20:TN H31:VR H32:VI H33:BL H34:TV H35:VE H36:PD H37:RO H41:PN H42:UD H43:GO H44:TS
H51:PC H52:PR H53:RE H54:MO H55:BO H56:FE H57:RA H58:FC H59:RN
I11:MS I12:LU I13:PT I14:FI I15:PO I16:LI I17:PI I18:AR I19:SI I1A:GR I21:PG I22:TR
I31:PU I32:AN I33:MC I34:AP I35:FM I41:VT I42:RI I43:RM I44:LT I45:FR''')
link('ES', '''11:C,LU,OR,PO 12:O 13:S 21:VI,SS,BI 22:NA 23:LO 24:HU,TE,Z 30:M
41:AV,BU,LE,P,SA,SG,SO,VA,ZA 42:AB,CR,CU,GU,TO 43:BA,CC 51:B,GI,L,T 52:A,CS,V 53:PM
61:AL,CA,CO,GR,H,J,MA,SE 62:MU 63:CE 64:ML 70:GC,TF''')
link('GR', '30:A1 41:K 42:L 43:M 51:A 52:B 53:C 54:D 61:E 62:F 63:G 64:H 65:J', 'EL')
link('PT', '11:03,04,13,16,17 15:08 19:01,05,06,09,18 1A:11 1B:15 1C:02,07,12 1D:10,14 20:20 30:30')
link('AT', '11:1 12:3 13:9 21:2 22:6 31:4 32:5 33:7 34:8')
link('BE', '10:BRU 21:VAN 22:VLI 23:VOV 24:VBR 25:VWV 31:WBR 32:WHT 33:WLG 34:WLX 35:WNA')
link('DE', '1:BW 2:BY 3:BE 4:BB 5:HB 6:HH 7:HE 8:MV 9:NI A:NW B:RP C:SL D:SN E:ST F:SH G:TH')
link('PL', '9:MZ 21:MA 22:SL 41:WP 42:ZP 43:LB 51:DS 52:OP 61:KP 62:WN 63:PM 71:LD 72:SK 81:LU 82:PK 84:PD')
link('HR', '021:07 022:10 023:HRV-1604 024:HRV-1602 025:14 026:16 027:04 028:03 031:08 032:09 033:13 034:15 035:17 036:18 037:19 050:21 061:20 062:05 063:06 064:02 065:01')
link('FR', '''10:77,78,91,93,95 B0:18,28,36,37,41,45 C1:21,58,71,89 C2:25,39,70,90 D1:14,50,61 D2:27,76
E1:59,62 E2:02,60,80 F1:67,68 F2:08,10,51,52 F3:54,55,57,88 G0:44,49,53,72,85 H0:22,29,35,56
I1:24,33,40,47,64 I2:19,23,87 I3:16,17,79,86 J1:11,30,34,48,66 J2:09,12,31,32,46,65,81,82
K1:03,15,43,63 K2:01,07,26,38,42,69,73,74 L0:04,05,06,13,83,84 M0:2A,2B''')

islands = {'ITG1','ITG2','FRM0','PT20','PT30','ES53','ES70','EL41','EL42','EL43','EL62'}
resorts = set('IT-VE IT-RN IT-VR IT-FI IT-SI IT-BZ IT-TN IT-NA IT-SA IT-RM IT-OT IT-SS IT-ME IT-RA ES-MA ES-A ES-GI ES-T ES-B ES-PM ES-TF ES-GC HR-18 HR-19 HR-17 HR-08 HR-13 FR-06 FR-83 FR-74 FR-73 PT-08 AT-7 AT-5 GR-L GR-M'.split())
# Some series still use the 2010 boundaries. Match equivalent areas, combining districts
# before allocating a total so that one archived observation is never spent twice.
legacy = dict(zip(
    'FRB0 FRC1 FRC2 FRD1 FRD2 FRE1 FRE2 FRF1 FRF2 FRF3 FRG0 FRH0 FRI1 FRI2 FRI3 FRJ1 FRJ2 FRK1 FRK2 FRL0 FRM0'.split(),
    'FR24 FR26 FR43 FR25 FR23 FR30 FR22 FR42 FR21 FR41 FR51 FR52 FR61 FR63 FR53 FR81 FR62 FR72 FR71 FR82 FR83'.split(), strict=True))
legacy.update({'PL9':'PL12', 'PL71':'PL11', 'PL72':'PL33', 'PL81':'PL31', 'PL82':'PL32', 'PL84':'PL34',
               'PT19':'PT16', 'PT1A':'PT17', 'PT1B':'PT17', 'PT1C':'PT18', 'PT1D':'PT16',
               'HR02':'HR04', 'HR05':'HR04', 'HR06':'HR04'})
old_greece = {'EL51':'EL11', 'EL52':'EL12', 'EL54':'EL21', 'EL61':'EL14', 'EL62':'EL22',
              'EL63':'EL23', 'EL64':'EL24', 'EL65':'EL25'}
for new, old in old_greece.items():
    if new not in beds and old in beds:
        beds[new] = beds[old]

catalog = {}
groups = defaultdict(list)
for key, code in mapping.items():
    area = code[:4]
    older = legacy.get(area, area)
    groups[older if area not in visits and older in visits else area].append(key)
    labour = older if area not in activity and older in activity else area
    row = catalog[key] = {'area': code}
    if visits.get(code[:2]):
        row['nationalVisits'] = visits[code[:2]]
    if code in gdp or area in gdp:
        row['income'] = gdp.get(code, gdp.get(area))
    if area in unemployment or older in unemployment:
        row['unemployment'] = unemployment.get(area, unemployment.get(older)) / 100
    if labour in activity:
        row['activity'] = activity[labour] / 100
    branch = code if code in industry and output.get(code) else area
    if branch in industry and output.get(branch):
        row['industry'] = round(industry[branch] / output[branch], 6)
    if area in islands:
        row['island'] = area
    if key in resorts:
        row['resort'] = True

for area, keys in groups.items():
    # Keep reported bed counts. Split any residual only among the unobserved districts.
    direct = {k: beds[mapping[k]] for k in keys if mapping[k] in beds and
              (len(mapping[k]) == 5 or len(keys) == 1)}
    rest = [k for k in keys if k not in direct]
    residual = beds.get(area, 0) - sum(direct.values())
    def weight(k):
        return regions[k]['population'] * (4 if k in resorts else 1)
    total = sum(weight(k) for k in rest)
    for k in keys:
        if k in direct:
            catalog[k]['beds'] = direct[k]
        elif residual > 0 and total:
            catalog[k]['beds'] = round(residual * weight(k) / total)
            catalog[k]['allocated'] = True
    basis = {k: catalog[k].get('beds', weight(k) * .05) for k in keys}
    if visits.get(area) and sum(basis.values()):
        for k in keys:
            catalog[k]['visits'] = round(visits[area] * basis[k] / sum(basis.values()))
            if nights.get(area):
                catalog[k]['stay'] = round(nights[area] / visits[area], 2)
for row in catalog.values():
    for field in ('activity','unemployment'):
        if field in row:
            row[field] = round(row[field], 5)
assert sum(k.startswith('IT-') for k in catalog) == 110
(root / 'data/catalogs/regions-2000.json').write_text(json.dumps(catalog, indent=2, sort_keys=True) + '\n')
