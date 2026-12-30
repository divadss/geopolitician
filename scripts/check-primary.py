"""Verify complete, paired rural-audit 48 all reports without mixing seeds or seasons."""
import csv
import math
import sys
from collections import defaultdict

CASES = {'control': (1, 48), 'fertiliser': (13, 24), 'oil': (13, 24),
         'drought': (13, 36), 'clearing': (13, 48), 'war': (13, 24)}


def read(path):
    with open(path, newline='', encoding='utf-8') as source:
        data = defaultdict(dict)
        seeds = set()
        for row in csv.DictReader(source):
            seed, case, month, country = row.pop('seed'), row.pop('case'), int(row.pop('month')), row.pop('id')
            seeds.add(seed)
            values = {k: float(v) for k, v in row.items()}
            if country in data[case, month] or not all(math.isfinite(x) for x in values.values()):
                raise ValueError(f'{path} duplicate or invalid record {country} {case} {month}')
            if values['animals'] + values['fish'] > values['food'] + .00001:
                raise ValueError(f'{path} double-counted food {country} {case} {month}')
            data[case, month][country] = values
    if len(seeds) != 1 or len(data.get(('control', 1), {})) != 198:
        raise ValueError(f'{path} requires a single full-world seed')
    expected = {(c, m) for c, (first, last) in CASES.items() for m in range(first, last + 1)}
    if set(data) != expected:
        raise ValueError(f'{path} requires 48 all, unexpected or missing months {sorted(expected ^ set(data))}')
    for (case, month), countries in data.items():
        if len(countries) < 198:
            raise ValueError(f'{path} incomplete world {case} {month}')
        net = sum(r['imports'] - r['exports'] for r in countries.values())
        if abs(net) > .02:
            raise ValueError(f'{path} timber trade mismatch {case} {month} {net}')
    return seeds.pop(), data


def aggregate(data, case, end):
    rows = [r for m in range(end - 11, end + 1) for r in data[case, m].values()]

    def total(field):
        return sum(r[field] for r in rows)

    def closing(field):
        return sum(r[field] for r in data[case, end].values())

    return dict(food=100 * total('food') / total('need'), intake=100 * total('consumed') / total('need'),
                fish=total('catch') / 1e6, logs=total('cut') / 1e6, forest=closing('forest') / 1e6,
                standing=closing('standing') / 1e9, water=total('water') / 1e9, exports=total('foodExports'),
                stockouts=sum(r['days'] < 2 for r in rows), wars=max(r['conflicts'] for r in rows))


def verify(paths):
    seeds = set()
    for path in paths:
        seed, data = read(path)
        if seed in seeds:
            raise ValueError(f'repeated seed {seed}')
        seeds.add(seed)
        for case, (first, last) in CASES.items():
            for month in range(first + 11, last + 1, 12):
                metrics = aggregate(data, case, month)
                print(seed, case, month, *(f'{k}={v:.3f}' for k, v in metrics.items()))
            if case == 'control':
                continue
            base = aggregate(data, 'control', last)
            if case in ('oil', 'drought', 'fertiliser') and metrics['food'] >= base['food']:
                raise ValueError(f'{seed} {case} did not reduce production')
            if case == 'clearing' and metrics['forest'] >= base['forest']:
                raise ValueError(f'{seed} conversion did not reduce forest area')
            if case == 'war' and max(r['conflicts'] for r in data[case, 13].values()) <= max(
                    r['conflicts'] for r in data['control', 13].values()):
                raise ValueError(f'{seed} no additional conflict after intervention')
    if len(seeds) < 2:
        raise ValueError('Provide reports for at least two different seeds')


if __name__ == '__main__':
    verify(sys.argv[1:])
