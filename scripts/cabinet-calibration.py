"""Compare annual regime-audit output with anonymized ParlGov observations.

Run this after the simulation. The engine does not read the benchmark.
No individual officer, party or cabinet names are retained.
"""
import argparse
import csv
import json
from calendar import monthrange
from collections import defaultdict
from datetime import date
from pathlib import Path
from statistics import median, quantiles

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = ROOT / 'docs/calibration/cabinet-benchmark.csv'
ALTERNATION = REFERENCE.with_name('cabinet-alternation.csv')
FIRST, LAST = 2000, 2022
SHORT_TERM = 913
FIELDS = ('country', 'poll', 'start', 'parties', 'seats', 'total', 'caretaker')


def rows(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        yield from csv.DictReader(stream)


def in_period(day):
    return FIRST <= date.fromisoformat(day).year <= LAST


def extract(elections, cabinets, target):
    """Build the public, fixed-country comparison panel from two independent source tables."""
    rules = json.loads((ROOT / 'data/catalogs/constitutions-2000.json').read_text(encoding='utf-8'))
    eligible = {c for c, law in rules.items() if law['executive'] in ('Parliamentary', 'Dual', 'AssemblyPresident')}
    polls = {r['election_id']: (r['country_name_short'], r['election_date']) for r in rows(elections)
             if r['election_type'] == 'parliament' and r['country_name_short'] in eligible and in_period(r['election_date'])}
    if not polls or len(set(polls.values())) != len(polls):
        raise ValueError('Missing or duplicated elections')
    groups = defaultdict(list)
    for r in rows(cabinets):
        if r['election_id'] in polls and r['cabinet_party'] == '1' and in_period(r['start_date']):
            if polls[r['election_id']] != (r['country_name_short'], r['election_date']):
                raise ValueError('Elections do not match cabinet table')
            groups[r['cabinet_id']].append(r)
    if not groups:
        raise ValueError('No matching cabinet observations')
    ledger = defaultdict(list)
    for group in groups.values():
        day = group[0]['start_date']
        poll = polls[group[0]['election_id']]
        if len(set(r['party_id'] for r in group)) != len(group) or any(
                any(r[k] != group[0][k] for k in ('start_date', 'election_id', 'election_seats_total', 'caretaker'))
                for r in group):
            raise ValueError(f'Inconsistent cabinet at {poll} on {day}')
        ledger[poll].append((day, len(group), sum(int(r['seats']) for r in group),
                             int(group[0]['election_seats_total']), int(group[0]['caretaker'])))
    with target.open('w', encoding='utf-8', newline='') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow(FIELDS)
        for poll in sorted(polls.values()):
            for term in sorted(ledger[poll]) or [('', '', '', '', '')]:
                writer.writerow((*poll, *term))


def extract_alternation(cabinets, countries, target):
    """Compare the last regular premier's party at consecutive year ends, discarding identifiers."""
    offices = defaultdict(dict)
    for row in rows(cabinets):
        code = row['country_name_short']
        if code not in countries or row['caretaker'] != '0' or row['prime_minister'] != '1':
            continue
        day = date.fromisoformat(row['start_date'])
        if day.year > LAST:
            continue
        if row['cabinet_party'] != '1' or not row['party_id'] or day in offices[code]:
            raise ValueError(f'No unique regular premier in {code} on {day}')
        offices[code][day] = row['party_id']
    output = []
    for code in sorted(countries):
        previous = None
        changes = []
        for year in range(FIRST, LAST + 1):
            current = max((d for d in offices[code] if d.year <= year), default=None)
            if current is None:
                raise ValueError(f'Missing opening government in {code}')
            party = offices[code][current]
            if previous is not None:
                changes.append(int(previous != party))
            previous = party
        output.append([code, *changes])
    with target.open('w', encoding='utf-8', newline='') as stream:
        writer = csv.writer(stream, lineterminator='\n')
        writer.writerow(['country', *range(FIRST + 1, LAST + 1)])
        writer.writerows(output)


def alternation_reference(path, countries, until):
    changes = {}
    seen = set()
    for row in rows(path):
        code = row['country']
        if code in seen or code not in countries:
            raise ValueError(f'Unexpected country in alternation panel: {code}')
        seen.add(code)
        for year in range(FIRST + 1, until + 1):
            if row.get(str(year)) not in ('0', '1'):
                raise ValueError(f'Missing alternation in {code} in {year}')
            changes[code, year] = row[str(year)] == '1'
    if seen != countries:
        raise ValueError('Incomplete country panel for alternation')
    return changes


def alternation_summary(reference, model, until):
    # Unknown or suspended mandates cannot be counted as stability.
    for year in (None, *range(FIRST + 1, until + 1, 5)):
        last = min(year + 4, until) if year else until
        start = year or FIRST + 1
        window = {k for k in reference if start <= k[1] <= last}
        paired = window.intersection(model)
        yield ('all' if year is None else f'{start}-{last}', len(paired), len(window),
               sum(reference[k] for k in paired), sum(model[k] for k in paired),
               len({k[0] for k in paired if reference[k]}), len({k[0] for k in paired if model[k]}))


def observed(path):
    panel = defaultdict(list)
    for row in rows(path):
        code, day = row['country'], date.fromisoformat(row['poll'])
        entries = panel[code, day]
        if row['start']:
            entries.append((date.fromisoformat(row['start']), *(int(row[k]) for k in FIELDS[3:])))
    if not panel:
        raise ValueError('Missing parliamentary panel')
    return panel


def three_months(start):
    """ParlGov counts calendar months, including the last day of a short month."""
    month = (start.month + 2) % 12 + 1
    year = start.year + (start.month > 9)
    return date(year, month, min(start.day, monthrange(year, month)[1]))


def continuations(panel, provisional, until):
    # A cabinet awaiting a successor can cross a year boundary or an
    # intervening election. Count a prolonged holdover once, from its start.
    starts = defaultdict(list)
    for (country, _), terms in panel.items():
        starts[country].extend(term[0] for term in terms)
    last = date(until, 12, 31)
    for poll, term in provisional:
        country, day = poll
        start = term[0]
        if start < day or not term[-1] or term[1] < 1:
            raise ValueError(f'Invalid continuation at {poll} on {start}')
        # Count only a known interval. A later year may still reveal
        # that a short ongoing holdover passed the three-month mark.
        stop = min((s for s in starts[country] if s >= start), default=last)
        if stop > three_months(start):
            panel[poll].append(term)
    for terms in panel.values():
        terms.sort()


def simulated(paths, countries, until, *, alternation=None):
    by_seed = {}
    pending = defaultdict(list)
    for path in paths:
        covered = defaultdict(set)
        for line in path.read_text(encoding='utf-8').splitlines():
            obj = json.loads(line)
            if 'seed' not in obj or not FIRST <= obj['year'] <= until:
                continue
            seed, year = obj['seed'], obj['year']
            if seed in by_seed and seed not in covered:
                raise ValueError(f'Duplicate seed {seed} in {path}')
            if year != FIRST + len(covered[seed]):
                raise ValueError(f'Unexpected year {year} for seed {seed} in {path}')
            covered[seed].add(year)
            panel = by_seed.setdefault(seed, defaultdict(list))
            if obj['institutions'].get('on', f'{year}-12-31') != f'{year}-12-31':
                raise ValueError(f'Incomplete year {year} for seed {seed} in {path}')
            series = obj['institutions']['cabinetYear']
            if alternation is not None:
                switches = series.get('leaderChanges')
                if not isinstance(switches, dict) or any(type(v) is not bool for v in switches.values()) or (
                        year == FIRST and switches):
                    raise ValueError(f'Missing or invalid leaderChanges in {path} for seed {seed} in {year}')
                alternation.setdefault(seed, {}).update({(c, year): changed for c, changed in switches.items()
                                                         if c in countries})
            for row in series['polls']:
                c, day = row['Country'], date.fromisoformat(row['Date'])
                if c not in countries:
                    continue
                if (c, day) in panel or day.year != year:
                    raise ValueError(f'Invalid parliamentary election {c} {day}')
                panel[c, day] = []
            for row in series['appointments']:
                poll = row['Country'], date.fromisoformat(row['Poll'])
                if poll[0] not in countries or poll[1].year < FIRST:
                    continue
                start = date.fromisoformat(row['Start'])
                if start.year != year or poll not in panel:
                    raise ValueError(f'Unmatched appointment at {poll} on {start}')
                term = start, row['Parties'], row['Seats'], row['Total'], int(row['Caretaker'])
                if row.get('Continuation'):
                    pending[seed].append((poll, term))
                else:
                    panel[poll].append(term)
        if not covered:
            raise ValueError(f'No observations in {path}')
        for seed, years in covered.items():
            if years != set(range(FIRST, until + 1)):
                raise ValueError(f'Incomplete annual series for seed {seed} in {path}')
    for seed, temporary in pending.items():
        continuations(by_seed[seed], temporary, until)
    return by_seed


def summarize(panel, until=LAST, *, allow_empty=False):
    """Keep polls without a permanent cabinet. Censor uncompleted spells at the end."""
    last_vote = {}
    cabinets = defaultdict(list)
    delays, tenures = [], []
    coalitions = minorities = caretaker = changes = short = polls = 0
    for (country, day), terms in sorted(panel.items()):
        if day.year > until:
            continue
        polls += 1
        if cabinets[country] and day < cabinets[country][-1][0]:
            raise ValueError(f'Appointment after subsequent election in {country} on {day}')
        if country in last_vote:
            short += (day - last_vote[country]).days < SHORT_TERM
        last_vote[country] = day
        first = True
        for start, count, seats, total, temporary in sorted(terms):
            if start.year > until:
                continue
            if (start < day or temporary not in (0, 1) or not 0 <= seats <= total or total <= 0
                    or count < 0 or count == 0 and not temporary):
                raise ValueError(f'Invalid government in {country} on {start}')
            previous = cabinets[country]
            if previous:
                if start <= previous[-1][0]:
                    raise ValueError(f'Overlapping government in {country} on {start}')
                if not previous[-1][1]:
                    tenures.append((start - previous[-1][0]).days)
            previous.append((start, temporary))
            if temporary:
                caretaker += 1
                continue
            if first:
                delays.append((start - day).days)
                first = False
            else:
                changes += 1
            coalitions += count > 1
            minorities += 2 * seats <= total
    if not allow_empty and (not polls or not delays):
        raise ValueError('A comparison requires elections and governments')
    return dict(countries=len(last_vote), polls=polls, intervals=polls - len(last_vote), short=short,
                regular=len(delays) + changes, caretaker=caretaker, changes=changes, coalitions=coalitions,
                minorities=minorities, linked=len(delays), medianWait=median(delays) if delays else None,
                p90Wait=round(quantiles(delays, n=10, method='inclusive')[8], 1) if len(delays) > 1 else None,
                completed=len(tenures), medianDays=median(tenures) if tenures else None)


def by_country(panel, countries, until=LAST):
    """Distinguish isolated short terms from repeated dissolutions, including empty polls."""
    groups = defaultdict(dict)
    for (code, day), terms in panel.items():
        if day.year <= until:
            groups[code][code, day] = terms
    results = {}
    for code in sorted(countries):
        series = groups[code]
        result = summarize(series, until, allow_empty=True)
        dates = sorted(day for _, day in series)
        longest = run = 0
        for start, end in zip(dates, dates[1:]):
            run = run + 1 if (end - start).days < SHORT_TERM else 0
            longest = max(longest, run)
        results[code] = dict(polls=result['polls'], short=result['short'], longestRun=longest,
                             regular=result['regular'], caretaker=result['caretaker'], changes=result['changes'],
                             coalitions=result['coalitions'], minorities=result['minorities'])
    return results


def breakdown(panels, countries, until):
    for sample, panel in panels.items():
        rows = by_country(panel, countries, until)
        if sample == 'ParlGov':
            print('series country', *next(iter(rows.values())))
        for country, values in rows.items():
            print(sample, country, *values.values())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('paths', nargs='*', type=Path)
    parser.add_argument('--extract', type=Path, nargs=2, metavar=('ELECTIONS', 'CABINETS'))
    parser.add_argument('--reference', type=Path, default=REFERENCE)
    parser.add_argument('--until', type=int, default=LAST)
    parser.add_argument('--alternation', action='store_true',
                        help='Compare annual changes in the party leading a regular government')
    parser.add_argument('--alternation-reference', type=Path, default=ALTERNATION)
    parser.add_argument('--by-country', action='store_true',
                        help='Include elections, consecutive short terms and cabinets for every country and seed')
    args = parser.parse_args()
    if not FIRST <= args.until <= LAST:
        parser.error('Comparison year outside the observation period')
    if args.extract:
        extract(*args.extract, args.reference)
    reference = observed(args.reference)
    countries = {key[0] for key in reference}
    summary = summarize(reference, args.until)
    print('sample', *summary)
    print('ParlGov', *summary.values())
    samples = []
    switches = {} if args.alternation else None
    panels = simulated(args.paths, countries, args.until, alternation=switches)
    for seed, panel in panels.items():
        result = summarize(panel, args.until)
        samples.append(result)
        print(seed, *result.values())
    if samples:
        print('median', *(median(sorted(s[k] for s in samples)) if all(s[k] is not None for s in samples)
                          else None for k in summary))
    if args.alternation:
        if args.extract:
            extract_alternation(args.extract[1], countries, args.alternation_reference)
        benchmark = alternation_reference(args.alternation_reference, countries, args.until)
        print('alternation seed period paired possible observed simulated observedCountries simulatedCountries')
        for seed, changes in switches.items():
            for values in alternation_summary(benchmark, changes, args.until):
                print('alternation', seed, *values)
    if args.by_country:
        breakdown({'ParlGov': reference, **panels}, countries, args.until)


if __name__ == '__main__':
    main()
