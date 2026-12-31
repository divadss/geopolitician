"""Check and summarise the daily World 2000 trade experiments. No game inputs are written."""
import argparse
import csv
import math
import statistics
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SEEDS = (42, 2000, 2047)
TESTS = ('cars', 'duties', 'chips', 'energy', 'suez', 'hormuz', 'inland', 'island', 'currency', 'war')


def load(path):
    with path.open() as stream:
        return [{k: float(v) if k != 'scenario' else v for k, v in r.items()} for r in csv.DictReader(stream)]


def validate(rows, scenario, seed, length):
    if [r['month'] for r in rows] != list(range(1, length + 1)):
        raise ValueError(f'{scenario} {seed} missing or duplicate month')
    for r in rows:
        if not (r['seed'] == seed and r['scenario'] == scenario and
                all(math.isfinite(x) for x in r.values() if isinstance(x, float)) and
                r['error'] <= 1e-5 and abs(r['exports'] - r['imports']) <= .001 and
                0 <= r['bought'] <= r['approved'] + .001 and 0 <= r['unmet'] <= 1):
            raise ValueError(r)


def mean(rows, field):
    return statistics.fmean(r[field] for r in rows)


def annual(world, seed, references):
    validate(world, 'world', seed, 312)
    for i in range(0, len(world), 12):
        year = 2000 + i // 12
        rows = world[i:i + 12]
        metrics = {k: sum(r[k] for r in rows) for k in ('gdp', 'imports', 'exports', 'bought', 'approved', 'services', 'reexport')}
        metrics['reserves'] = rows[-1]['reserves']
        metrics['economies'] = int(rows[-1]['countries'])
        for field in ('exports', 'imports', 'reserves'):
            obs = [float(r[field]) for r in references[year] if r[field] and float(r[field]) > 0]
            metrics[field + 'Countries'] = len(obs)
            metrics[field + 'Observed'] = sum(obs)
        yield dict(seed=seed, year=year, **metrics, fill=metrics['bought']/metrics['approved'],
                   shortage=mean(rows, 'unmet'), transportDays=mean(rows, 'days'), price=mean(rows, 'price'),
                   concentration=mean(rows, 'concentration'), maxError=max(r['error'] for r in rows))


def crises(world, stress, control, seed):
    validate(control, 'control', seed, 9)
    for check, base in zip(control, world):
        if any(check[k] != base[k] for k in base if k not in ('ms', 'scenario')):
            raise ValueError(f'{seed} control does not replay the baseline at month {base["month"]}')
    if len(stress) != 9 * len(TESTS):
        raise ValueError(f'Incomplete crisis matrix for {seed}')
    for test in TESTS:
        rows = [r for r in stress if r['scenario'] == test]
        validate(rows, test, seed, 9)
        for r, base in zip(rows[:2], control):
            if r['focus'] != base[test] or any(r[k] != base[k] for k in r if k not in ('ms', 'scenario', 'focus')):
                raise ValueError(f'{seed} {test} different initial conditions')
        active = rows[2:7]
        if test in ('inland', 'island') and (max(r['focus'] for r in active) != 0 or rows[-1]['focus'] <= 0):
            raise ValueError(f'{seed} {test} closure or recovery missing')
        if test in ('suez', 'hormuz') and min(r['focus'] for r in active) < .899:
            raise ValueError(f'{seed} {test} passage restriction missing')
        if test in ('war', 'chips') and not rows[-1]['warDays']:
            raise ValueError(f'{seed} {test} war not started')
        observed, baseline = mean(active, 'focus'), mean(control[2:7], test)
        if test == 'cars' and observed <= baseline:
            raise ValueError(f'{seed} automotive integration missing')
        if test in ('duties', 'energy', 'currency') and observed >= baseline:
            raise ValueError(f'{seed} {test} did not restrict purchases')
        if test == 'suez' and mean(active, 'days') <= mean(control[2:7], 'days'):
            raise ValueError(f'{seed} Suez closure did not delay traffic')
        yield dict(seed=seed, scenario=test, before=mean(rows[:2], 'focus'), during=observed,
                   control=baseline, difference=observed - baseline, controlLastTwo=mean(control[7:], test),
                   lastTwo=mean(rows[7:], 'focus'), warDays=int(rows[-1]['warDays']),
                   tradeChange=mean(active, 'bought')/mean(world[2:7], 'bought')-1,
                   daysChange=mean(active, 'days')-mean(world[2:7], 'days'),
                   shortageChange=mean(active, 'unmet')-mean(world[2:7], 'unmet'),
                   peakArrears=max(r['arrears'] for r in rows), maxError=max(r['error'] for r in rows))


def write(path, rows):
    with path.open('w', newline='') as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]), lineterminator='\n')
        writer.writeheader()
        for row in rows:
            writer.writerow({k: format(v, '.10g') if isinstance(v, float) else v for k, v in row.items()})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('worlds', type=Path)
    parser.add_argument('episodes', type=Path)
    parser.add_argument('destination', type=Path)
    args = parser.parse_args()
    annual_rows, stress_rows = [], []
    reference = defaultdict(list)
    with (ROOT / 'docs/calibration/world-reference.csv').open() as stream:
        for record in csv.DictReader(stream):
            reference[int(record['year'])].append(record)
    for seed in SEEDS:
        world = load(args.worlds / f'world{seed}.csv')
        stress = load(args.episodes / f'stress{seed}.csv')
        control = load(args.episodes / f'control{seed}.csv')
        annual_rows.extend(annual(world, seed, reference))
        stress_rows.extend(crises(world, stress, control, seed))
    args.destination.mkdir(parents=True, exist_ok=True)
    write(args.destination / 'trade-annual.csv', annual_rows)
    write(args.destination / 'trade-episodes.csv', stress_rows)
    print(f'{len(annual_rows)} world years, {len(stress_rows)} experiments')


if __name__ == '__main__':
    main()
