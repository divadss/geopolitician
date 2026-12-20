"""Audit annual WorldSim.Cli horizon JSONL runs. Only Python's standard library is needed."""

import argparse
import csv
import json
import math
import sqlite3
import statistics
from pathlib import Path

TARGETS = (2024, 2049, 2099)
SECTORS = ('industry', 'services')
STOCKS = ('debt', 'cash', 'savings', 'privateDebt')


def read(path):
    rows = []
    with path.open(encoding='utf-8') as f:
        for line in f:
            data = json.loads(line)
            year = data['year']
            if rows and (rows[-1]['year'] + 1 != year or rows[-1]['seed'] != data['seed']):
                raise ValueError(f'{path} inconsistent year or seed at {year}')
            countries = data['countries']
            if not countries or len({c['id'] for c in countries}) != len(countries):
                raise ValueError(f'{path} duplicate or missing countries at {year}')
            if sum(c['population'] for c in countries) != data['population']:
                raise ValueError(f'{path} population mismatch at {year}')
            for c in countries:
                if any(isinstance(v, float) and not math.isfinite(v) for v in c.values()):
                    raise ValueError(f'{path} nonfinite value at {year} {c["id"]}')
            rows.append(data)
    if not rows:
        raise ValueError(f'{path} contains no complete years')
    return rows


def compare(first, second):
    if first[0]['seed'] != second[0]['seed']:
        raise ValueError('Replay requires the same event seed')
    for a, b in zip(first, second, strict=True):
        for k in a.keys() | b.keys():
            if k != 'timing' and a.get(k) != b.get(k):
                raise ValueError(f'Replay differs in {a["year"]} field {k}')


def write(path, rows):
    with path.open('w', encoding='utf-8', newline='') as f:
        table = csv.DictWriter(f, fieldnames=list(rows[0]), lineterminator='\n')
        table.writeheader()
        table.writerows(rows)


def cohort(rows, field):
    values = sorted(c[field] for c in rows if c[field] is not None)
    if not values:
        return {field + suffix: None for suffix in ('Median', 'P95', 'Max')}
    return {field + 'Median': statistics.median(values), field + 'P95': values[math.ceil(.95 * len(values)) - 1],
            field + 'Max': values[-1]}


def audit(run, series):
    prior = {}
    years = []
    detail = []
    exposure = 0
    totals = dict.fromkeys(('wars', 'renewals', 'coups', 'splits', 'unions'), 0)
    for row in series:
        year = row['year']
        countries = {c['id']: c for c in row['countries']}
        exposure += sum(c['months'] for c in countries.values()) / 12
        events = {k: len(row[k]) if isinstance(row[k], list) else row[k] for k in totals}
        for k, count in events.items():
            totals[k] += count
        alerts = 0
        totals_by_flag = dict.fromkeys(('high-cash', 'high-debt', 'high-savings', 'high-privateDebt',
                                       'population-shock', 'population-scope', 'technology-stalled', 'output-shock'), 0)
        for code, country in countries.items():
            old = prior.get(code)
            flags = []
            if not 0 < country['months'] <= 12 or min(country[k] for k in ('births', 'deaths', 'population')) < 0:
                raise ValueError(f'{run} invalid demography {code} {year}')
            if country['population'] == 0:
                flags.append('empty-population')
            if not country['real'] or country['real'] < 0:
                flags.append('nonpositive-output')
            if any(country[field] is None for field in STOCKS):
                flags.append('incomplete-accounts')
            # Screening thresholds are diagnostic. Do not feed them into the simulation.
            for field, threshold in [('cash', 1), ('debt', 2), ('privateDebt', 1.5), ('savings', 4)]:
                if (country[field] or 0) > threshold:
                    flags.append('high-' + field)
            if country['months'] < 12:
                flags.append('partial-year')
            residual = growth = real_growth = None
            if old and old['population']:
                growth = country['population'] / old['population'] - 1
                residual = (country['population'] - old['population'] - country['births'] +
                            country['deaths'] - country['migration'])
                if old['real'] and country['real'] is not None:
                    real_growth = country['real'] / old['real'] - 1
                    if abs(real_growth) > .5:
                        flags.append('output-shock')
                if abs(growth) > .05:
                    flags.append('population-shock')
                if abs(residual) > max(10, .001 * old['population']):
                    flags.append('population-scope')
                if year > 2026:
                    if all(old[k] == country[k] for k in SECTORS):
                        flags.append('technology-stalled')
                    for k in SECTORS:
                        if old[k] and country[k] and not .999999 <= country[k] / old[k] <= 1.15:
                            flags.append('technology-change-' + k)
                        if country[k] is None or country[k] <= 0:
                            flags.append('missing-' + k)
            alerts += bool(flags)
            for flag in flags:
                if flag in totals_by_flag:
                    totals_by_flag[flag] += 1
            detail.append(dict(run=run, year=year, **country, growth=growth, realGrowth=real_growth, populationResidual=residual,
                               flags='|'.join(flags)))
        summary = dict(run=run, seed=row['seed'], year=year, countries=len(countries),
                       population=row['population'], flagged=alerts, events=row['events'], **events,
                       exits='|'.join(sorted(prior.keys() - countries.keys())),
                       newStates='|'.join(row['splits']), newUnions='|'.join(row['unions']),
                       **totals_by_flag, **row['timing'])
        summary['realOutputUsdMillions'] = sum(c['real'] for c in countries.values())
        for field in STOCKS + ('fund',) + SECTORS + ('research', 'milestones'):
            summary.update(cohort(countries.values(), field))
        for k, count in totals.items():
            summary[k + 'Total'] = count
            summary[k + 'Per100CountryYears'] = 100 * count / exposure
        years.append(summary)
        prior = countries
    return years, detail


def storage(prefix, series):
    """Measure separate one-year databases and interpolate archive space, excluding WAL."""
    rows = []
    previous = None
    cumulative = 0
    for row in series:
        timing = row['timing']
        if timing['readMs'] is None:
            continue
        n = row['year'] - 1999
        path = Path(f'{prefix}.{n}.db')
        db = sqlite3.connect(path.resolve().as_uri() + '?mode=ro', uri=True)
        try:
            sizes = dict(db.execute('SELECT name, SUM(pgsize) FROM dbstat GROUP BY name'))
            checkpoints = list(db.execute('SELECT day, length(payload) FROM checkpoints ORDER BY day'))
            events, = db.execute('SELECT count(*) FROM events').fetchone()
            page, = db.execute('PRAGMA page_size').fetchone()
            pages, = db.execute('PRAGMA page_count').fetchone()
        finally:
            db.close()
        if len(checkpoints) != 2 or events != row['events'] or (not previous and n != 1):
            raise ValueError(f'Expected an isolated year matching the input at {path}')
        current = sum(sizes.get(k, 0) for k in ('runs', 'run_recovery', 'run_blocks', 'sqlite_autoindex_run_blocks_1'))
        # A continuous campaign stores the opening and running state once,
        # then one new checkpoint and another year of history at each close.
        opening = math.ceil(checkpoints[0][1] / page) * page
        increment = sum(sizes.values()) - current - opening
        if previous is None:
            cumulative = opening + increment
        else:
            distance = n - previous[0]
            cumulative += distance * previous[1] + (distance + 1) * (increment - previous[1]) / 2
        previous = (n, increment)
        rows.append(dict(year=row['year'], events=events, monthMs=timing['monthMs'],
                         readMs=timing['readMs'], bytesWithWal=timing['bytes'], dbBytes=pages * page,
                         liveBytes=current, checkpointPayloadBytes=checkpoints[-1][1],
                         annualArchiveBytes=increment, estimatedCumulativeBytes=round(cumulative + current)))
    if not rows:
        raise ValueError('No database samples in the first input')
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('inputs', nargs='+', type=Path)
    parser.add_argument('--repeat', type=Path, help='require agreement with first run, excluding timings')
    parser.add_argument('--through', type=int, help='require this closing year')
    parser.add_argument('--out', required=True, type=Path)
    parser.add_argument('--storage-prefix', type=Path, help='prefix used with horizon --sample in first input')
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    years, countries = [], []
    for i, path in enumerate(args.inputs):
        series = read(path)
        if args.through and series[0]['year'] != 2000:
            raise ValueError(f'{path} requires the full series starting in 2000')
        if args.through and series[-1]['year'] != args.through:
            raise ValueError(f'{path} ended in {series[-1]["year"]}, expected {args.through}')
        if i == 0 and args.repeat:
            compare(series, read(args.repeat))
        if i == 0 and args.storage_prefix:
            write(args.out / 'db.csv', storage(args.storage_prefix, series))
        annual, panel = audit(path.stem, series)
        years.extend(annual)
        countries.extend(panel)
    write(args.out / 'annual.csv', years)
    write(args.out / 'countries.csv', countries)
    peaks = [row for row in years if row['year'] in TARGETS]
    if peaks:
        write(args.out / 'checkpoints.csv', peaks)
    print(f'{len(years)} annual observations, {len(countries)} country-years')


if __name__ == '__main__':
    main()
