"""Compare complete community-audit runs with independent census observations.

Use CSV files written by WorldSim.Cli. The observations below are exclusively
for offline scoring. Definitions and links are in docs/calibration/communities.md.
"""

import csv
import math
import statistics
import sys
from pathlib import Path

# Country, elapsed months, column, measured share in percent.
CHECKS = [
    ('CAN', 12, 'en', 59.1), ('CAN', 12, 'fr', 22.9),
    ('CAN', 72, 'en', 57.8), ('CAN', 72, 'fr', 22.1),
    ('FIN', 72, 'native', 91.7), ('LVA', 72, 'affiliation', 59.0),
    ('SGP', 60, 'affiliation', 75.7),
]


def read(path):
    observations = {}
    seeds = set()
    with Path(path).open(encoding='utf-8-sig', newline='') as stream:
        for record in csv.DictReader(stream):
            seeds.add(record['seed'])
            key = int(record['month']), record['id']
            if key in observations:
                raise ValueError(f'{path}: duplicate {key}')
            for field in ('native', 'affiliation', 'fr', 'en', 'barrier', 'integration',
                          'exclusion', 'grievance', 'voice'):
                value = float(record[field])
                limit = 1 if field in ('native', 'affiliation', 'fr', 'en') else 100
                if not math.isfinite(value) or not 0 <= value <= limit:
                    raise ValueError(f'{path}: {key} {field} outside bounds')
            observations[key] = record
    if len(seeds) != 1:
        raise ValueError(f'{path}: expected one seed')
    countries = {country for month, country in observations if month == 0}
    if len(countries) != 198 or any((m, c) not in observations for m in range(73) for c in countries):
        raise ValueError(f'{path}: incomplete 72-month World 2000 run')
    return seeds.pop(), observations, countries


def compare(paths):
    used = set()
    for path in paths:
        seed, data, countries = read(path)
        if seed in used:
            raise ValueError(f'Duplicate seed {seed}')
        used.add(seed)
        print(f'Seed {seed} · {len(data)} country-month records')
        baseline, actual = [], []
        for country, month, column, target in CHECKS:
            start = 100 * float(data[0, country][column])
            result = 100 * float(data[month, country][column])
            baseline.append(abs(start - target))
            actual.append(abs(result - target))
            print(f'  {country} +{month:02} {column:12} {start:.3f} -> {result:.3f} vs {target:.1f}')
        print(f'  Mean absolute error (pp): static {statistics.mean(baseline):.3f}, simulated {statistics.mean(actual):.3f}')
        for field in ('native', 'affiliation'):
            changes = {c: 100 * (float(data[72, c][field]) - float(data[0, c][field])) for c in countries}
            top = sorted(changes, key=lambda c: (-abs(changes[c]), c))[:5]
            print(f'  {field} mean absolute change (pp) {statistics.mean(map(abs, changes.values())):.3f}',
                  ', '.join(f'{c} {changes[c]:+.2f}' for c in top))
        print('  Incidents', sum(int(row['incident']) for (m, _), row in data.items() if m <= 72))
        print('  Countries with minority parties', sorted({c for (m, c), row in data.items()
                                                            if m <= 72 and int(row['party'])}))
        for field in ('barrier', 'exclusion', 'grievance'):
            print(' ', field, *(f'{statistics.mean(float(data[m, c][field]) for c in countries):.2f}' for m in (0, 72)))


if __name__ == '__main__':
    if len(sys.argv) < 3:
        raise SystemExit('Usage: python3 scripts/check-communities.py first.csv second.csv [more.csv ...]')
    compare(sys.argv[1:])
