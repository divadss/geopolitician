"""Extract annual observations from the public World Development Indicators CSV bundles."""
import csv
import hashlib
import io
import json
from pathlib import Path
import sys
import zipfile


SERIES = {
    'population': 'SP.POP.TOTL',
    'births': 'SP.DYN.CBRT.IN',
    'deaths': 'SP.DYN.CDRT.IN',
    'prices': 'FP.CPI.TOTL.ZG',
    'migration': 'SM.POP.NETM',
}
directory = Path(sys.argv[1])
for name, indicator in SERIES.items():
    archive = directory / (indicator + '.zip')
    with zipfile.ZipFile(archive) as bundle:
        member, = [item for item in bundle.namelist() if item.startswith('API_') and item.endswith('.csv')]
        table = bundle.read(member).decode('utf-8-sig')
    rows = list(csv.reader(io.StringIO(table)))
    if rows[0][:2] != ['Data Source', 'World Development Indicators'] or rows[2][0] != 'Last Updated Date':
        raise ValueError(f'Unexpected World Bank catalog {archive}')
    observations = []
    for row in csv.DictReader(io.StringIO('\n'.join(table.splitlines()[4:]))):
        if row['Indicator Code'] != indicator:
            raise ValueError(f'Unexpected series in {archive}')
        for year in range(2000, 2006):
            value = row[str(year)]
            observations.append({'countryiso3code': row['Country Code'], 'date': str(year),
                                 'value': float(value) if value else None, 'indicator': {'id': indicator}})
    metadata = {'pages': 1, 'total': len(observations), 'lastupdated': rows[2][1],
                'downloadSha256': hashlib.sha256(archive.read_bytes()).hexdigest()}
    (directory / (name + '.json')).write_text(json.dumps([metadata, observations]) + '\n')
