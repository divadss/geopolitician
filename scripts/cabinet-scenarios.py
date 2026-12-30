"""Run or check the five full-world experiments for player governments."""
import argparse
import json
import subprocess
from concurrent.futures import ThreadPoolExecutor
from datetime import date
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CLI = ROOT / 'src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll'
STANDARD = dict(away=3, stress=2, regimes=5, summit=3, active=5, auto=5, control=5)
YEARS = dict(STANDARD, social=3)


def verify(mode, seed, data):
    start = date.fromisoformat(data['start'])
    end = date.fromisoformat(data['end'])
    outcomes = data['outcomes']
    checks = {
        'case': data['mode'] == mode and data['seed'] == seed,
        'duration': end == start.replace(year=start.year + YEARS[mode]) and data['days'] == (end - start).days,
        'world': data['countries'] == 198 and len(data['roster']) == len(set(data['roster'])) == 20,
        'seats': data['active'] + data['interruptions'] == (0 if mode == 'control' else 20),
        'orders': data['completed'] <= data['executions'] and data['duplicate'] == 0,
        'cases': data['issues'] == sum(outcomes.values()) and data['open'] == outcomes.get('open', 0),
        'no follow-up input': mode not in ('away', 'auto', 'regimes', 'stress') or data['commands'] == 40,
        'mandates': mode != 'social' or data['commands'] == 100,
        'control': mode != 'control' or data['commands'] == data['executions'] == data['issues'] == 0,
        'conflict': mode != 'stress' or 0 < data['warDays'] <= data['days'],
        'negotiations': mode != 'summit' or data['negotiating'] == 20 and data['meetings'].get('fulfilled', 0) > 0,
        'payments': mode != 'summit' or 0 < data['paidInFull'] <= data['paid'] and
                    data['paidInFull'] <= data['meetings'].get('fulfilled', 0),
        'groups': mode != 'regimes' or data['groups'][0]['competition'] < data['groups'][1]['competition'],
    }
    failed = [key for key, ok in checks.items() if not ok]
    if failed:
        raise ValueError(f'{mode} {seed} failed {", ".join(failed)}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--seeds', type=int, nargs='+', default=[42, 2026])
    parser.add_argument('--jobs', type=int, default=1)
    parser.add_argument('--out', type=Path, default=ROOT / '.local/cabinet-scenarios')
    parser.add_argument('--read', action='store_true', help='check existing reports without running the engine')
    parser.add_argument('--social-pair', action='store_true', help='compare away and social with the same initial cabinets')
    args = parser.parse_args()
    minimum = 1 if args.social_pair else 2
    if args.jobs < 1 or len(args.seeds) != len(set(args.seeds)) or len(args.seeds) < minimum:
        parser.error(f'Expected at least {minimum} distinct seed(s) and a positive job count')
    if not args.read:
        args.out.mkdir(parents=True, exist_ok=True)

    def run(case):
        mode, seed = case
        path = args.out / f'{mode}-{seed}.json'
        if args.read:
            result = json.loads(path.read_text(encoding='utf-8'))
        else:
            command = ['dotnet', CLI, 'cabinet-scenarios', 'data/scenarios/00-world.json', mode, str(seed)]
            result = json.loads(subprocess.check_output(command, cwd=ROOT))
        verify(mode, seed, result)
        if not args.read:
            path.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
        return result

    modes = ('away', 'social') if args.social_pair else STANDARD
    cases = [(mode, seed) for seed in args.seeds for mode in modes]
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        reports = dict(zip(cases, pool.map(run, cases), strict=True))
    for seed in args.seeds:
        peers = [reports[m, seed] for m in (modes if args.social_pair else ('active', 'auto', 'control'))]
        if any((d['roster'], d['start']) != (peers[0]['roster'], peers[0]['start']) for d in peers):
            raise ValueError(f'Unpaired groups for seed {seed}')
    if args.social_pair:
        print('mode seed days disputes settled union_months strikes general_months movement_months agreements project_results')
        for (mode, seed), d in reports.items():
            totals = d['society']
            disputes = d['byTopic'].get('strike', {})
            if not 0 <= totals['generalStrikeMonths'] <= totals['countryMonthsWithUnions'] <= 36 * d['countries']:
                raise ValueError(f'Invalid strike coverage in {mode} {seed}')
            print(mode, seed, d['days'], sum(disputes.values()), disputes.get('concede', 0),
                  totals['countryMonthsWithUnions'], totals['strikes'], totals['generalStrikeMonths'],
                  totals['movementMonths'], totals['agreements'], totals['projectResults'])
        return
    print('mode seed days seats filed confirmed delegated expired open shortages paid paid_in_full tick_ms p95_ms')
    for (mode, seed), d in reports.items():
        print(mode, seed, d['days'], d['active'], d['executions'], d['completed'], d.get('delegated', 0),
              d['outcomes'].get('expired', 0), d['open'], d['shortages'], d['paid'], d['paidInFull'],
              round(d['ms']), round(d['p95']))


if __name__ == '__main__':
    main()
