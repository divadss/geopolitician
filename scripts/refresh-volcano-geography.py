"""Extract Smithsonian Holocene volcano coordinates for regional event eligibility."""
import argparse
import hashlib
import json
from pathlib import Path
import re


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('spreadsheet', type=Path)
parser.add_argument('--catalog', type=Path, default=Path('data/catalogs/opening-calibration-2000.json'))
args = parser.parse_args()
raw = args.spreadsheet.read_bytes()
# Parse the row fragments independently so malformed characters in descriptive fields do not affect coordinates.
rows = []
for fragment in re.findall(rb'<Row(?:\s[^>]*)?>(.*?)</Row>', raw, re.DOTALL):
    cells = re.findall(rb'<Data\b[^>]*>(.*?)</Data>', fragment, re.DOTALL)
    if len(cells) >= 11 and cells[0].isdigit():
        rows.append((int(cells[0]), cells[7], float(cells[9]), float(cells[10])))
if len(rows) < 1000 or len({number for number, *_ in rows}) != len(rows):
    raise ValueError('Unexpected volcano catalog format or duplicate identifiers.')
catalog = json.loads(args.catalog.read_text())
catalog['volcanoSources'] = {
    'url': 'https://volcano.si.edu/volcanolist_holocene.cfm',
    'version': '5.4.1',
    'doi': '10.5479/si.GVP.VOTW5-2026.5.4',
    'spreadsheetSha256': hashlib.sha256(raw).hexdigest(),
    'method': 'Cataloged Holocene volcanoes with an observed or dated eruption. Regional centroid within 300 km; no ash forecast.',
}
catalog['volcanoes'] = [
    dict(number=number, latitude=latitude, longitude=longitude)
    for number, evidence, latitude, longitude in rows if evidence in (b'Eruption Observed', b'Eruption Dated')
]
args.catalog.write_text(json.dumps(catalog, indent=2, ensure_ascii=False) + '\n')
