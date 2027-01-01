"""Rebuild the World 2000 opening public accounts. See docs/calibration/public-finance.md.

--extract DIR reads the external source editions. A normal invocation needs only
the small, observed cross-section committed to data/research. No future series
or actual year-end balance is supplied to the simulation.
"""
import argparse
import csv
import io
import json
import math
import re
import runpy
import statistics
import unicodedata
import zipfile
from collections import Counter, defaultdict
from fractions import Fraction
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OBS = ROOT / "data/research/fiscal-opening.tsv"
CAT = ROOT / "data/catalogs/public-finance-2000.json"
SCENARIO = json.loads((ROOT / "data/scenarios/00-world.json").read_text())
NATIONS = {c['id']: c for c in SCENARIO["countries"]}
HISTORY = json.loads((ROOT / "data/catalogs/world-2000-profile.json").read_text())
CURRENCIES = HISTORY["currencies"]
UNITS = {c['id']: c['unitsPerDollar'] for c in SCENARIO['currencies']}
IDS = sorted(CURRENCIES)
# Geography of the opening scenario and aliases in the historical editions.
ALIASES = {"PSE": "PSX", "WBG": "PSX", "XKX": "KOS"}
NAMES = dict(BHS='Bahamas, The', GMB='Gambia, The', CIV="Cote d'Ivoire", COG='Congo, Republic of the',
             COD='Congo, Democratic Republic of the', CZE='Czech Republic', FSM='Micronesia, Federated States of',
             MKD='Macedonia, The Former Yugoslav Republic of', PRK='Korea, North', KOR='Korea, South',
             SWZ='Swaziland', USA='United States', VAT='Holy See (Vatican City)', SRB='Yugoslavia',
             MMR='Burma', CPV='Cape Verde', TUR='Turkey', LAO='Laos', TLS='East Timor', CHN='China')
WDI = {'GC.XPN.TOTL.GD.ZS': 'expense', 'GC.NFN.TOTL.GD.ZS': 'netCapital',
       'GC.NLD.TOTL.GD.ZS': 'netLending', 'GC.REV.XGRT.GD.ZS': 'own',
       'GC.REV.SOCL.ZS': 'contribPct', 'GC.TAX.GSRV.RV.ZS': 'goodsPct',
       'GC.TAX.YPKG.RV.ZS': 'directPct', 'GC.XPN.INTP.ZS': 'interestPct',
       'GC.XPN.TRFT.ZS': 'transfersPct', 'GC.XPN.COMP.ZS': 'payPct',
       'NE.CON.GOVT.ZS': 'consumption', 'SE.XPD.TOTL.GD.ZS': 'schools',
       'SH.XPD.GHED.GD.ZS': 'health', 'NY.GDP.MKTP.CD': 'gdpUsd',
       'NE.IMP.GNFS.ZS': 'importsPct', 'DC.ODA.TOTL.GN.ZS': 'donationsPct',
       'DT.ODA.ODAT.GN.ZS': 'receivedPct', 'ST.INT.RCPT.CD': 'tourism',
       'FP.CPI.TOTL.ZG': 'inflation', 'FM.LBL.BMNY.GD.ZS': 'moneyPct'}
WORLD = {'G1': 'receipts', 'G11': 'taxes', 'G1111': 'personal', 'G1112': 'company',
         'G113': 'property', 'G114': 'indirect', 'G1142': 'excise', 'G115': 'trade',
         'G121': 'insurance', 'G13': 'grants', 'G14': 'other', 'NONTAXRES': 'rents', 'G111': 'directTaxes'}
COFOG = {'GF01_T': 'administration', 'GF03_T': 'safety', 'GF04_T': 'economy',
         'GF07_T': 'medical', 'GF09_T': 'education', 'GF10_T': 'social'}


def factbook(folder):
    def plain(text):
        return unicodedata.normalize("NFD", text.lower()).encode("ascii", "ignore").decode()
    names = {plain(NAMES.get(k, NATIONS[k]['name'])): k for k in IDS}
    starts, observations = {}, {}
    for year, pattern in [(2000, r'^@(.+?):Economy\s*$'), (2001, r'^(.+?)    Economy\s*$'),
                          (2002, r'^Economy (.{1,55})$')]:
        pages = re.split(pattern, (folder / f'cia{year}.txt').read_text(encoding="utf-8"), flags=re.M)
        for i in range(1, len(pages), 2):
            key = names.get(plain(pages[i]))
            if not key:
                continue
            t = pages[i+1]
            fy = re.search(r'^Fiscal year:\s*(.+)$', t, re.M)
            if fy and year <= 2001:
                for month, name in [(1, 'calendar'), (3, 'March'), (4, 'April'), (7, 'July'), (10, 'October')]:
                    if name in fy[1].split(' - ')[0]:
                        starts[key] = month
            b = re.search(r'^Budget:\s*(.+?)(?=\n\n(?!expenditures))', t, re.M | re.S)
            if not b:
                continue
            amount = r'\$\s*([0-9.,]+)\s*(million|billion|trillion)'
            p = re.search(r'revenues:\s*'+amount+r'.*?expenditures:\s*'+amount, ' '.join(b[1].split()))
            dates = re.findall(r'19\d\d|20\d\d|FY\s*\d\d/\d\d', b[1])
            if not p or not dates:
                continue
            asof = dates[-1]
            entry = int(asof) if asof[:2] != 'FY' else 1900 + int(asof[-2:]) + (100 if int(asof[-2:]) < 30 else 0)
            if not 1995 <= entry <= 2000:
                continue
            def usd(n):
                return float(p[n].replace(',', '')) * {'million': 1, 'billion': 1000, 'trillion': 1e6}[p[n+1]]
            if key not in observations or entry >= observations[key][0]:
                observations[key] = entry, year, usd(1), usd(3)
    return starts, observations


def revenue_statistics(folder):
    # OECD Global Revenue Statistics. Commodity and trade duties are
    # subcategories of 5000 and must not be added to the total.
    statistics = defaultdict(dict)
    with (folder/'oecdrev.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if r['TIME_PERIOD']=='2000' and r['OBS_VALUE'] and r['MEASURE']=='TAX_REV':
                statistics[r['REF_AREA'],r['SECTOR']][r["STANDARD_REVENUE"]] = float(r["OBS_VALUE"])
    return statistics


def tax_composition(series, key, source):
    sector = 'S1311' if source in ('budget','central') else 'S13'
    fields = ['_T', 'T_1100','T_1200','T_2000','T_3000','T_4000','T_5000','T_5121','T_5123']
    data = series[key,sector]
    if any(k not in data for k in fields[:7]):
        return '-'
    return sector+','+','.join(str(round(max(0,data[k]),6)) if k in data else '-' for k in fields)


def personal_tax(folder):
    # Taxing Wages, central schedule for a single employee without children.
    # All monetary amounts below are annual in the original payroll currency.
    data = defaultdict(dict)
    with (folder/'oecd.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if r['TIME_PERIOD'] == '2000' and r['OBS_VALUE'] and r['HOUSEHOLD_TYPE']=='S_C0':
                data[r['REF_AREA']][r['TRANSACTION']+r['LEVEL']] = float(r['OBS_VALUE'])
    # Statutory conversion rates for back-cast euro observations.
    units = dict(GRC=340.75, EST=15.6466, LTU=3.4528, LVA=.702804, SVN=239.64, SVK=30.126)
    wage = {}
    with (folder/'annualwage.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if r['TIME_PERIOD']=='2000' and r['PRICE_BASE']=='V':
                code = r['REF_AREA']
                wage[code] = float(r['OBS_VALUE']) * (1e6 if r['UNIT_MEASURE']=='TRY' else units.get(code,1))
    # Restore the first Polish bracket from the published 2000 tax scale.
    data['POL'].update(MR_RL1=19, MR_RL2=30, MR_RL3=40, THL1=32736, THL2=65472, TC_Z=436.2)
    result = {}
    for key, row in data.items():
        levels = sorted(int(k[5:]) for k in row if k.startswith('MR_RL'))
        if key not in wage or not levels or len(levels)!=levels[-1]:
            continue
        factor = units.get(key, 1)
        exempt = row.get('PA_Z',0) * factor
        if key == 'JPN':
            exempt *= 1e3
        if key == 'TUR':
            exempt *= 1e6
        # THL1 is the upper boundary of L1, etc.
        points = [wage[key], exempt, row.get('TC_Z',0) * factor]
        for i in levels:
            points.extend([row.get(f'THL{i-1}',0)*factor, row[f'MR_RL{i}']/100])
        result[key] = ','.join(str(round(x,6)) for x in points)
    return result


def eurostat(path):
    # JSON-stat uses the dimension order declared in the file. The data are
    # sparse. Missing observations must never turn into reported zeros.
    d = json.loads(path.read_text())
    levels = [d['dimension'][key]['category']['index'] for key in d['id']]
    by_index = [sorted(dim, key=dim.get) for dim in levels]
    dimensions = list(zip(d['id'], by_index, strict=True))
    for index, value in d['value'].items():
        if value is None:
            continue
        coords = {}
        index = int(index)
        for key, level in reversed(dimensions):
            index, offset = divmod(index, len(level))
            coords[key] = level[offset]
        if index or coords['freq'] != 'A' or coords['unit'] != 'PC_GDP' or coords['time'] != '2000':
            raise ValueError(f'Unexpected Eurostat series in {path}')
        yield coords, float(value)


def geography(key):
    code = NATIONS[key].get('flag', '').upper()
    return 'EL' if code == 'GR' else code


def central_accounts(folder):
    # Keep GFS budgetary and consolidated observations in separate records.
    # A missing component in one sector is not filled from another.
    cash = defaultdict(dict)
    for name in ['ssuc-cash.csv', 'ssuc-receipts.csv']:
        with (folder/name).open(encoding='utf-8-sig') as file:
            for r in csv.DictReader(file):
                if not r['OBS_VALUE'] or r['FREQUENCY'] != 'A' or r['TYPE_OF_TRANSFORMATION'] != 'POGDP_PT':
                    continue
                code = r['INDICATOR'].removesuffix('_TCB_CAB')
                key = ALIASES.get(r['COUNTRY'], r['COUNTRY'])
                if key in IDS and r['SECTOR'] in ('S1311', 'S1311B') and 1998 <= int(r['TIME_PERIOD']) <= 2000:
                    cash[key, int(r['TIME_PERIOD']), r['SECTOR']][code] = float(r['OBS_VALUE'])
    main = defaultdict(dict)
    for r, value in eurostat(folder/'eu-main.json'):
        main[r['geo'], r['sector']][r['na_item']] = value
    return cash, main


def matching_center(key, year, cash, main):
    for sector in ('S1311', 'S1311B'):
        a = cash.get((key, year, sector), {})
        if not {'G1', 'G2M'} <= a.keys() or not valid(a['G1'], a['G2M']):
            continue
        receipts, expenses = a['G1'], a['G2M']
        if {'G11', 'G12', 'G13', 'G14'} <= a.keys() and abs(
                sum(a[k] for k in ('G11', 'G12', 'G13', 'G14')) - receipts) > .001:
            raise ValueError(f'Unbalanced GFS receipt breakdown for {key} {sector} {year}')
        if {'G2', 'G31_A'} <= a.keys() and abs(a['G2'] + a['G31_A'] - expenses) > .001:
            raise ValueError(f'Unbalanced GFS expenditure for {key} {sector} {year}')
        if 'GNLB' in a and abs(receipts - expenses - a['GNLB']) > .05:
            raise ValueError(f'Unbalanced GFS cash flows for {key} {sector} {year}')
        fields = {'G12':'budgetInsurance', 'G13':'budgetGrants', 'G14':'budgetOther',
                  'G21':'payPct', 'G24':'interestPct', 'G31_A':'netCapital'}
        detail = {field: a[k] if k == 'G31_A' else a[k]*100/(receipts if k.startswith('G1') else expenses)
                  for k, field in fields.items() if k in a}
        return receipts, expenses, 'cash-'+sector, detail
    if year == 2000:
        a = main[geography(key), 'S1311']
        if {'TR','TE'} <= a.keys() and valid(a['TR'], a['TE']):
            detail = {field: a[k]*100/a['TE'] for k, field in [('D1PAY','payPct'), ('D41PAY','interestPct')] if k in a}
            if 'B9' in a and abs(a['TR']-a['TE']-a['B9']) > .151:
                raise ValueError(f'Unbalanced ESA account for {key}')
            # D61 includes imputed contributions, not necessarily a cash levy.
            if {'D611REC', 'D613REC'} <= a.keys():
                detail['budgetInsurance'] = (a['D611REC']+a['D613REC'])*100/a['TR']
            return a['TR'], a['TE'], 'esa-S1311', detail
    return None


# Historical eligibility for a representative worker. Use the ILO's
# standard pension age in preference to the full-career OECD proxy.
# Each later point is a transition enacted before 2000, not a series
# of subsequent observations. Interpolate within each legal phase.
ILO_AGES = """DZA:60:55 ARM:62:57 AUS:65:61.5 AUT:65:60 BEL:65:61 BRA:65:60 BGR:60:55
CHL:65:60 CHN:60:55 COL:60:55 CUB:60:55 HUN:60:57 IRN:60:55 IRQ:60:55 ISR:65:60
ITA:64:59 PAK:60:55 POL:65:60 ROU:60:55 RUS:60:55 SVK:60:55 SVN:63:58 ZAF:65:60
SDN:60:55 CHE:65:62 TUR:55:50 UKR:60:55 GBR:65:60 URY:60:56 VEN:60:55 VNM:60:55"""
PAG_AGES = """CAN:65:65 DNK:67:67 FIN:65:65 FRA:60:60 DEU:63:60 GRC:57:57 ISL:67:67
IRL:65:65 JPN:60:60 KOR:60:60 LUX:60:60 MEX:65:65 NLD:65:65 NOR:67:67 PRT:65:62
ESP:65:65 SWE:65:65 USA:65:65"""
# SSA scheme profiles for laws in force at opening. Use the standard
# contributory pension, excluding early awards and provident fund withdrawals.
ACTS = """BLR:60:55 UZB:60:55 KAZ:62:57 CZE:60.66666667:56.33333333 NZL:64.25:64.25
BHR:60:55 GEO:65:60 HRV:61:56 JOR:60:55 KWT:50:50 MHL:55:55 FSM:60:60 OMN:60:55 PLW:60:60 PHL:60:60 PRK:60:55 TKM:62:57"""
POINTS = dict(AUS='2013,65,65', BEL='2009,65,65', CHE='2005,65,64', HUN='2009,62,62',
              URY='2003,60,60', GBR='2010,65,60,2020,65,65', KAZ='2001,63,58',
              CZE='2008,62,59', USA='2002,65,65,2008,66,66,2020,66,66,2026,67,67',
              NZL='2001,65,65', HRV='2008,65,60')

def pension_observations(folder, main):
    result = defaultdict(dict)
    def put(key, field, amount, year=2000):
        if amount is not None:
            result[key][field] = f'{round(amount,8)}@{year}'
    for value in (ILO_AGES+' '+PAG_AGES+' '+ACTS).split():
        key, men, women = value.split(':')
        for field, age in [('men',men), ('women',women)]:
            put(key, field, float(age), 2000 if value in ACTS.split() else 1999)
    for key, points in POINTS.items():
        result[key]['phases'] = points
    with (folder/'ilo-coverage.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if (r['indicator']=='SDG_0131_SEX_SOC_RT' and r['classif1']=='SOC_CONTIG_PENSION' and
                    r['time']=='2000' and r['sex']=='SEX_T' and r['obs_value']):
                key = ALIASES.get(r['ref_area'],r['ref_area'])
                put(key, 'coverage', float(r['obs_value']))
    cash = defaultdict(dict)
    with (folder/'socx-age.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if (r['TIME_PERIOD']=='2000' and r['FREQ']=='A' and r['MEASURE']=='SOCX' and
                    r['UNIT_MEASURE']=='PT_B1GQ' and r['EXPEND_SOURCE']=='ES10' and
                    r['SPENDING_TYPE']=='C' and r['OBS_VALUE']):
                cash[r['REF_AREA']][r["PROGRAMME_TYPE"]] = float(r["OBS_VALUE"])
    for key, d in cash.items():
        if 'TP111' in d:
            put(key, 'pensionCash', d['TP111']+d.get('TP112',0))
    functions = defaultdict(dict)
    for r, value in eurostat(folder/'eu-functions.json'):
        functions[r['geo'], r['sector'], r['cofog99']][r['na_item']] = value
    for key in IDS:
        flag = geography(key)
        for sector, prefix in [('S13','public'), ('S1314','fund')]:
            put(key, prefix+'OldAge', functions[flag,sector,'GF1002'].get('D62'))
            put(key, prefix+'Benefits', main[flag,sector].get('D62PAY'))
        fund = main[flag,'S1314']
        if 'TE' in fund and 'D61REC' in fund:
            put(key, 'fundReceipts', fund['D61REC'])
            put(key, 'fundOutlays', fund['TE'])
            put(key, 'fundHealth', functions[flag,'S1314','GF07'].get('P3'))
    return result


PENSION_FIELDS = ['coverage', 'men', 'women', 'phases', 'pensionCash', 'publicOldAge', 'publicBenefits',
                  'fundOldAge', 'fundBenefits', 'fundReceipts', 'fundOutlays', 'fundHealth']


def development_level(code):
    country = NATIONS[code]
    population = sum(r['population'] for r in country['regions'])
    per_capita = sum(r['monthlyOutputMillions'] for r in country['regions'])*12e6/population
    return clamp(math.log10(1+per_capita/UNITS[country['currencyId']]/500)/2, 0, 1)


def service_estimates(level):
    return 1.3+4.4*level, 2+2.6*level


def extract(folder):
    cash, main = central_accounts(folder)
    pensions = pension_observations(folder, main)
    scales = personal_tax(folder)
    statistics = revenue_statistics(folder)
    observations = defaultdict(lambda: defaultdict(dict))
    def record(code, year, series, value):
        key = ALIASES.get(code, code)
        if key in IDS and year and 1995 <= int(year) <= 2000 and value:
            observations[key][int(year)][series] = round(float(value), 6)
    with zipfile.ZipFile(folder / 'wdi.zip') as archive, \
            io.TextIOWrapper(archive.open("WDICSV.csv"), encoding="utf-8-sig") as file:
        for r in csv.DictReader(file):
            if k := WDI.get(r["Indicator Code"]):
                for y in range(1995, 2001):
                    record(r["Country Code"], y, k, r[str(y)])
    # UIS covers additional non-OECD economies. At equal dates prefer the
    # more precise MSTI value. Keep the two series separate in the extract.
    for r in json.loads((folder / 'uisgov.json').read_text())['records']:
        if r['indicatorId'] == 'EXPP.SF.GOVFS' and 1997 <= r['year'] <= 2000 and r['value'] is not None:
            record(r['geoUnit'], r['year'], 'uisGovRd', str(r['value']))
    with (folder / 'msti.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if r['FREQ'] != 'A' or r['TRANSFORMATION'] != '_Z' or not 1997 <= int(r['TIME_PERIOD']) <= 2000:
                continue
            field = {('G', 'PT_B1GQ'): 'mstiGerd', ('G_FG', 'PT_GERD'): 'mstiGovRd'}.get(
                (r['MEASURE'], r['UNIT_MEASURE']))
            if field:
                record(r['REF_AREA'], r['TIME_PERIOD'], field, r['OBS_VALUE'])
    with (folder/'oecdaw.csv').open(encoding='utf-8-sig') as file:
        for r in csv.DictReader(file):
            if r['SECTOR']=='S13M' and r['MEASURE']=='PIT' and r['INCOME_PRINCIPAL']=='AW100':
                record(r['REF_AREA'], 2000, 'localTax', r["OBS_VALUE"])
    for name in ['worldlong', 'world', 'weo', 'functions', 'ssucall', 'monitor']:
        with (folder / (name+'.csv')).open(encoding="utf-8-sig") as file:
            for r in csv.DictReader(file):
                k = None
                if name.startswith('world') and r['TYPE_OF_TRANSFORMATION'] == 'POGDP_PT':
                    k = WORLD.get(r['GFS_STO'])
                if name == 'weo':
                    k = {'GGR_NGDP': 'generalIn', 'GGX_NGDP': 'generalOut'}.get(r["INDICATOR"])
                if name == 'monitor':
                    k = {'GNLB_S13_POGDP_PT': 'overall', 'GPB_S13_POGDP_PT': 'primary'}.get(r["INDICATOR"])
                if name == 'functions' and r['SECTOR'] == 'S13':
                    k = COFOG.get(r['INDICATOR'])
                if name == 'ssucall' and r['SECTOR'] == 'S13':
                    k = 'ssucOut'
                if name == 'ssucall' and r['SECTOR'] == 'S1311B':
                    k = 'centralOut'
                if k:
                    record(r['COUNTRY'], r["TIME_PERIOD"], k, r["OBS_VALUE"])
    with (folder / 'cit.csv').open(encoding="utf-8-sig") as file:
        for r in csv.DictReader(file):
            for year in range(1995, 2001):
                if r[str(year)] != 'NA':
                    record(r['iso_3'], year, 'statutory', r[str(year)])
    # IMF, The Modern VAT, Table 1.3. Format of the transcription is
    # jurisdiction: [introduction year, standard rate, other rates].
    names = {c['name']: k for k,c in NATIONS.items() if k in IDS}
    names.update({'Macedonia, FYR':'MKD', 'Taiwan Province of China':'TWN', 'Kyrgyz Republic':'KGZ',
                  'Russia Federation':'RUS','Congo Republic':'COG','Côte d’Ivoire':'CIV',
                  'Czech Republic':'CZE','Korea':'KOR','China':'CHN','Slovak Republic':'SVK'})
    for title, (introduced, standard, other) in json.loads((folder/'vat.json').read_text()).items():
        if title not in names or int(introduced) > 2000:
            continue
        key = names[title]
        reduced = [float(v) for v in re.findall(r'\d+(?:\.\d+)?', other) if 0 < float(v) < float(standard)]
        record(key, 2000, 'vat', standard)
        record(key, 2000, 'lower', str(max(reduced,default=0)))
    # OECD Consumption Tax Trends 2001, Table 3.5. Select one representative
    # concession where several tax bands apply.
    for entry in ("AUS:10:0 AUT:20:10 BEL:21:6 CAN:7:0 CZE:22:5 DNK:25:0 FIN:22:17 FRA:20.6:5.5 "
                  "DEU:16:7 GRC:18:8 HUN:25:12 ISL:24.5:14 IRL:21:12.5 ITA:20:10 JPN:5:0 KOR:10:0 "
                  "LUX:15:6 MEX:15:10 NLD:17.5:6 NZL:12.5:0 NOR:23:0 POL:22:7 PRT:17:5 ESP:16:7 "
                  "SWE:25:12 CHE:7.5:2.3 TUR:17:8 GBR:17.5:5").split():
        key, standard, lower = entry.split(':')
        record(key, 2000, 'vat', standard)
        record(key, 2000, 'lower', lower)
    # Total hydrocarbon revenue (includes taxes on producers, distributions
    # and royalties). IMF WP/01/185 table 1, with jurisdiction-specific
    # reported totals on the same perimeter where available.
    energy = dict(AGO=90, GNQ=88, OMN=85, NGA=82, SAU=79, QAT=78, DZA=77,
                  COG=77, YEM=76, KWT=100*48.3/(71.0-19.9), LBY=67, GAB=100*814.7/1207.6,
                  IRN=67, BHR=100*764.6/1047.3, ARE=100*59978/89691, VEN=58, AZE=100*7.5/21.2,
                  ECU=36, MEX=31, CMR=30, RUS=30, NOR=29, SYR=100*111485/245574, TTO=26,
                  KAZ=100*3.3/21.85, BRN=100*(5084-858)/5084)
    # WoRLD identifies non-tax resource receipts separately. In the following
    # documented mining economies the line serves as a conservative proxy for
    # royalties. Do not mix it with the broader hydrocarbon totals.
    for code in ('CHL', 'COD', 'NAM', 'ZAF'):
        opening = observations[code][2000]
        record(code, 2000, 'orePct', 100*opening['rents']/opening['receipts'])
    for code, pct in energy.items():
        record(code, 2000, 'energyPct', pct)
    for code in ('ARE', 'BHR', 'BRN', 'KWT', 'OMN', 'QAT', 'SAU'):
        record(code, 2000, 'wageRate', '0')
    # Total insurance in the state budget excludes separately administered
    # insurance funds. Annex 1 consolidates ministerial and general receipts.
    for field, amount in dict(budgetInsurance=100*221599.881/592156, budgetOther=100*23056.119/592156, budgetGrants=0).items():
        record('CZE', 2000, field, str(amount))
    # Grants voted for the fiscal year straddling the opening date.
    # These are budget support, distinct from net lending and refinancing.
    record('BTN', 2000, 'grants', local('BTN', 800 + 1430.249 + 1386.333, 0)[2])
    # Cash transfers and recurrent chapters, excluding project loans.
    record('BLZ', 2000, 'social', local('BLZ', .061*STATEMENTS['BLZ']['spending'], 0)[2])
    record('CAF', 2000, 'social', local('CAF', 8200, 0)[2])
    for field, amount in dict(education=59024, medical=14280, social=7041).items():
        record('SLE', 2000, field, local('SLE', amount, 0)[2])
    # Cash transfers to households in Table 10 of IMF 03/37.
    record('TON', 2000, 'social', local('TON', 3.2, 0)[2])
    # IMF 05/355, Tables 24, 26, 28. The defence total includes
    # equipment. Apply the same payroll estimate as in the force budget.
    record('SYR', 2000, 'payPct', 100 * (35335 + .42 * 49916) / STATEMENTS['SYR']['spending'])
    record('SYR', 2000, 'social', local('SYR', 3750 + 2360 + 15000, 0)[2])
    # The 2000 DPRK appropriation reports 38.2% social policy, 7.4%
    # administration, 14.3% military. Estimate their payroll with the
    # standard staffing shares used by the opening service and defence books.
    # The broad social-policy chapter includes public services and
    # cultural programmes. The contemporary estimate caps schooling,
    # medical care, pensions and insurance together at 20% of outlays.
    health, schools = service_estimates(development_level('PRK'))
    spending = DIRECT['PRK'][3]
    benefits = max(0, spending * .20 - health - schools)
    services = spending * (.382 + .074) - benefits
    # The ration price gap belongs to the economic programme, outside
    # education and insurance. Price the season's 890,000 tonnes at the
    # pre-reform spread and keep only their share of the appropriation.
    price_support = spending * 890 * (.80 - .08) / 20405.32
    record('PRK', 2000, 'social', benefits + price_support)
    record('PRK', 2000, 'consumption', services)
    record('PRK', 2000, 'payPct', services/spending * 60 + 14.3 * .42)
    # Last detailed receipts in Table 14.3. The levy on enterprise
    # profits is assessed after costs, distinct from owner withdrawals.
    # Cooperatives pay user fees. Turnover is collected by producers.
    # Depreciation contributions proxy the capital replacement envelope.
    for field, amount in dict(wageRate=0, vat=0, lower=0, budgetInsurance=100*90/20320,
                              budgetOther=100*(2250+180+3430)/20320, goodsPct=100*8080/20320,
                              directPct=100*6290/20320, trade=0, property=0, excise=0,
                              netCapital=spending*2250/20320).items():
        record('PRK', 1996, field, str(amount))
    # San Marino's monofase is collected up front. The 2000 accounts
    # show both sides net of reimbursements to avoid counting refunds as output.
    for field, amount in dict(directPct=100*9.2/26.9, goodsPct=100*11.4/26.9,
                              budgetInsurance=0, budgetGrants=0, budgetOther=100*6.3/26.9,
                              property=0, trade=0, payPct=100*10.3/29.7,
                              interestPct=100*.3/29.7, netCapital=3.2).items():
        record('SMR', 2000, field, str(amount))
    for code, values in STATEMENTS.items():
        revenue, spending = values['revenue'], values['spending']
        minerals = values.get('minerals', 0)
        if minerals:
            record(code, 2000, 'orePct', 100*minerals/revenue)
        record(code, 2000, 'budgetInsurance', str(100*values.get('insurance', 0)/revenue))
        if 'grants' in values:
            record(code, 2000, 'budgetGrants', str(100*values['grants']/revenue))
        if 'nontax' in values:
            record(code, 2000, 'budgetOther', str(100*(values['nontax'] + minerals)/revenue))
        for source, field in (('interest','interestPct'), ('wages','payPct')):
            if source in values:
                record(code, 2000, field, str(100*values[source]/spending))
        if 'excise' in values:
            record(code, 2000, 'indirect', local(code, values['turnover'], 0)[2])
            record(code, 2000, 'excise', local(code, values['excise'], 0)[2])
        if 'capital' in values:
            record(code, 2000, 'netCapital', str(local(code, values['capital'], 0)[2]))
        # Consumption includes staff costs. A procurement line on its
        # own cannot replace consolidated government final consumption.
        if 'publicConsumption' in values:
            record(code, 2000, 'consumption', local(code, values['publicConsumption'], 0)[2])
    for history in observations.values():
        for period in history.values():
            if 'tourism' in period and period.get('gdpUsd'):
                period['visitorsPct'] = round(100 * period['tourism'] / period['gdpUsd'], 6)
    starts, books = factbook(folder)
    # The 18-month 1997/98 transition was followed by calendar-year accounts.
    starts['ZWE'] = 1
    # FY2000 in the Cook Islands closed on 30 June.
    starts['COK'] = 7
    fields = ['id', 'start', 'base', 'year', 'revenue', 'spending', 'edition', 'usdMillionsIn', 'usdMillionsOut', 'scale', 'taxStats']
    series = ['own','consumption','schools','health','contribPct','goodsPct','directPct',
              'interestPct','transfersPct','payPct','netCapital',*WORLD.values(),*COFOG.values(),
              'importsPct', 'donationsPct', 'receivedPct', 'statutory', 'vat', 'lower', 'visitorsPct', 'inflation', 'netInterestPct', 'moneyPct', 'localRoom', 'energyPct', 'wageRate', 'budgetInsurance', 'budgetOther', 'orePct', 'localTax',
              'uisGovRd', 'mstiGovRd', 'mstiGerd', 'center', 'budgetGrants', *PENSION_FIELDS]
    rows = []
    for key in IDS:
        history = observations[key]
        for yearly in history.values():
            # Fiscal Monitor reports net interest implicitly. Apply this
            # second choice only where gross interest is not reported.
            if {'primary', 'overall', 'generalOut'} <= yearly.keys() and yearly['generalOut'] > 0:
                net = yearly['primary'] - yearly['overall']
                if net > 0:
                    yearly['netInterestPct'] = round(100 * net / yearly['generalOut'], 6)
        row = dict(id=key, start=starts.get(key, 1), scale=scales.get(key, '-'))
        if key in books:
            year, edition, revenue, spend = books[key]
            row.update(edition=edition, usdMillionsIn=revenue, usdMillionsOut=spend)
        for field in series:
            for y in sorted(history, reverse=True):
                if field in history[y]:
                    row[field] = f'{history[y][field]}@{y}'
                    break
        # Avoid mixing different perimeters or vintages in a single balance.
        if key in DIRECT:
            source, year, revenue, spend = DIRECT[key]
        else:
            for y in sorted(set(history) | {1998,1999,2000}, reverse=True):
                a = history[y]
                if all(k in a for k in ('expense','netCapital','netLending')):
                    spend = a['expense'] + a['netCapital']
                    revenue = spend + a['netLending']
                    if valid(revenue, spend):
                        source, year = 'central', y
                        break
                if account := matching_center(key, y, cash, main):
                    revenue, spend, row['center'], detail = account
                    row.update({field:f'{round(amount,6)}@{y}' for field,amount in detail.items()})
                    source, year = 'central', y
                    break
                if all(k in a for k in ('generalIn', 'generalOut')):
                    revenue, spend = a['generalIn'], a['generalOut']
                    if valid(revenue, spend):
                        source, year = 'general', y
                        break
            else:
                year, edition, rev, exp = books[key]
                base = history[year].get('gdpUsd') or history[2000].get('gdpUsd')
                if not base:
                    raise ValueError(f'No GDP denominator for {key}')
                source, revenue, spend = 'factbook', rev*1e8/base, exp*1e8/base
        row['taxStats'] = tax_composition(statistics, key, source)
        row.update(base=source, year=year, revenue=round(revenue,10), spending=round(spend,10))
        if not valid(revenue, spend):
            raise ValueError((key, row))
        # Consolidated local services can exceed the central appropriation.
        # Apply the smaller of the two same-year gaps so they are fully
        # financed from own revenue. Do not add central grants a second time.
        if source in ('budget', 'central'):
            combined = history[year]
            if {'generalIn', 'generalOut'} <= combined.keys():
                room = min(combined['generalIn']-revenue, combined['generalOut']-spend)
            elif {'receipts', 'ssucOut'} <= combined.keys():
                room = min(combined['receipts']-revenue, combined['ssucOut']-spend)
            else:
                room = None
            if room is not None:
                row['localRoom'] = f'{round(max(0, room), 6)}@{year}'
        if 'localIncome' in STATEMENTS.get(key, {}):
            # Directly financed local services. Regional development grants
            # clear in a separate account and cannot finance a second levy.
            row['localRoom'] = f"{round(local(key, STATEMENTS[key]['localIncome'], 0)[2], 6)}@2000"
        row.update(pensions[key])
        rows.append(row)
    with OBS.open('w', encoding='utf-8', newline='') as out:
        writer = csv.DictWriter(out, fields+series, delimiter='\t', lineterminator='\n')
        writer.writeheader()
        writer.writerows({k:r.get(k, '-') for k in fields+series} for r in rows)


def valid(a, b):
    return 0 < a < 100 and 0 < b < 100 and abs(a-b) < 70


# Single-year estimates for non-comparable jurisdictions are explained individually
# in the evidence log. Values are percentages of opening GDP, not standing rules.
# Current domestic GDP in millions of local currency (WDI NY.GDP.MKTP.CN).
# Use the statement's own price basis where the official exchange rate
# cannot be used to translate a domestic appropriation into scenario units.
DOMESTIC_PRODUCT = {'MMR': 2552732.5, 'SYR': 904622}


def local(code, amount, outlays):
    if code in DOMESTIC_PRODUCT:
        product = DOMESTIC_PRODUCT[code]
        return 'central', 2000, 100*amount/product, 100*outlays/product
    # Match the monetary and territorial conversion in HistoricalWorldLoader.
    # The source scenario may already use euros for pre-euro accounts.
    base = UNITS[NATIONS[code]['currencyId']]
    quote = CURRENCIES[code].get('unitsPerDollar') or base
    members = [code] + [k for k, t in HISTORY['territories'].items()
                        if t['status'] == 'Constituent territory' and t['sovereign'] == code]
    gdp = 12 * sum(r["monthlyOutputMillions"] * (quote / UNITS[NATIONS[k]['currencyId']])
                   for k in members for r in NATIONS[k]['regions'])
    return 'budget', 2000, 100*amount/gdp, 100*outlays/gdp


# Tables 13.2 and 13.5 report the balanced appropriation and the
# realised expenditure in units of 10,000 KPW. Preserve their ratio.
# 57.1% is the realised expenditure over GNI at domestic plan prices.
PLANNED_SPENDING = 57.1 * 2040532 / 2095503

DIRECT = {
    'CZE': local('CZE',592156,627336), 'SVK': local('SVK',183808.761,201808.761),
    'POL': local('POL',140909.815,156309.815), 'USA': local('USA',2025060,1788441),
    'TLS': ('transitional',1999,100*107/366.92,100*107/366.92),
    'PRK': ('plan',2000,PLANNED_SPENDING,PLANNED_SPENDING),
    'AGO': ('central',2000,50.2,58.6),
    'SMR': ('central',2000,26.9,29.7),
    'KWT': ('central',2000,71.0-19.9,40.8),
    'NIU': ('aid',1999,100*9.146804/16.73,100*9.146804/16.73),
    'COK': ('central',2000,36.3,38.2),
    'AFG': ('fragmented',1999,100*100/3521.42,100*100/3521.42),
    'SOM': ('fragmented',2000,2.1,2.1*135602/127011),
    'SAH': ('relief',1999,100*3.217004/25,100*3.217004/25),
    'IRQ': ('consumption',2000,14.69+5,14.69+7),
    'VAT': ('perimeter',1997,35*209.6/198.5,35),
    'NRU': ('perimeter',1998,16.67*2,16.67*2*61.84/55.98),
}



def central_statements():
    with (ROOT / 'data/research/central-statements-2000.tsv').open(encoding='utf-8') as file:
        rows = {}
        for record in csv.DictReader(file, delimiter='\t'):
            code = record.pop('id')
            unit = CURRENCIES[code]
            cash = unit.get('cash') or [unit['historicalCode']]
            if code in rows or code in DIRECT or record.pop('currency') != cash[0]:
                raise ValueError(f'Invalid fiscal statement for {code}')
            # 'combined' means the income line covers both personal
            # and corporate taxes. A dash alone gives no such assurance.
            combined = record['profits'] == 'combined'
            if combined:
                record.pop('profits')
            v = {field: float(value) for field, value in record.items() if value != '-'}
            if combined:
                if not v.get('income'):
                    raise ValueError(f'No income to split for {code}')
                v['combinedIncome'] = True
            total = sum(v.get(k, 0) for k in ('income','turnover','customs','grants','nontax','profits','insurance'))
            total += v.get('minerals', 0) + v.get('property', 0)
            if 'excise' in v and not 0 <= v['excise'] <= v.get('turnover', -1):
                raise ValueError(f'Excise outside domestic taxes on goods for {code}')
            if min(v.values()) < 0 or total > v['revenue']+.01:
                raise ValueError(f'Inconsistent revenue in {code}')
            if sum(v.get(k, 0) for k in ('wages','interest','capital')) > v['spending']:
                raise ValueError(f'Inconsistent outlays in {code}')
            rows[code] = v
        return rows


STATEMENTS = central_statements()
DIRECT.update({code: local(code, v['revenue'], v['spending']) for code, v in STATEMENTS.items()})


def clamp(value, lo, hi):
    return min(hi, max(lo, value))


def research_funding(rows, check=False):
    # Reuse the opening-economy comparison model. Its R&D distance uses
    # only already committed features, not hours or external WDI inputs.
    methods = runpy.run_path(str(ROOT / 'scripts/complete-opening-economy.py'))
    profiles = methods['features']({code: NATIONS[code] for code in IDS}, {})
    sample = {}
    for row in rows:
        available = []
        for priority, key in enumerate(('uisGovRd', 'mstiGovRd')):
            if row[key] == '-':
                continue
            value, year = row[key].split('@')
            if not 1997 <= int(year) <= 2000 or not 0 <= float(value) <= 100:
                raise ValueError(f'Invalid public funding share for {row["id"]}')
            available.append((int(year), priority, float(value)))
        if available:
            sample[row['id']] = max(available)[2] / 100
    if check:
        methods['evaluate']('publicResearchShare', sample, profiles)
        print('public funding, median absolute error at 35%', round(statistics.median(
            abs(value - .35) for value in sample.values()), 6))
    return {code: sample[code] if code in sample else
            methods['neighbours'](code, 'publicResearchShare', sample, profiles)[0] for code in IDS}


def retirement(row):
    # The upper band (85+) lies entirely above the supported thresholds.
    men = float(row['men'].split('@')[0]) if row['men'] != '-' else 65
    women = float(row['women'].split('@')[0]) if row['women'] != '-' else 65
    policy = dict(men=men, women=women)
    if row['phases'] != '-':
        phases = row['phases'].split(',')
        policy['schedule'] = [dict(year=int(y), men=float(m), women=float(w))
                              for y,m,w in zip(phases[::3], phases[1::3], phases[2::3], strict=True)]
    return policy


def pension_registers(rows):
    # A scheme roll can be narrower than the national ledger. Require one
    # consolidated observation per reporting authority to prevent overlap.
    observed = {}
    for row in rows:
        k = row['id']
        count, award = int(row['recipients']), float(row['monthlyAward'])
        if (k not in NATIONS or k in observed or row['currency'] != NATIONS[k]['currencyId'] or
                not 0 < int(row['year']) <= 2000 or not math.isfinite(award) or
                count <= 0 or count > sum(r['population'] for r in NATIONS[k]['regions']) or award <= 0):
            raise ValueError(f'Invalid pension register for {k}')
        observed[k] = (count, count*award*12/1e6)
    return observed


def pension_minimum(people, cost, typical, register, population, annual):
    # Replace the estimated slice covered by the register. A partial roll
    # is a lower bound, never a second full set of retirement payments.
    count, spending = register
    known = count/population
    rest = max(0, people-known)
    return known+rest, max(cost or 0, spending/annual + (rest*typical if cost is None else 0))


def pension_profiles(rows, check=False):
    age = json.loads((ROOT/'data/catalogs/age-profiles-2000.json').read_text())
    methods = runpy.run_path(str(ROOT/'scripts/complete-opening-economy.py'))
    profiles = methods['features']({code: NATIONS[code] for code in IDS}, {})
    currencies = {v['id']:v['unitsPerDollar'] for v in SCENARIO['currencies']}
    coverage, cost, eligible, prior = {}, {}, {}, {}
    for r in rows:
        k = r['id']
        bands = age[k]
        profiles[k]['seniors'] = sum(bands[13:])/sum(bands)
        profiles[k]['insurance'] = float(r['insurance'].split('@')[0]) if r['insurance'] != '-' else None
        policy = retirement(r)
        # Interpolate within each age group, using equal weights when
        # sex-specific municipal cohorts are unavailable.
        eligible[k] = sum(v*clamp(i+1-limit/5,0,1) for i,v in enumerate(bands)
                          for limit in [policy['men'],policy['women']]) / (2*sum(bands))
        if r['coverage'] != '-':
            coverage[k] = float(r['coverage'].split('@')[0])/100
        for field in ('pensionCash','publicOldAge'):
            if r[field] != '-':
                cost[k] = float(r[field].split('@')[0])/100
                break
        if check:
            c = NATIONS[k]
            per_capita = sum(r['monthlyOutputMillions'] for r in c['regions'])*12e6 / (
                currencies[c['currencyId']] * sum(r['population'] for r in c['regions']))
            prior[k] = .009 + .045*clamp(math.log10(1+per_capita/500)/2,0,1)
    if check:
        methods['evaluate']('pensionCoverage', coverage, profiles)
    # Estimate access separately from the value of an award. Use a robust
    # per-beneficiary ratio only from economies with both observations.
    people = {k: eligible[k]*(coverage[k] if k in coverage else
              methods['neighbours'](k, 'pensionCoverage', coverage, profiles)[0]) for k in IDS}
    values = {k:v/people[k] for k,v in cost.items() if k in coverage and people[k] > 0}
    if check:
        errors = [abs(cost[k]-people[k]*statistics.median(v for j,v in values.items() if j!=k)) for k in cost]
        print('Pension expenditure', len(cost), len(values), round(statistics.median(values.values()),6),
              'old/new median absolute error', round(statistics.median(abs(v-prior[k]) for k,v in cost.items()),6),
              round(statistics.median(errors),6))
    typical = statistics.median(values.values())
    with (OBS.parent/'retirement-registers-2000.tsv').open(encoding='utf-8') as file:
        observed = pension_registers(csv.DictReader(file, delimiter='\t'))
    for k, register in observed.items():
        areas = NATIONS[k]['regions']
        people[k], cost[k] = pension_minimum(people[k], cost.get(k), typical, register,
                                            sum(r['population'] for r in areas),
                                            12*sum(r['monthlyOutputMillions'] for r in areas))
    # A directly observed national count and appropriation take precedence
    # over all international aggregates and estimated rates.
    for p in SCENARIO.get('pensions', []):
        k = p['countryId']
        areas = NATIONS[k]['regions']
        people[k] = p['openingBeneficiaries']/sum(r['population'] for r in areas)
        cost[k] = p['annualSpendingMillions']/(12*sum(r['monthlyOutputMillions'] for r in areas))
    result = {}
    for r in rows:
        k = r['id']
        ratio = cost.get(k, min(.45*float(r['spending'])/100, people[k]*typical))
        if not (0 <= ratio < 1 and 0 <= people[k] <= 1 and (people[k] == 0) == (ratio == 0)):
            raise ValueError(f'Invalid pension observations for {k}')
        plan = dict(retirement=retirement(r), beneficiaryShare=round(people[k],9), pensionShare=round(ratio,9))
        # The WDI central-government series can already include social
        # insurance. Only use a known separate perimeter and positive net
        # room after all transfers have been consolidated.
        if r['base']=='budget' or r['center']=='esa-S1311':
            def amount(name):
                return None if r[name]=='-' else float(r[name].split('@')[0])/100
            room = (amount('localRoom') or 0)
            levy = min(room,amount('fundReceipts') or 0)
            if levy > 0 and amount('fundOutlays'):
                cash = 0
                for field in ('OldAge','Benefits'):
                    total, fund = amount('public'+field), amount('fund'+field)
                    if total and fund is not None:
                        cash = min(1,fund/total)
                        break
                own = min(1,levy/amount('fundOutlays'))
                pension = min(levy, cash*ratio*own)
                health = min(levy-pension,(amount('fundHealth') or 0)*own)
                if pension > 0:
                    plan['independentPensions'] = round(pension/ratio,8)
                if health > 0:
                    plan['insuredHealth'] = round(health,8)
        result[k] = plan
    return result


def reserve_profiles():
    profiles = {}
    with (ROOT / 'data/research/sovereign-reserves-2000.tsv').open(encoding='utf-8') as file:
        for row in csv.DictReader(file, delimiter='\t'):
            key = row['id']
            if key not in IDS or key in profiles:
                raise ValueError(f'Invalid fund jurisdiction {key}')
            record = {}
            if row['established'] != '-':
                year = int(row['established'])
                share, abroad, draw = (float(row[f]) for f in ('share', 'abroad', 'monthlyDraw'))
                if not (0 < year < 2000 and 0 < share <= 1 and 0 <= abroad <= 1 and 0 <= draw <= 1):
                    raise ValueError(f'Invalid initial reserve rules for {key}')
                record['reserve'] = dict(established=year, share=share, abroad=abroad, monthlyDraw=draw)
            if row['millions'] != '-':
                currency = CURRENCIES[key]
                if row['currency'] not in ('USD', currency['historicalCode']):
                    raise ValueError(f'No opening exchange rate for fund of {key}')
                quote = 1 if row['currency'] == 'USD' else currency['unitsPerDollar']
                terms = [Fraction(x) for x in row['publicFraction'].split('/')]
                fraction = float(terms[0]/terms[1]) if len(terms) == 2 else float(terms[0])
                amount = float(row['millions'])
                if len(terms) > 2 or not (0 < fraction <= 1 and amount > 0):
                    raise ValueError(f'Invalid sovereign ownership of {key}')
                record['portfolioUsd'] = round(amount*fraction/quote, 8)
            if row['inReserves'] == '1':
                if 'portfolioUsd' not in record:
                    raise ValueError(f'Missing consolidated assets for {key}')
                record['includedInReserves'] = True
            profiles[key] = record
    return profiles


def compact_profiles():
    profiles = json.loads((ROOT / 'data/research/opening-grants-2000.json').read_text(encoding='utf-8'))
    for key, terms in profiles.items():
        if key == terms['donor'] or key not in IDS or terms['donor'] not in IDS:
            raise ValueError(f'Invalid agreement parties for {key}')
        if not terms['since'] <= SCENARIO['start'] < terms['until']:
            raise ValueError(f'Agreement was not active at opening in {key}')
        currency = terms.pop('currency')
        donor = CURRENCIES[terms['donor']]
        if currency not in ('USD', donor['historicalCode']):
            raise ValueError(f'No opening exchange rate for agreement of {key}')
        quote = 1
        if currency != 'USD':
            quote = donor['unitsPerDollar']
            terms['donorBaseRate'] = quote
        if 'regional' in terms:
            for field in ('services', 'capital'):
                terms['regional'][field] = round(terms['regional'][field] / quote, 8)
        previous = SCENARIO['start']
        for period in [terms, *terms.get('schedule', [])]:
            if period is not terms:
                if not previous < period['effective'] < terms['until']:
                    raise ValueError(f'Invalid schedule of {key}')
                previous = period['effective']
            for field in ('operating', 'projects', 'annualDraw'):
                if field in period:
                    period[field] = round(period[field] / quote, 8)
    return {key: {'compact': terms} for key, terms in profiles.items()}


RESERVES = reserve_profiles()
COMPACTS = compact_profiles()


PUBLIC_DEBT = ROOT / 'data/research/official-debt-1999.tsv'


def extract_issues(folder):
    # General government only. Exclude central bank and guaranteed private
    # claims. The concessional series is a subset of official credit.
    codes = {f'DT.{item}.GG.CD': label for item, label in [
        ('DOD.OFFT','official'), ('DOD.BLTC','bilateral'), ('DOD.MLTC','multilateral'),
        ('INT.OFFT','interest'), ('AMT.OFFT','principal'), ('DOD.PRVT','private')]}
    codes['DT.CUR.USDL.ZS'] = 'usdPercent'
    profiles = defaultdict(dict)
    with zipfile.ZipFile(folder / 'ids.zip') as archive, archive.open('IDS_ALLCountries_Data.csv') as source:
        for row in csv.DictReader(io.TextIOWrapper(source, encoding='utf-8-sig')):
            item = codes.get(row['Series Code'].strip())
            if not item or row['Counterpart-Area Code'].strip() != 'WLD' or not row['1999']:
                continue
            code = ALIASES.get(row['Country Code'].strip(), row['Country Code'].strip())
            if code in NATIONS:
                profiles[code][item] = round(float(row['1999']) / (1 if item == 'usdPercent' else 1e6), 8)
    with PUBLIC_DEBT.open('w', encoding='utf-8', newline='') as out:
        fields = ['id', *codes.values()]
        writer = csv.DictWriter(out, fields, delimiter='\t', lineterminator='\n', restval='-')
        writer.writeheader()
        for code, amounts in sorted(profiles.items()):
            if amounts.get('official', 0) > 0:
                writer.writerow(dict(id=code, **amounts))


def shared_oil():
    # Physical output stays in the operator's energy account. Approximate
    # the field's share of its crude production, not incremental extraction.
    energy = json.loads((ROOT / "data/catalogs/energy-2000.json").read_text())
    shares = defaultdict(list)
    assigned = defaultdict(float)
    with (ROOT / 'data/research/shared-oil-2000.tsv').open(encoding='utf-8') as file:
        for record in csv.DictReader(file, delimiter='\t'):
            holder, operator = record['recipient'], record['operator']
            if holder not in IDS or operator not in IDS or holder == operator:
                raise ValueError(f'Invalid oil entitlement {holder} / {operator}')
            output = energy[operator]['extraction'][0]
            volume = float(record['barrelsPerDay']) * 365 * 1.7 / 1e6
            assigned[operator] += volume
            if (not 0 < volume <= assigned[operator] <= output or
                    any(x['operator'] == operator for x in shares[holder])):
                raise ValueError(f'Invalid joint production for {operator}')
            shares[holder].append(dict(operator=operator, fraction=round(volume / output, 12)))
    return dict(shares)


def concessions():
    terms = {}
    with (ROOT / 'data/research/concessions-2000.tsv').open(encoding='utf-8') as file:
        for record in csv.DictReader(file, delimiter='\t'):
            key = record['id']
            payments = float(record['amount'])
            fleets = [] if record['fleets'] == '-' else record['fleets'].split(',')
            if (not 0 < payments <= STATEMENTS[key]['nontax'] or len(set(fleets)) != len(fleets) or
                    key in fleets or not set(fleets) <= set(IDS) or key in terms):
                raise ValueError(f'Invalid access agreement for {key}')
            terms[key] = dict(share=round(payments/STATEMENTS[key]['revenue'], 9), fleets=fleets)
    return terms


BILATERAL = ROOT / 'data/research/bilateral-debt-1999.tsv'
# IDS counterpart-area keys identify creditors, not reporting governments.
LENDERS = """001 AUT 002 BEL 003 DNK 004 FRA 005 DEU 006 ITA 007 NLD 008 NOR 009 PRT 010 SWE 011 CHE 012 GBR
018 FIN 021 IRL 022 LUX 040 GRC 050 ESP 055 TUR 060 SRB 068 CZE 069 SVK 072 BGR 075 HUN 076 POL
077 ROU 085 UKR 087 RUS 091 ARM 130 DZA 133 LBY 136 MAR 142 EGY 216 ZAF 225 AGO 229 CMR 235 COD
239 GAB 247 CIV 261 NGA 283 TGO 288 ZMB 301 CAN 302 USA 338 CUB 358 MEX 366 PAN 375 TTO 425 ARG
428 BOL 431 BRA 463 VEN 520 AZE 521 KAZ 522 KGZ 523 UZB 525 TKM 540 IRN 543 IRQ 546 ISR 552 KWT
558 OMN 561 QAT 566 SAU 576 ARE 646 IND 665 PAK 701 JPN 725 BRN 730 CHN 740 PRK 742 KOR 751 MYS
761 SGP 764 THA 801 AUS 820 NZL""".split()
COUNTERPARTS = dict(zip(LENDERS[::2], LENDERS[1::2], strict=True))
CREDIT_SERIES = ('DT.DOD.BLAT.GG.CD', 'DT.INT.BLAT.GG.CD', 'DT.AMT.BLAT.GG.CD')


def extract_creditors(folder, download=False):
    """Match end-1999 general government loans only. PPG also includes private guarantees."""
    import urllib.request
    with PUBLIC_DEBT.open(encoding='utf-8') as file:
        ids = [row['id'] for row in csv.DictReader(file, delimiter='\t')]
    observed = defaultdict(dict)
    for i in range(0, len(ids), 16):
        countries = ids[i:i+16]
        path = folder / f'bilateral{i}.json'
        if download and not path.exists():
            url = ('https://api.worldbank.org/v2/sources/6/country/' + ';'.join(countries) +
                   '/series/' + ';'.join(CREDIT_SERIES) +
                   '/counterpart-area/all/time/YR1999?format=json&per_page=20000')
            with urllib.request.urlopen(url, timeout=90) as response:
                raw = response.read()
            json.loads(raw)
            path.write_bytes(raw)
        source = json.loads(path.read_text(encoding='utf-8'))
        rows = source['source']['data']
        if source['pages'] != 1 or len(rows) != source['total']:
            raise ValueError(f'Incomplete creditor batch {path}')
        seen = set()
        for row in rows:
            country, year, indicator, creditor = (v['id'] for v in row['variable'])
            if year != 'YR1999' or indicator not in CREDIT_SERIES or country not in countries:
                raise ValueError(f'Unexpected series in {path}')
            seen.add((country, indicator))
            if not row['value'] or creditor in ('WLD', '994'):
                continue
            parties = country, COUNTERPARTS[creditor]
            if indicator in observed[parties]:
                raise ValueError(f'Duplicate loan record {parties}')
            observed[parties][indicator] = row['value']
        if len(seen) != len(countries) * len(CREDIT_SERIES):
            raise ValueError(f'Missing loan series in {path}')
    with BILATERAL.open('w', encoding='utf-8', newline='') as out:
        writer = csv.writer(out, delimiter='\t', lineterminator='\n')
        writer.writerow(['borrower', 'lender', 'stock', 'interest', 'amortization'])
        for pair, row in sorted(observed.items()):
            if row.get(CREDIT_SERIES[0], 0) > 0:
                writer.writerow([*pair, *(round(row.get(k, 0) / 1e6, 8) for k in CREDIT_SERIES)])


def opening_creditors():
    result = defaultdict(dict)
    with BILATERAL.open(encoding='utf-8') as source:
        for row in csv.DictReader(source, delimiter='\t'):
            borrower, lender = row['borrower'], row['lender']
            stock, interest, paid = (float(row[k]) for k in ('stock', 'interest', 'amortization'))
            if (borrower == lender or borrower not in IDS or lender not in IDS or
                    lender in result[borrower] or stock <= 0 or min(interest, paid) < 0):
                raise ValueError(f'Invalid official loan {borrower}, {lender}')
            # Interest on retired principal must not be assigned to the small
            # residual balance of a loan close to maturity.
            rate = min(.2, interest / (stock + paid / 2))
            result[borrower][lender] = (stock, rate)
    return result


def opening_issues():
    lenders = opening_creditors()
    with PUBLIC_DEBT.open(encoding='utf-8') as file:
        data = {r['id']: {k:float(v) for k,v in r.items() if k != 'id' and v != '-'}
                for r in csv.DictReader(file, delimiter='\t')}
    with (ROOT / 'data/research/unsettled-debt-2000.tsv').open(encoding='utf-8') as file:
        for row in csv.DictReader(file, delimiter='\t'):
            data.setdefault(row['id'], {})['unsettled'] = float(row['usdMillions'])
    result = {}
    quotes = {x['id']:x['unitsPerDollar'] for x in SCENARIO['currencies']}
    territories = json.loads((ROOT / 'data/catalogs/world-2000-profile.json').read_text())['territories']
    debts = defaultdict(float)
    for key, nation in NATIONS.items():
        territory = territories.get(key, {})
        issuer = territory['sovereign'] if territory.get('status') == 'Constituent territory' else key
        debts[issuer] += nation['openingDebtMillions'] / quotes[nation['currencyId']]
    for code, v in data.items():
        debt = debts[code]
        if min(v.values()) < 0:
            raise ValueError(f'Negative external stock or payment in {code}')
        if debt <= 0:
            continue
        official = v.get('official', 0)
        # Disputed claims can overlap official claims. Give them priority
        # rather than treating two overlapping estimates as distinct debts.
        standstill = min(1, v.get('unsettled',0) / debt)
        public = max(0, min(1, official / debt) - standstill)
        soft = min(official, v.get('bilateral', 0) + v.get('multilateral', 0))
        long = min(public, soft / debt)
        rate = v.get('interest', 0)/official if official and v.get('interest', 0) > 0 else None
        repayment = v.get('principal', 0)/official if official else 0
        result[code] = dict(official=round(public,8), concessional=round(long,8),
                            unsettled=round(standstill,8), amortization=round(min(.50, repayment),8),
                            interest=None if rate is None else round(min(.2, rate),8))
        # PPG denomination is an estimate for the narrower GG series.
        # It is a percentage, not a second amount of principal. Leave
        # disputed claims out until their contractual currency is known.
        if 'usdPercent' in v and standstill == 0:
            if v['usdPercent'] > 100:
                raise ValueError(f'Invalid USD share in {code}')
            cross_border = min(1, (official + v.get('private', 0)) / debt)
            result[code]['dollarShare'] = round(cross_border * v['usdPercent'] / 100, 8)
            # PPG denomination by lender class is not reported separately.
            # Estimate the USD fraction within official loans using the same
            # mix. The rest of dollarShare can belong to private creditors.
            if public > 0:
                result[code]['officialDollarShare'] = round(v['usdPercent'] / 100, 8)
        if public > 0 and code in lenders:
            assets = lenders[code]
            base = max(official, sum(stock for stock, rate in assets.values()))
            result[code]['creditors'] = [
                dict(id=key, share=round(stock/base, 10), rate=round(yield_rate, 8))
                for key, (stock, yield_rate) in assets.items() if round(stock/base, 10) > 0]
    return result


def profile(row, public_research, pensions):
    # Input values are in percentage points. Keep the two sides of the measured
    # balance intact while estimating a recurring mix on the same perimeter.
    def value(key, fallback):
        return fallback if row[key] == '-' else float(row[key].split('@')[0])

    income, spending = float(row['revenue']), float(row['spending'])
    own = max(1, value("receipts", income))
    level = development_level(row['id'])
    # Use central composition where both the numerator and denominator are
    # available. Split income taxes by the domestic relative PIT/CIT weights.
    contributions = value('contribPct', 100 * value('insurance', own*.22*level)/own)
    prop = clamp(value("property", .008 * own)/own, 0, .13)
    households = max(0,value("personal", own*(.10+.12*level)))
    corporate = max(0,value("company", own*.085))
    share = households/max(.001, households+corporate)
    # WoRLD sometimes reports the aggregate without a breakdown. Two
    # zero components in that case do not imply that income is untaxed.
    if households + corporate == 0 and value("directTaxes", 0) > 0:
        share = (.10+.12*level)/(.185+.12*level)
    direct = value("directPct", value("directTaxes", households+corporate)/own*100)
    indirect = value("goodsPct", 100*value("indirect", own*(.39-.16*level))/own)
    excise = clamp(value("excise", .18 * indirect * own/100)/max(.001,value("indirect", indirect*own/100)), 0, .8)
    trade = clamp(value('trade', own*(.058-.05*level))/own, 0, .5)
    non_tax = clamp(value("other", own*.11)/own, .005, .95)
    aid = value('receivedPct', 0)
    grants = clamp(value('grants', min(own*.55,.27*aid))/own, 0,.85)
    # Large official transfers and oil receipts must not turn into
    # income tax on wages when individual tax detail is unavailable.
    if row['personal']=='-' and non_tax > .35:
        share = min(share, .08)
    if row.get('budgetGrants','-') != '-':
        grants = clamp(value('budgetGrants', 0)/100, 0, 1)
    if row['base'] == 'relief':
        grants = .85
    if row['base'] == 'transitional':
        grants = .75
    if row['base'] == 'aid':
        grants = .60
    resource = clamp(value('energyPct', 0)/100, 0, 1-grants)
    mineral = clamp(value('orePct',0)/100,0,1-grants-resource)
    if row['taxStats'] != '-' and resource == 0:
        fields = row['taxStats'].split(',')
        total, pit, cit, ss, labour, realty, sales, specific, duty = [
            float(f) if f!='-' else None for f in fields[1:]]
        duty = min(sales, duty or 0)
        if specific is not None and sales > duty:
            excise = clamp(specific/(sales-duty),0,.8)
        if total > 0 and total <= income * 1.25:
            # Social funds are not invariably part of the central
            # government perimeter. Prefer the actual contribution line.
            payroll = ss+labour
            if fields[0]=='S1311' and row['contribPct']!='-':
                payroll = min(income*contributions/100, max(0,income-total+ss))
            if fields[0]=='S13' or row['base']=='budget':
                non_tax = clamp(1-(total-ss-labour+payroll)/income-grants, .005,.95)
            prop, trade = realty/income, duty/income
            direct = 100*(pit+cit)/income
            share = pit/max(.001,pit+cit)
            contributions = 100*payroll/income
            indirect = 100*(sales-duty)/income
    if mineral:
        # The mineral accounts include producer tax and dividends.
        # Apply the ordinary tax mix only to non-mineral receipts.
        non_tax = max(.01, non_tax - mineral)
    wages = value('wageRate', None)
    if wages == 0:
        share = 0
        if row['insurance'] == row['contribPct'] == '-':
            contributions = 0
        if row['company'] == row['directPct'] == '-':
            direct = 0
        if row['indirect'] == row['goodsPct'] == '-':
            indirect = 0
        if row['property'] == '-':
            prop = 0
    # Count the state's producer share once. Remove reported non-tax
    # resource rents, then the part of corporation taxes paid by producers.
    rents = clamp(value("rents",resource*own)/own, 0, min(non_tax,resource))
    company = max(0, direct*(1-share)/100 - (resource-rents)) if row['company'] != '-' else direct*(1-share)/100
    weights = [max(0,direct*share/100), max(0,contributions/100), max(0,indirect/100),
               max(0,company), prop, trade, non_tax-rents, grants]
    # Cash detail fixes the observed non-tax, contribution and grant shares.
    # G14 may already include hydrocarbons and minerals. Reclassify those
    # receipts within the total, drawing on producer taxes for the remainder.
    remaining = 1 - grants - resource - mineral
    fixed = {}
    if row.get('budgetInsurance','-') != '-':
        fixed[1] = value('budgetInsurance', 0)/100
    cash = STATEMENTS.get(row['id'], {})
    if 'nontax' in cash:
        # Domestic cash statements have a separate resource line. The
        # broad G14 perimeter below can include oil and mining royalties.
        fixed[6] = cash['nontax']/cash['revenue']
    elif row.get('budgetOther','-') != '-':
        fixed[6] = max(0, value('budgetOther', 0)/100 - mineral - min(resource, rents))
    if 'income' in cash:
        # Nominal line items outrank a percentage mix for the broader sector.
        # Turnover and remaining transaction taxes share the goods tax base.
        # A combined non-mineral income line covers households and companies.
        # Preserve its total and use the domestic mix for the unobserved split.
        fixed[0] = cash['income']/cash['revenue']
        fixed[3] = fixed[0]*(1-share) if cash.get('combinedIncome') else 0
        fixed[0] -= fixed[3]
        fixed[3] += cash.get('profits', 0)/cash['revenue']
        fixed[4] = cash.get('property', 0)/cash['revenue']
        fixed[5] = cash['customs']/cash['revenue']
        weights[2] = cash['turnover']
        # A specific cash amount inside the same domestic tax base
        # supersedes the cross-country classification of special taxes.
        if 'excise' in cash:
            excise = cash['excise'] / cash['turnover'] if cash['turnover'] else 0
    free = remaining - sum(fixed.values())
    if free < -1e-6:
        raise ValueError(f'Income components exceed receipts for {row["id"]}')
    # The domestic levy in an external grant programme cannot reproduce
    # a transfer from a donor. The plan includes it, the close uses receipts.
    for i in fixed:
        weights[i] = 0
    if sum(weights[:-1]) <= 0:
        weights[6 if 6 not in fixed else 2] = 1
    mix = [round(fixed.get(i, max(0, free)*w/sum(weights[:-1])),7) for i,w in enumerate(weights[:-1])] + [round(grants,7)]
    mix[6] = round(mix[6]+resource+mineral, 7)
    medical, education = service_estimates(level)
    health = value("medical",value("health",medical))
    schools = value("education",value("schools",education))
    policing = value("safety",1.1+.5*level)
    civil = value("consumption", (8+11*level))
    transfers = value("social", spending*value("transfersPct", 18+18*level)/100)
    scale = None
    if row["scale"]!='-':
        pay, allowance, credit, *points = map(float, row["scale"].split(','))
        bands = [dict(floor=x, rate=y) for x,y in zip(points[::2],points[1::2],strict=True)]
        if not (pay>0 and bands[0]['floor']==0 and all(a['floor']<b['floor'] for a,b in zip(bands,bands[1:]))):
            raise ValueError(f'Invalid tax scale: {row["id"]}')
        scale = dict(pay=pay, exemption=allowance, credit=credit, bands=bands)
    # Only an appropriation measured on the very same account can
    # override the ceiling for broader investment estimates.
    capital = (round(spending * cash['capital'] / cash['spending'] / 100, 12) if 'capital' in cash else
               round(clamp(value("netCapital", 1.7), 0, 15) / 100, 6))
    return dict(firstMonth=int(row['start']), revenue=round(income/100,12), spending=round(spending/100,12),
                **({'hasCapitalLine': True} if 'capital' in cash else {}),
                **({'hasPayrollLine': True} if 'wages' in cash else {}),
                **({'issues': ISSUES[row['id']]} if row['id'] in ISSUES else {}),
                **({'concession': CONCESSIONS[row['id']]} if row['id'] in CONCESSIONS else {}),
                **({'sharedOil': SHARED_OIL[row['id']]} if row['id'] in SHARED_OIL else {}),
                income=dict(zip(['earnings','insurance','sales','profits','property','customs','nonTax','grants'], mix)),
                excise=round(excise,6), education=round(schools/100,6), health=round(health/100,6),
                security=round(policing/100,6), civil=round(civil/100,6),
                protection=round(max(0,transfers)/100,6), capital=capital,
                interest=round(clamp(value("interestPct",value("netInterestPct",7)),0,70)/100,6),
                publicPay=round(clamp(value("payPct",19), 0, 85)/100,6),
                imports=round(clamp(value("importsPct",35),5,270)/100,6),
                assistance=round(clamp(value("donationsPct",0),0,1.5)/100,7),
                publicResearchShare=round(public_research, 8), **pensions, **RESERVES.get(row['id'], {}),
                **COMPACTS.get(row['id'], {}),
                personalScale=scale, localTax=round(max(0,value('localTax',0))/100,7),
                mineralShare=round(mineral,7),
                resourceShare=round(resource,7) if resource else None,
                wageRate=wages if wages is None else wages/100,
                company=None if row['statutory']=='-' else round(value('statutory',0)/100,5),
                standard=None if row['vat']=='-' else round(value('vat',0)/100,5),
                reduced=None if row['lower']=='-' else round(value('lower',0)/100,5),
                interestObserved=row['interestPct']!='-' or row['netInterestPct']!='-',
                localRoom=round(clamp(value('localRoom',0),0,30)/100,7),
                broadMoney=round(clamp(value('moneyPct',0),0,400)/100,6),
                visitors=round(clamp(value("visitorsPct",1),0,100)/100,6),
                inflation=round(clamp(value("inflation",2),-10,40)/100,6))


def build(check=False):
    with OBS.open(encoding='utf-8') as file:
        rows = list(csv.DictReader(file,delimiter='\t'))
    if [r['id'] for r in rows]!=IDS or any(int(r["year"])>2000 for r in rows):
        raise ValueError("Incomplete, unordered or out-of-period opening accounts")
    funding = research_funding(rows, check)
    pensions = pension_profiles(rows, check)
    with CAT.open('w',encoding='utf-8') as out:
        out.write('{\n')
        for i, r in enumerate(rows):
            out.write('  "' + r['id'] + '": ' + json.dumps(profile(r, funding[r['id']], pensions[r['id']]), allow_nan=False, separators=(',',':')))
            out.write(',\n' if i < len(rows)-1 else '\n')
        out.write('}\n')
    print(len(rows), Counter(r['base'] for r in rows), Counter(r['start'] for r in rows))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--extract', type=Path)
    parser.add_argument('--creditors', type=Path, help='Read 1999 bilateral claims from IDS batches')
    parser.add_argument('--download-creditors', action='store_true', help='Fetch missing --creditors batches')
    parser.add_argument('--check', action='store_true', help='Cross-validate estimates of research funding and pension coverage')
    args = parser.parse_args()
    if args.extract:
        extract(args.extract)
        extract_issues(args.extract)
    if args.creditors:
        extract_creditors(args.creditors, args.download_creditors)

ISSUES = opening_issues()
CONCESSIONS = concessions()
SHARED_OIL = shared_oil()

if __name__ == '__main__':
    build(args.check)
