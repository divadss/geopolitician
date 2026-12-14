"""Compare three complete World 2000 audit-all reports, one row per opening government."""
import argparse
import csv
import json
from math import isfinite, prod
from pathlib import Path
from statistics import mean, median

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / 'docs/calibration'
DATA = ROOT / 'data/catalogs'
DATES = ['2000-02-01'] + [f'{y}-01-01' for y in range(2001, 2006)]


def read_run(path, roster):
    audit = json.loads(path.read_text(encoding='utf-8-sig'))
    if not audit['passed'] or audit['months'] != 60 or [x['date'] for x in audit['samples']] != DATES:
        raise ValueError(f'{path} must cover January 2000 through December 2004 and pass accounting checks')
    series = {code: [] for code in roster}
    for sample in audit['samples']:
        focus = sample['focus']
        if len(focus) != len(roster) or {c['id'] for c in focus} != roster:
            raise ValueError(f"Incomplete or duplicated roster in {path} at {sample['date']}")
        for c in focus:
            series[c['id']].append(c)
    return audit['eventSeed'], series


def growth(s):
    # WDI stocks are mid-year. Compare like calendar years for flow aggregates too.
    field = 'statisticalPopulation' if 'statisticalPopulation' in s[0] else 'population'
    opening = s[0].get('openingStatisticalPopulation', s[0]['openingPopulation'])
    people = (s[-1][field] + s[-2][field]) / (opening + s[1][field])
    real = s[-1]['realRatio'] / s[1]['realRatio']
    return 100 * (people - 1), 100 * (real - 1)


def diff(value, reference):
    return value - reference if value is not None and reference is not None else None


def pct(value):
    return 100 * value if value is not None else None


def supplement(refs, path):
    """Keep the original audit reproducible. Allow one decision per missing cell only."""
    rows = {r['id']: r for r in refs}
    fields = ['pop00', 'pop04', 'unemp04'] + [f'growth0{i}' for i in range(1, 5)] + [f'cpi0{i}' for i in range(5)]
    missing = {(k, f) for k, row in rows.items() for f in fields if not row[f]}
    sources = {k: set() for k in rows}
    with path.open(encoding='utf8') as file:
        for item in csv.DictReader(file):
            key, field, value, source = (item[k] for k in ('id', 'field', 'value', 'source'))
            if (key, field) not in missing:
                raise ValueError(f'Unexpected or repeated reference {key}/{field}')
            missing.remove((key, field))
            if value:
                if not source or not isfinite(float(value)) or (field.startswith('pop') and int(value) <= 0):
                    raise ValueError(f'Invalid reference {key}/{field}')
                rows[key][field] = value
                sources[key].add(source)
            elif not item['reason']:
                raise ValueError(f'Unexplained gap {key}/{field}')
    if missing:
        raise ValueError(f'Missing decisions for {sorted(missing)}')
    return sources


def compare(row, before, run, alternative, opening, history):
    base_pop, base_real = growth(before)
    pop, real = growth(run)
    alt_pop, alt_real = growth(alternative)
    p0, p4 = row['pop00'], row['pop04']
    pop_ref = 100 * (int(p4) / int(p0) - 1) if p0 and p4 else None
    rates = [row[f'growth0{i}'] for i in range(1, 5)]
    real_ref = 100 * (prod(1 + float(g) / 100 for g in rates) - 1) if all(rates) else None
    pop_gap, real_gap = diff(pop, pop_ref), diff(real, real_ref)
    initial, last = run[0], run[-1]
    if opening['population']['opening'] != initial['openingPopulation']:
        raise ValueError('Run does not match the current scenario for ' + row['id'])
    years = run[1:]  # The February sample is a subset of the first calendar year.
    births, deaths, net = (sum(r[key] for r in years) for key in ('births', 'deaths', 'netMigration'))
    residual = last['population'] - initial['openingPopulation'] - births + deaths - net
    food = max(years, key=lambda x: x['foodGap'])
    grid = pct(last['yearEndGridShortfall'])
    unemp = 100 * (1 - last['employment'])
    unemp_ref = float(row['unemp04']) if row['unemp04'] else None
    debt = pct(last['debtRatio'])
    signals = []
    if abs(residual) > initial['openingPopulation'] * .001:
        signals.append('změna populační základny')
    if abs(pop_gap or 0) > 1:
        signals.append('růst populace')
    if abs(real_gap or 0) > 15:
        signals.append('růst HDP')
    if abs(diff(unemp, unemp_ref) or 0) > 5:
        signals.append('nezaměstnanost')
    if food['foodGap'] > .01:
        signals.append('dostupnost jídla')
    if (grid or 0) > 5:
        signals.append('elektřina')
    if (debt or 0) > 100:
        signals.append('dluh')
    if abs(real - alt_real) > 5:
        signals.append('citlivost na události')
    if initial['regime'] in ('Unspecified', 'Hybrid government') and row['id'] in ('FSM', 'PSX', 'TON', 'MCO'):
        signals.append('politický režim')
    if pop_ref is None or real_ref is None:
        signals.append('neúplná reference')
    return dict(
        id=row['id'], name=row['name'], change=row['change'], review=', '.join(signals), note=row['note'],
        pop_base=base_pop, pop_sim=pop, pop_ref=pop_ref, pop_gap=pop_gap, pop_alt=alt_pop,
        gdp_base=base_real, gdp_sim=real, gdp_ref=real_ref, gdp_gap=real_gap, gdp_alt=alt_real,
        population_start=initial['openingPopulation'], population_end=last['population'],
        births=births, deaths=deaths, migration=net, residual=residual,
        gdp_start_usd=opening['annualOutputUsd']['opening'], currency=history['historicalCode'],
        units_usd=history['unitsPerDollar'], debt_start=pct(opening['debtShare']['opening']), debt_end=debt,
        unemployment=unemp, unemployment_ref=unemp_ref, inflation=pct(last['inflation']),
        inflation_ref=float(row['cpi04']) if row['cpi04'] else None,
        food_mean=pct(mean(r['foodGap'] for r in years)), food_peak=pct(food['foodGap']),
        food_year=2000 + years.index(food) if food['foodGap'] > .000001 else None,
        food_stock=last['foodStockMonths'], energy=pct(last['energyCoverage']), grid_gap=grid,
        regime_start=initial['regime'], regime_end=last['regime'], stability=last['stability'], support=last['support'],
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('before', 'after', 'alternative'):
        parser.add_argument(name, type=Path)
    parser.add_argument('--output', type=Path, default=DOCS / 'audit-zemi-2000.csv')
    parser.add_argument('--supplements', type=Path, help='Decisions for gaps in the original World Bank comparison')
    args = parser.parse_args()
    with (DOCS / 'audit-zemi-podklady.csv').open(encoding='utf8') as f:
        refs = list(csv.DictReader(f))
    opening = json.loads((DATA / 'opening-statistics-audit-2000.json').read_text(encoding='utf8'))['countries']
    history = json.loads((DATA / 'world-2000-profile.json').read_text(encoding='utf8'))['currencies']
    roster = set(opening)
    if len(refs) != len(roster) or {r['id'] for r in refs} != roster:
        raise ValueError('Each opening government needs one observation row')
    extra = supplement(refs, args.supplements) if args.supplements else None
    seed0, base = read_run(args.before, roster)
    seed1, run = read_run(args.after, roster)
    seed2, alt = read_run(args.alternative, roster)
    if seed0 != seed1 or seed1 == seed2:
        raise ValueError('Expected paired runs and a different event seed for the sensitivity check')
    results = []
    for row in refs:
        k = row['id']
        result = compare(row, base[k], run[k], alt[k], opening[k], history[k])
        if extra is not None:
            del result['change'], result['note']  # These refer to the first, archived audit.
            result['additional_series'] = ', '.join(sorted(extra[k]))
        results.append(result)
    with args.output.open('w', encoding='utf8', newline='') as f:
        writer = csv.DictWriter(f, fieldnames=results[0].keys(), lineterminator='\n')
        writer.writeheader()
        for row in results:
            writer.writerow({k: round(v, 6) if isinstance(v, float) else v for k, v in row.items()})
    for metric, threshold in [('pop', 1), ('gdp', 15)]:
        for version in ('base', 'sim', 'alt'):
            errors = [abs(r[metric + '_' + version] - r[metric + '_ref']) for r in results if r[metric + '_ref'] is not None]
            print(metric, version, len(errors), 'MAE', round(mean(errors), 4), 'median', round(median(errors), 4),
                  'above threshold', sum(e > threshold for e in errors))


if __name__ == '__main__':
    main()
