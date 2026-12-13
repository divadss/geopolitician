"""Rebuild the World 2000 national energy corridors. Units are TWh, not route coordinates."""
from pathlib import Path
import json

root = Path(__file__).resolve().parents[1]
research = root / 'data/research/inbox/m5-energy-balances'
codes = set(json.loads((root / 'data/catalogs/energy-2000.json').read_text()))
atlas = dict(lines=[], terminals=[], exchanges=[], netImports={}, refineries={}, partners={}, islands=[])
# Representative national corridors, approximate throughput in TWh/year.
# A later date is an availability gate, never a guaranteed delivery.
def lines(carrier, text):
    for token in text.split():
        pair, amount, *year = token.split(':')
        a, b = pair.split('-')
        assert {a,b} <= codes and a != b, token
        assert not any(row['carrier']==carrier and {a,b}=={row['a'],row['b']} for row in atlas['lines']), token
        atlas['lines'].append(dict(a=a,b=b,carrier=carrier,annual=float(amount),year=int(year[0]) if year else 2000))

lines(4, """
CAN-USA:110 USA-MEX:8 GTM-SLV:2 SLV-HND:2 HND-NIC:2 NIC-CRI:2 CRI-PAN:2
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
ZMB-COD:4 ZMB-NAM:2:2010 KEN-UGA:2 GHA-CIV:3 GHA-TGO:2 BEN-TGO:2 NGA-NER:2
NOR-NLD:6:2008 GBR-NLD:8:2011 GBR-BEL:8:2019 GBR-NOR:12:2021 DEU-NOR:12:2021
""")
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
world = json.loads((root / 'data/scenarios/00-world.json').read_text())
assert set(atlas['islands']) <= {r['id'] for c in world['countries'] for r in c['regions']}
for p in sorted(research.glob('*/packet.json')):
    for r in json.loads(p.read_text())['records']:
        name=r['id']
        if '-2000-' not in name: continue
        if r['metric']=='energy.electricity.flow.cross-border' and '-month-' in name:
            _,_,a,b,*_=name.upper().split('-')
            atlas['exchanges'].append(dict(a=a,b=b,month=int(name[-2:]),volume=r['value']/1000))
        if name.endswith('flow-physical-import-export-balance-annual'):
            atlas['netImports'][r['subject']['id']]=r['value']/1000
assert len(atlas['exchanges'])==168 and len(atlas['netImports'])==4
(root/'data/catalogs/energy-network-2000.json').write_text(json.dumps(atlas,indent=2)+'\n')
