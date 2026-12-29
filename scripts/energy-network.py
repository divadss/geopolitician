"""Rebuild the World 2000 national energy corridors. Units are TWh, not route coordinates."""
from pathlib import Path
import argparse
import calendar
import json

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--lines-only', action='store_true',
                    help='Update corridors without replacing separately calibrated regional networks')
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
research = root / 'data/research/inbox/m5-energy-balances'
codes = set(json.loads((root / 'data/catalogs/energy-2000.json').read_text()))
atlas = dict(lines=[], terminals=[], exchanges=[], netImports={}, refineries={}, partners={}, islands=[])
# Representative national corridors, approximate throughput in TWh/year.
# A later date is an availability gate, never a guaranteed delivery.
def lines(carrier, text, *, direct=False):
    for token in text.split():
        pair, amount, *year = token.split(':')
        a, b = pair.split('-')
        assert {a,b} <= codes and a != b, token
        assert not any(row['carrier']==carrier and {a,b}=={row['a'],row['b']} for row in atlas['lines']), token
        line = dict(a=a,b=b,carrier=carrier,annual=float(amount),year=int(year[0]) if year else 2000)
        if direct:
            assert carrier == 4
            line['directOnly'] = True
        atlas['lines'].append(line)

lines(4, """
CAN-USA:110 USA-MEX:8 MEX-BLZ:0.219 GTM-SLV:2 SLV-HND:2 HND-NIC:2 NIC-CRI:2 CRI-PAN:2
PRY-BRA:65 PRY-ARG:18 ARG-BRA:10 ARG-URY:12 BRA-URY:2 ARG-CHL:5 COL-VEN:4
COL-ECU:3:2003 MEX-GTM:2:2010 ECU-PER:1:2005
NOR-SWE:35 NOR-FIN:3 NOR-DNK:12 SWE-FIN:20 SWE-DNK:18 FIN-RUS:13 NOR-RUS:1
DNK-DEU:18 SWE-DEU:5 SWE-POL:5:2001 EST-LVA:9 EST-RUS:9 LVA-LTU:9 LTU-BLR:8
LVA-RUS:6 FIN-EST:3:2006 GBR-FRA:17.5 GBR-IRL:4:2002
FRA-BEL:25 FRA-DEU:35 FRA-CHE:38 FRA-ITA:33 FRA-ESP:13 FRA-AND:1 FRA-MCO:1 ESP-AND:1
ESP-PRT:15 ESP-MAR:6 DEU-POL:16 DEU-CZE:24 DEU-AUT:35 DEU-CHE:25 DEU-NLD:35
DEU-LUX:9 BEL-NLD:20 BEL-LUX:5 CHE-ITA:32 CHE-AUT:15 CHE-LIE:1 AUT-LIE:1
AUT-ITA:6 ITA-SVN:8 ITA-SMR:1 ITA-VAT:1 ITA-GRC:4:2002 CZE-POL:17 CZE-SVK:22
CZE-AUT:14 SVK-POL:12 SVK-HUN:14 SVK-UKR:5 AUT-HUN:10 AUT-SVN:8
HUN-UKR:7 HUN-HRV:8 HUN-SRB:5 HRV-SVN:10 HRV-SRB:6 HRV-BIH:10 SRB-BIH:7
SRB-KOS:5 SRB-MKD:4 SRB-BGR:4 SRB-ROU:5 ROU-BGR:9 BGR-GRC:7 BGR-MKD:4
GRC-MKD:5 GRC-ALB:3 KOS-ALB:3 KOS-MKD:4 RUS-BLR:25 RUS-UKR:30 UKR-MDA:10
UKR-BLR:10 RUS-GEO:5 ARM-GEO:2 ARM-IRN:3 GEO-AZE:3 TUR-GEO:2 IRN-TUR:2
RUS-KAZ:35 KAZ-KGZ:10 KAZ-UZB:12 KGZ-UZB:10 TJK-UZB:10 TKM-UZB:5
CHN-MNG:1 RUS-MNG:3 RUS-CHN:4 BTN-IND:6 NPL-IND:2 LAO-THA:8 MYS-SGP:4 MYS-THA:3
DZA-MAR:5 DZA-TUN:4 EGY-LBY:2 EGY-JOR:4 SYR-LBN:3 ISR-PSX:6
ZAF-MOZ:22 ZAF-NAM:6 ZAF-BWA:5 ZAF-SWZ:4 ZAF-LSO:2 ZAF-ZWE:7 ZMB-ZWE:6
ZMB-COD:4 COD-COG:0.438 ZMB-NAM:2:2010 KEN-UGA:2 GHA-CIV:3 GHA-TGO:2 BEN-TGO:2 NGA-NER:2
NOR-NLD:6:2008 GBR-NLD:8:2011 GBR-BEL:8:2019 GBR-NOR:12:2021 DEU-NOR:12:2021
""")
# Isolated supply areas. Do not connect a national trunk network to
# another national network via separate local delivery points.
lines(4, "COD-RWA:0.11 COD-BDI:0.06 TKM-AFG:0.013", direct=True)
# Fixed power purchases already in force. Fractional shares stay with
# the physical corridor when ownership of the grid is divided.
for supplier, buyer, annual, months in [
        ("MOZ", "ZAF", 5.8, 180), ("ZAF", "NAM", .70, 180),
        ("ZAF", "BWA", .96, 180), ("ZAF", "SWZ", .62, 180),
        ("ZAF", "LSO", .12, 180), ("ZAF", "ZWE", 1.6, 180),
        ("ZMB", "ZWE", 1.2, 180), ("MEX", "BLZ", .219, 80)]:
    line, = [l for l in atlas['lines'] if l['carrier'] == 4 and {l['a'], l['b']} == {supplier, buyer}]
    assert 0 < annual <= line['annual'] and 'purchase' not in line and line['year'] <= 2000
    line['purchase'] = dict(toB=buyer == line['b'], share=annual/line['annual'], months=months)

lines(1, """
CAN-USA:1250 USA-MEX:200 BOL-BRA:120 BOL-ARG:65 ARG-CHL:160 ARG-URY:15
RUS-UKR:1450 RUS-BLR:520 BLR-POL:335 POL-DEU:335 UKR-SVK:910 SVK-CZE:520
SVK-AUT:430 CZE-DEU:450 CZE-AUT:40 AUT-ITA:315 AUT-HUN:55 AUT-SVN:45
SVN-HRV:18 UKR-HUN:130 UKR-MDA:260 MDA-ROU:240 ROU-BGR:210 BGR-TUR:160 BGR-GRC:45
BGR-MKD:10 HUN-SRB:60 SRB-BIH:10 RUS-FIN:65 RUS-EST:24 RUS-LVA:35 LVA-EST:25
LVA-LTU:25 BLR-LTU:55 RUS-KAZ:620 KAZ-UZB:500 TKM-UZB:510 TKM-IRN:80
UZB-KGZ:40 UZB-TJK:35 RUS-GEO:60 GEO-ARM:30 RUS-AZE:60
NOR-DEU:580 NOR-BEL:165 NOR-FRA:160 NOR-GBR:130 GBR-BEL:205 GBR-IRL:95
NLD-DEU:400 NLD-BEL:240 BEL-FRA:230 BEL-LUX:15 DEU-LUX:12 DEU-FRA:210
DEU-CHE:180 CHE-ITA:175 CHE-FRA:60 CHE-LIE:4 DEU-AUT:160 DEU-DNK:85 DNK-SWE:24
FRA-MCO:0.1 ITA-SMR:0.75
DZA-TUN:310 TUN-ITA:300 DZA-MAR:135 MAR-ESP:130 ESP-PRT:45 ESP-FRA:32
MYS-SGP:42 MMR-THA:120 IDN-SGP:35:2001 IDN-MYS:25:2002
IRN-TUR:100:2001 RUS-TUR:165:2003 LBY-ITA:85:2004 MOZ-ZAF:52:2004 QAT-ARE:210:2007
ARE-OMN:25:2008 DZA-ESP:86:2011 AZE-GEO:90:2007 GEO-TUR:90:2007 KAZ-CHN:300:2010
MMR-CHN:120:2013 RUS-CHN:370:2019 RUS-DEU:550:2012 POL-CZE:6:2011
""")
lines(0, """
CAN-USA:1300 RUS-BLR:1020 BLR-POL:620 POL-DEU:460 BLR-UKR:340 UKR-SVK:315
SVK-CZE:190 SVK-HUN:170 HUN-HRV:150 HRV-SRB:120 HRV-BIH:65
ITA-AUT:610 AUT-DEU:590 DEU-CZE:110 ITA-CHE:85 NLD-DEU:510 NLD-BEL:375
FRA-DEU:310 FRA-CHE:115 IRQ-TUR:720 KAZ-RUS:410 AZE-GEO:95 AZE-RUS:52
TZA-ZMB:14 KAZ-CHN:220:2006 GEO-TUR:610:2006
""")
# Indicative annual export liquefaction / import regasification ceilings.
for role, data in [('export',"""DZA:320 IDN:430 MYS:260 AUS:115 QAT:150 NGA:60 BRN:92 ARE:77 TTO:45
USA:19 OMN:88 EGY:95:2005 NOR:60:2007 RUS:140:2009 YEM:90:2009 PNG:100:2014"""),
                   ('import',"""JPN:1250 KOR:330 TWN:115 USA:170 ESP:250 FRA:150 BEL:60 ITA:55 TUR:65
GRC:32 PRT:60:2004 GBR:120:2005 IND:95:2004 CHN:65:2006 MEX:88:2006
BRA:70:2009 CHL:34:2009 NLD:120:2011 POL:54:2016""")]:
    for s in data.split():
        id, cap, *year=s.split(':')
        assert id in codes
        atlas['terminals'].append(dict(country=id,export=role=='export',annual=float(cap),year=int(year[0]) if year else 2000))
# Rounded opening nameplate estimates in thousand barrels/day, converted at 1.7 MWh/barrel.
for s in """USA:16500 CAN:1900 MEX:1520 BRA:1810 VEN:1280 ARG:630 GBR:1790 DEU:2250 FRA:1950
ITA:2300 ESP:1280 NLD:1210 BEL:800 NOR:310 SWE:410 FIN:250 POL:370 CZE:190 SVK:115 AUT:195
HUN:165 CHE:125 PRT:305 ROU:465 RUS:5500 UKR:1020 BLR:410 CHN:5050 JPN:5000 KOR:2450
IND:2250 SGP:1250 TWN:770 IDN:1000 MYS:520 THA:830 AUS:775 NZL:105 SAU:1800 IRN:1450
KWT:885 ARE:620 IRQ:590 DZA:450 NGA:445 EGY:690 ZAF:470 TUR:615 ISR:250""".split():
    id,cap=s.split(':')
    atlas['refineries'][id]=round(float(cap)*365*.0017,3)
for k, rows in enumerate([
    'USA-CAN USA-SAU USA-MEX USA-VEN CHN-OMN CHN-SAU CHN-AGO JPN-ARE JPN-SAU KOR-SAU KOR-KWT DEU-RUS DEU-NOR CZE-RUS SVK-RUS POL-RUS FRA-NOR IND-SAU ITA-LBY',
    'USA-CAN DEU-RUS DEU-NOR DEU-NLD AUT-RUS CZE-RUS CZE-NOR SVK-RUS FRA-DZA FRA-NOR FRA-RUS ITA-DZA ITA-RUS ESP-DZA JPN-IDN JPN-MYS JPN-AUS JPN-BRN KOR-IDN KOR-QAT TWN-IDN',
    '', '', 'USA-CAN BRA-PRY ITA-FRA ITA-CHE GBR-FRA AUT-CZE DEU-CZE NLD-DEU ESP-FRA FIN-RUS']):
    atlas['partners'][k]=rows.split()
atlas['islands']='US-HI US-AK ASM GUM MNP PRI UMI VIR FR-GF FR-GP FR-MQ FR-RE FR-YT FR-2A FR-2B PT-20 PT-30 ES-PM ES-TF ES-GC ES-CE ES-ML GRL FRO AU-TAS NZ-CIT'.split()
atlas['islands'].extend(["NO-21", "BVT+00?"])
canadian_territories = ("CA-YT", "CA-NT", "CA-NU")
atlas['islands'].extend(canadian_territories)
atlas['islands'].append('JP-47')


def canada_power(source):
    """Use annual net generation shares and monthly shares of available power."""
    path = source / "can-province-territory-electricity-2000" / "packet.json"
    measures = ("generation.total", "generation.hydro", "generation.nuclear", "generation.steam",
                "generation.internal-combustion", "generation.combustion-turbine", "available.total")
    flows = ("exchange.to-usa", "exchange.total-receipts", "exchange.purchased-from-usa", "exchange.other-from-usa")
    series = {}
    for r in json.loads(path.read_text(encoding="utf-8"))["records"]:
        region = r["subject"]["id"]
        key = r["metric"].removeprefix("energy.region.electricity.")
        month = int(r["period"]["start"][5:7])
        values = series.setdefault(region, {}).setdefault(key, {})
        if (r["unit"] != "MWh" or r["period"]["start"] != f"2000-{month:02}-01"
                or r["period"]["end"] != f"2000-{month:02}-{calendar.monthrange(2000, month)[1]}"
                or r["period"]["precision"] != "month" or r["subject"]["mapping"] != "exact"
                or r["status"] != "documented" or month in values
                or key not in (measures + flows if region == "CAN" else measures)):
            raise ValueError(f"Invalid Canadian observation {r['id']}")
        values[month] = r["value"]
    months = range(1, 13)
    if any(v.keys() != set(months) for row in series.values() for v in row.values()):
        raise ValueError("Missing month in Canadian power series")
    national = series.pop("CAN")
    if len(series) != 13:
        raise ValueError("Missing province or territory")
    for m in months:
        for territory in canadian_territories:
            row = series[territory]
            if row["generation.total"][m] != row["available.total"][m]:
                raise ValueError(f"Unaccounted exchange for {territory}, month {m}")
        for key in measures:
            if sum(row[key][m] for row in series.values() if key in row) != national[key][m]:
                raise ValueError(f"Unreconciled Canadian {key}, month {m}")
        for region, row in series.items():
            residual = row["generation.total"][m] - sum(row[k][m] for k in measures[1:6] if k in row)
            if residual != (3005 if region == "CA-AB" and m == 12 else 0):
                raise ValueError(f"Unexpected unallocated generation for {region}, month {m}")
        sent, received, purchased, other = (national[k][m] for k in flows)
        if (received != purchased + other or
                national["generation.total"][m] + received - sent != national["available.total"][m]):
            raise ValueError(f"Unreconciled Canada–US exchange, month {m}")
        atlas["exchanges"].extend([dict(a="CAN", b="USA", month=m, volume=sent / 1e6),
                                   dict(a="USA", b="CAN", month=m, volume=received / 1e6)])

    def annual(row):
        # Some monthly net figures are negative. Aggregate first and retain the
        # reported total, including the 3,005 MWh not assigned to a technology.
        hydro = sum(row.get("generation.hydro", {}).values())
        nuclear = sum(row.get("generation.nuclear", {}).values())
        other = sum(row["generation.total"].values()) - hydro - nuclear
        available = sum(row["available.total"].values())
        if min(hydro, nuclear, other) < 0 or available <= 0:
            raise ValueError("Invalid Canadian generation breakdown")
        return hydro, nuclear, other, available

    water, atom, remainder, load = annual(national)
    mix, demand = {}, {}
    for region, row in series.items():
        hydro, nuclear, other, available = annual(row)
        # Steam, turbine and engine totals are technologies, not individual fuels.
        shares = [other / remainder] * 8
        shares[3], shares[4] = nuclear / atom, hydro / water
        mix[region] = shares
        demand[region] = available / load
    if any(row["available.total"][m] < 0 for row in series.values() for m in months) or any(
            national["available.total"][m] <= 0 for m in months):
        raise ValueError("Invalid Canadian monthly load")
    monthly = [{region: row["available.total"][m] / national["available.total"][m]
                for region, row in series.items()} for m in months]
    return dict(mix=mix, demand=demand, monthlyDemand=monthly)


def japanese_power(regions):
    # Estimated prefectural distribution. See docs/calibration/japonsko-2000.md.
    # Okinawa is settled independently of the 50/60 Hz mainland networks.
    path = root / 'data/catalogs/regional-output-2000.json'
    output = json.loads(path.read_text(encoding="utf-8"))["countries"]["JPN"]["regionalGdp"]
    total_gdp = sum(output.values())
    people = sum(r["population"] for r in regions)
    demand, mix = {}, {}
    thermal = [{1, 7, 8, 12, 22, 23, 28, 33, 35, 42}, {12, 14, 23, 27, 28, 40},
               {12, 14, 23, 27, 28, 33, 35}]
    nuclear = {1: 1, 2: 1, 4: 2, 7: 9, 8: 1, 15: 8, 17: 1, 18: 11,
               22: 4, 32: 1, 38: 2, 41: 4, 46: 2}
    renewable = [{15, 16, 20, 21, 22}, {1, 2, 5, 46}, {23, 40, 43}, {1, 13, 27}]
    for region in sorted(regions, key=lambda x: x["id"]):
        key = region["id"]
        if key == "JP-47":
            continue
        n = int(key[-2:])
        weight = demand[key] = .56 * output[key] / total_gdp + .44 * region["population"] / people
        mix[key] = [weight * (1.4 if n in sites else .55) for sites in thermal + [set()] + renewable]
        mix[key][3] = nuclear.get(n, 0)
    for i, column in enumerate(zip(*mix.values())):
        total = sum(column)
        for row in mix.values():
            row[i] = round(row[i] / total, 11)
    total = sum(demand.values())
    return dict(mix=mix, demand={k: round(v / total, 11) for k, v in demand.items()},
                sites=["JP-42", "JP-12", "JP-14", "JP-18", "JP-16", "JP-01", "JP-40", "JP-27"])


def regional_power():
    # Keep one physical account per country and distribute each month's settled output.
    source = research.parent / "m5-energy-regional"
    us_path = source / "us-state-power-generation-and-capacity-2000" / "packet.json"
    us = {}
    for r in json.loads(us_path.read_text(encoding="utf-8"))["records"]:
        key = r["subject"]["id"]
        kind, fuel = r["metric"].split(".")[-2:]
        expected = {"net-generation": "MWh", "nameplate-capacity": "MW", "sales": "MWh"}[kind]
        values = us.setdefault(key, {}).setdefault(kind, {})
        if (r["unit"] != expected or r["period"]["start"] != "2000-01-01" or fuel in values or
                r["status"] != "documented" or r["subject"]["mapping"] != "exact"):
            raise ValueError(f"Invalid regional power observation {r['id']}")
        values[fuel] = r["value"]
    reference = us.pop("USA")
    if len(us) != 51:
        raise ValueError("Incomplete state coverage")
    for kind, values in reference.items():
        for fuel, total in values.items():
            # EIA rounds MWh and MW to whole units in each reporting area.
            entries = [state[kind][fuel] for state in us.values() if fuel in state[kind]]
            if abs(total - sum(entries)) > (len(entries) + 1) * .5:
                raise ValueError(f"Unreconciled US {kind} for {fuel}")
    # Net pumping is already a storage flow, not a second primary energy source.
    groups = [("coal",), ("natural-gas", "other-gases"), ("petroleum", "other"), ("nuclear",),
              ("hydro",), ("wind",), ("solar",), ("geothermal", "wood", "other-biomass")]

    def by_source(state, kind):
        return [sum(state[kind].get(fuel, 0) for fuel in group) for group in groups]

    generation = {k: by_source(s, "net-generation") for k, s in us.items()}
    capacity = {k: by_source(s, "nameplate-capacity") for k, s in us.items()}
    totals = [sum(column) for column in zip(*generation.values())]
    usa = dict(mix={k: [v / t for v, t in zip(row, totals)] for k, row in generation.items()},
               demand={k: s["sales"]["total"] / reference["sales"]["total"] for k, s in us.items()},
               sites=[max(capacity, key=lambda k: capacity[k][i]) for i in range(8)])

    nor_path = source / "nor-historical-county-electricity-generation-and-use-1999-2001" / "packet.json"
    county_output, county_load = {}, {}
    for r in json.loads(nor_path.read_text(encoding="utf-8"))["records"]:
        if r["period"]["start"] != "2000-01-01" or r["period"]["precision"] != "year":
            continue
        if r["metric"] == "energy.region.electricity.generation.reported" and r["unit"] == "MWh":
            values = county_output
        elif r["metric"] == "energy.region.electricity.consumption.net.all" and r["unit"] == "GWh":
            values = county_load
        else:
            continue
        key = r["subject"]["id"]
        if key in values or r["status"] != "documented" or r["subject"]["mapping"] != "exact":
            raise ValueError(f"Invalid county power observation {r['id']}")
        values[key] = r["value"]
    for values in (county_output, county_load):
        national = values.pop("NOR")
        if len(values) != 20 or abs(national - sum(values.values())) > 10:
            raise ValueError(f"Unreconciled Norwegian power data: {national} vs {sum(values.values())}")
    if county_output.keys() != county_load.keys():
        raise ValueError("Missing Norwegian county")
    # County source splits are unavailable. Apply the reported totals to all plant types.
    nor = dict(mix={k: [v / sum(county_output.values())] * 8 for k, v in county_output.items()},
               demand={k: v / sum(county_load.values()) for k, v in county_load.items()})
    return {"USA": usa, "NOR": nor, "CAN": canada_power(source)}


atlas["regional"] = regional_power()
world = json.loads((root / 'data/scenarios/00-world.json').read_text(encoding="utf-8"))
for country in world["countries"]:
    if country["id"] == "JPN":
        atlas["regional"]["JPN"] = japanese_power(country["regions"])
    if country["id"] in atlas["regional"]:
        assert atlas["regional"][country["id"]]["mix"].keys() <= {r["id"] for r in country["regions"]}
assert set(atlas['islands']) <= {r['id'] for c in world['countries'] for r in c['regions']}
for p in sorted(research.glob('*/packet.json')):
    for r in json.loads(p.read_text(encoding="utf-8"))['records']:
        name=r['id']
        if '-2000-' not in name: continue
        if name == 'vat-2000-gas-imports-capacity-annual-equivalent':
            if (r['subject']['id'] != 'VAT' or r['unit'] != 'TWh' or r['status'] != 'qualified-estimate'
                    or r['metric'] != 'energy.gas.imports.capacity-annual-equivalent' or r['value'] <= 0):
                raise ValueError(f"Invalid annual gas supply limit {name}")
            lines(1, f"ITA-VAT:{r['value']}")
        if r['metric']=='energy.electricity.flow.cross-border' and '-month-' in name:
            _,_,a,b,*_=name.upper().split('-')
            atlas['exchanges'].append(dict(a=a,b=b,month=int(name[-2:]),volume=r['value']/1000))
        if name.endswith('flow-physical-import-export-balance-annual'):
            atlas['netImports'][r['subject']['id']]=r['value']/1000
assert len(atlas['exchanges']) == 192 and len(atlas['netImports']) == 4
assert any(l['carrier'] == 1 and l['b'] == 'VAT' for l in atlas['lines'])
assert len({(e['a'], e['b'], e['month']) for e in atlas['exchanges']}) == len(atlas['exchanges'])
catalog = root / 'data/catalogs/energy-network-2000.json'
if args.lines_only:
    # Preserve the other sections, including regional profiles produced
    # by separate national imports and their original numeric precision.
    original = catalog.read_text(encoding="utf-8")
    initial = json.loads(original)
    if not isinstance(initial.get("lines"), list):
        raise ValueError("Missing corridor list")
    start = original.index("[", original.index('"lines"'))
    _, end = json.JSONDecoder().raw_decode(original, start)
    lines_json = json.dumps(atlas["lines"], indent=2).replace("\n", "\n  ")
    output = original[:start] + lines_json + original[end:]
    if json.loads(output) != {**initial, "lines": atlas["lines"]}:
        raise ValueError("Unexpected change outside the corridor list")
else:
    output = json.dumps(atlas, indent=2) + "\n"
catalog.write_text(output, encoding="utf-8")
