"""Execute complete, isolated World 2000 campaigns and compare daily audit trails."""
import argparse
import csv
import json
import subprocess
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
from pathlib import Path
from statistics import median
from math import isfinite

DAYS = dict(global_=730, world=730, pacific=730, ukraine=730, alliance=365, strait=365,
            border=365, islands=365, remote=365, micro=30)
DAYS['global'] = DAYS.pop('global_')
STANDARD = list(DAYS)
DAYS.update(korea=365, gulf=365, central=365, indochina=365, kurils=365)
ROOT = Path(__file__).resolve().parents[1]


def write(path, rows):
    with path.open('w', newline='', encoding='utf8') as out:
        writer = csv.DictWriter(out, list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def summarize(path, case, seed, drops):
    data = [json.loads(line) for line in path.read_text().splitlines()]
    if len(data) != DAYS[case]+1 or any((r['day'], r['Name'], r['seed']) != (i, case, seed)
                                       for i, r in enumerate(data)):
        raise ValueError(f'Incomplete run {path}')
    end = data[-1]
    if not end['times'] or any(not isfinite(ms) or ms < 0 for ms in end['times'].values()):
        raise ValueError(f'Invalid timings in {path}')
    for r in data:
        if date.fromisoformat(r['Date']) != date(2000, 1, 1) + timedelta(days=r['day']):
            raise ValueError(f'Calendar mismatch in {path} day {r["day"]}')
        if any(not 0 <= r.get(key, 0) <= r['fronts'] for key in ('divided', 'disrupted', 'congested')):
            r['flags'].append('theatre counts')
        if not (0 <= r['reserves'] <= r['present'] <= r['assigned'] <= r['personnel'] and
                0 <= r['idle'] <= r['open'] == sum(r['phases'].values()) and
                0 <= r['defenderDeaths'] <= r['killed']):
            r['flags'].append('aggregates')
    for prev, current in zip(data, data[1:]):
        if any(current[k] < prev[k] for k in ('killed', 'civil', 'defenderDeaths')):
            current['flags'].append('losses decreased or episode restarted')
    alerts = [(r['day'], flag) for r in data for flag in r['flags']]
    if alerts:
        print(path.name, alerts[:5], flush=True)
    # A drop is a prompt for investigation. Demobilisation after peace and
    # redeployment to the same theatre have different observable signatures.
    for i, r in enumerate(data):
        for drop in r['drops']:
            country, previous, now = drop.split('/')
            before = data[max(0, i-1)]
            window = data[i:i+15]
            reason = ('closure' if any(x['open'] < before['open'] for x in window) else
                      'front count fell' if r['fronts'] < before['fronts'] else
                      'hub lost' if r['blocks'].get('No accessible receiving hub', 0) >
                      before['blocks'].get('No accessible receiving hub', 0) else
                      'quiet' if not any(x['contact'] for x in window) else
                      'aggregate recovered' if max(x['assigned'] for x in window) >= before['assigned'] * .90 else
                      'review')
            disposition = r.get('transitions', {}).get(country, {})
            if reason == 'review' and disposition and set(disposition) <= {'Returning', 'At home'}:
                reason = 'return or cancellation'
            drops.append(dict(case=case, seed=seed, day=i, country=country, before=previous, after=now,
                              disposition=json.dumps(disposition),
                              assigned_before=before['assigned'], assigned_after=r['assigned'], context=reason,
                              national_delta_all=r['personnel'] - before['personnel'],
                              military_deaths_all=r['killed'] - before['killed'],
                              in_target_delta=r['present'] - before['present']))
    phases, blocks = Counter(), Counter()
    for r in data[1:]:
        phases.update(r['phases'])
        blocks.update(r['blocks'])
    refs = {'border': 'Kargil', 'islands': 'Falklandy'}
    ref = next((r for r in csv.DictReader((ROOT/'docs/calibration/war-scale-reference.csv').open())
                if r['case'] == refs.get(case)), None)
    span = (date.fromisoformat(ref['end'])-date.fromisoformat(ref['start'])).days+1 if ref else 0
    return dict(case=case, seed=seed, days=end['day'], open=end['open'], no_contact=end['idle'],
                last_close=1 + max((r['day'] for r in data if r['open']), default=-1) if not end['open'] else None,
                last_idle=max((r['day'] for r in data if r['idle']), default=0),
                peak_reserves=max(r['reserves'] for r in data),
                contact_days=sum(bool(r['contact']) for r in data), peak_fronts=max(r['fronts'] for r in data),
                front_days=sum(r['fronts'] for r in data), peak_members=max(r['participants'] for r in data),
                divided_front_days=sum(r.get('divided', 0) for r in data),
                blackout_front_days=sum(r.get('disrupted', 0) for r in data),
                congested_front_days=sum(r.get('congested', 0) for r in data),
                peak_assigned=max(r['assigned'] for r in data),
                peak_share=round(max(r['assigned']/max(1,r['personnel']) for r in data), 5),
                arrived=len({a for r in data for a in r['arrived']}), peak_present=max(r['present'] for r in data),
                occupied=len(end['occupied']), occupation_days=sum(len(r['occupied']) for r in data),
                stalled_days=sum(r['stalled'] for r in data), nuclear=sum(r['nuclear'] for r in data),
                nuclear_stopped=sum(r.get('nuclearStopped', 0) for r in data),
                nuclear_partial=sum(r.get('nuclearPartial', 0) for r in data),
                nuclear_breaches=sum(r.get('nuclearBreaches', 0) for r in data),
                ammunition_lost_tonnes=round(sum(r.get('ammunitionLost', 0) for r in data), 3),
                killed=end['killed'], defender=end['defenderDeaths'], civil=end['civil'],
                warnings=sum(len(r['drops']) for r in data), violations=sum(len(r['flags']) for r in data),
                peak_stalled=max(r['stalled'] for r in data), reference=refs.get(case), reference_days=span or None,
                historical_deaths=ref['military'] if ref else None, simulated_same_window=data[span]['killed'] if ref else None,
                phases=json.dumps(phases), blocks=json.dumps(blocks), time_ms=json.dumps(end['times']))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--baseline', type=Path)
    parser.add_argument('--seeds', type=int, nargs='+', default=[100, 2000])
    parser.add_argument('--cases', choices=list(DAYS), nargs='+', default=STANDARD)
    parser.add_argument('--workers', type=int, default=2)
    parser.add_argument('--read', action='store_true')
    parser.add_argument('--cli', type=Path, default=ROOT/'src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll')
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    jobs = [(case, seed) for case in args.cases for seed in args.seeds]
    if len(set(jobs)) != len(jobs):
        parser.error('Duplicate scenario and seed')

    alerts = {job: [] for job in jobs}

    def run(job):
        case, seed = job
        path = args.output/f'{case}-{seed}.jsonl'
        if not args.read:
            with path.open('x') as out:
                subprocess.run(['dotnet', args.cli.resolve(), 'war-series', 'data/scenarios/00-world.json',
                                case, str(seed)], cwd=ROOT, stdout=out, check=True)
        result = summarize(path, case, seed, alerts[job])
        print(case, seed, result['killed'], result['violations'], flush=True)
        return result

    with ThreadPoolExecutor(args.workers) as pool:
        results = list(pool.map(run, jobs))
    write(args.output/'results.csv', results)
    drops = [d for job in jobs for d in alerts[job]]
    if drops:
        write(args.output/'drops.csv', drops)
    comparison = []
    for case in args.cases:
        for metric in ('contact_days', 'front_days', 'peak_share', 'killed', 'civil', 'violations', 'peak_stalled',
                       'divided_front_days', 'blackout_front_days', 'congested_front_days',
                       'stalled_days', 'last_idle', 'open', 'arrived', 'peak_present', 'peak_reserves'):
            values = [r[metric] for r in results if r['case'] == case]
            comparison.append(dict(case=case, metric=metric, low=min(values), median=median(values), high=max(values)))
    write(args.output/'spread.csv', comparison)
    if args.baseline:
        previous = {(r['case'], int(r['seed'])): r for r in csv.DictReader(args.baseline.open())}
        diff = []
        for r in results:
            old = previous.get((r["case"], r["seed"]))
            if old is None:
                continue
            for metric in ('contact_days', 'front_days', 'killed', 'peak_assigned', 'violations', 'peak_stalled',
                           'stalled_days', 'last_idle', 'open', 'warnings', 'peak_present', 'arrived'):
                if metric not in old:
                    continue
                a, b = int(old[metric]), r[metric]
                review = b > a if metric in ('violations', 'peak_stalled', 'stalled_days', 'open') else abs(a-b) > max(1, .2*a)
                diff.append(dict(case=r['case'], seed=r['seed'], metric=metric, before=a, after=b, review=review))
            # Wall clock includes contention. Inspect outliers separately from model output.
            opening = json.loads(old.get('time_ms') or '{}')
            for phase, ms in json.loads(r['time_ms']).items():
                if phase in opening:
                    diff.append(dict(case=r['case'], seed=r['seed'], metric='ms/' + phase,
                                     before=round(opening[phase]), after=round(ms), review=ms > 1.5 * opening[phase]))
        if not diff:
            parser.error("No matching baseline cases and seeds")
        write(args.output/'comparison.csv', diff)
    if any(r['violations'] for r in results):
        raise SystemExit('Inventory or ledger check failed')


if __name__ == '__main__':
    main()
