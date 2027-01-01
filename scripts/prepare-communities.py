"""Generate opening distributions from independent demographic and geographic priors.

See docs/COMMUNITIES.md. Run from repository root with the output of community-atlas.py.
Only the resulting profiles and national controls are needed by the game.
"""

import argparse
import csv
import json
import math
import re
import unicodedata
from collections import Counter, defaultdict
from pathlib import Path

INPUT = Path('data/research/communities')
CAT = Path('data/catalogs')
OUT = CAT / 'communities-regions.tsv'
OTHER = 'ostatní'


def read(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        for row in csv.reader(stream, delimiter='\t'):
            if row and not row[0].startswith('#'):
                yield row


def parse(value, residual=False):
    result = {}
    if value != '-':
        for item in value.split():
            key, number = re.fullmatch(r'([^0-9]+)([.0-9]+)', item).groups()
            if key in result:
                raise ValueError(f'duplicate {key}')
            result[key] = float(number) / 100
    if sum(result.values()) > 1.00001 or any(not 0 < v <= 1 for v in result.values()):
        raise ValueError(value)
    if residual and sum(result.values()) < 1 - 1e-10:
        result[OTHER] = 1 - sum(result.values())
    return result


def normalized(name):
    return ''.join(k for k in unicodedata.normalize('NFD', name.lower()) if k.isalnum())


def distances(a, b):
    y1, y2 = math.radians(a['latitude']), math.radians(b['latitude'])
    dx = math.radians(a['longitude'] - b['longitude'])
    z = math.sin((y1 - y2) / 2) ** 2 + math.cos(y1) * math.cos(y2) * math.sin(dx / 2) ** 2
    return 12742 * math.asin(math.sqrt(min(1, z)))


def fit(rows, totals, populations, known):
    """Adjust both margins, retaining relative geographic odds."""
    pop = sum(populations)
    # Anchor partial observations when feasible. For a full census column,
    # preserve regional odds and let the national controls absorb discrepancies
    # in year, population base or definition. Never create a negative remainder.
    pinned = {
        k
        for k in totals
        if sum(p for p, r in zip(populations, known) if k in r) < 0.85 * pop
        and sum(p * r.get(k, 0) for p, r in zip(populations, known)) < 0.995 * pop * totals[k]
    }
    free = [[key for key in totals if key not in pinned or key not in r] for r in known]
    capacities = [1 - sum(v for k, v in r.items() if k in pinned) for r in known]
    targets = {
        k: v - sum(p * r.get(k, 0) for p, r in zip(populations, known)) / pop if k in pinned else v
        for k, v in totals.items()
    }
    # Fit the fully observed columns against a single residual first. Otherwise
    # a strong geographic prior for one unobserved group can push a measured
    # language out of its district when rebalancing the national margins.
    complete = [k for k in totals if all(k in r for r in known)]
    if complete and len(complete) + 1 < len(totals):
        remaining = {k: v for k, v in targets.items() if k not in complete}
        combined = [{k: row[k] for k in complete} for row in rows]
        for row, capacity in zip(combined, capacities):
            row[None] = capacity - sum(row.values())
        controls = {k: targets[k] for k in complete}
        controls[None] = sum(remaining.values())
        balance(combined, controls, [list(controls)] * len(rows), capacities, populations)
        for row, parts in zip(rows, combined):
            for k in complete:
                row[k] = parts[k]
        free = [[k for k in keys if k in remaining] for keys in free]
        capacities = [row[None] for row in combined]
        targets = remaining
    balance(rows, targets, free, capacities, populations)


def balance(rows, targets, free, capacities, populations):
    pop = sum(populations)
    for _ in range(1000):
        now = dict.fromkeys(targets, 0)
        for row, keys, capacity, p in zip(rows, free, capacities, populations):
            scale = capacity / sum(row[k] for k in keys)
            for k in keys:
                row[k] *= scale
                now[k] += row[k] * p / pop
        if max(abs(now[k] - v) for k, v in targets.items()) < 1e-11:
            return
        for row, keys in zip(rows, free):
            for k in keys:
                row[k] *= targets[k] / now[k]
    raise ValueError(f'No convergence for {targets}')


def inputs(path, world, countries):
    seeds = {c: (parse(l, True), parse(n, True)) for c, _, l, n in read(CAT / 'communities-2000.tsv')}
    if set(seeds) != set(countries):
        raise ValueError('World 2000 opening areas do not match national controls')
    owners = {r['id']: c for c, regions in countries.items() for r in regions}
    atlas = defaultdict(lambda: defaultdict(dict))
    for code, tag, label, value in read(path):
        if code not in owners or tag not in 'LEG' or not 0 < float(value) <= 1:
            raise ValueError(code)
        atlas[code][tag][normalized(label)] = float(value)
    aliases = {}
    for key, names in read(INPUT / 'atlas-groups.tsv'):
        if key in aliases:
            raise ValueError(key)
        aliases[key] = {normalized(x) for x in names.split('|')}
    if set(aliases) != {k for pair in seeds.values() for group in pair for k in group if k != OTHER}:
        raise ValueError('Missing or obsolete atlas crosswalk entries')
    weights, observations = {}, {}
    for factor, names, ids in read(INPUT / 'weights.tsv'):
        for code in ids.split():
            for key in names.split(','):
                if (
                    (code, key) in weights
                    or not any(key in group for group in seeds[owners[code]])
                    or not float(factor) > 0
                ):
                    raise ValueError(f'Invalid local weight {code} {key}')
                weights[code, key] = float(factor)
    for code, src, local_lang, local_group in read(INPUT / 'observations.tsv'):
        if code in observations:
            raise ValueError(code)
        observations[code] = (src, parse(local_lang), parse(local_group))
        for found, group in zip(observations[code][1:], seeds[owners[code]]):
            if found.keys() - group.keys():
                raise ValueError(f'{code} unknown group {found.keys() - group.keys()}')
    ports = set(json.loads((CAT / 'port-regions-2000.json').read_bytes()).values())
    airports = set(json.loads((CAT / 'airport-regions-2000.json').read_bytes()).values())
    capitals = set(world['capitalRegions'])

    # Access to settlement centres is a weak prior for unlocated and migrant groups.
    # No random perturbations or region identifiers enter the coefficients.
    def accessibility(r):
        code = r['id']
        density = r['population'] / max(1, r['areaKm2'])
        city = math.log1p(r['population'] / 10000)
        return (
            0.36 * math.log1p(density)
            + 0.16 * city
            + 0.55 * (code in capitals)
            + 0.32 * (code in airports)
            + 0.20 * (code in ports)
        )

    access = {r['id']: accessibility(r) for rows in countries.values() for r in rows}
    homes = defaultdict(list)
    for c, groups in seeds.items():
        for group in groups:
            for key, share in group.items():
                if share >= 0.5 and key != OTHER:
                    homes[key].extend((c, r) for r in countries[c] if r['population'] >= 10000)
    remote = {code for (code,) in read(INPUT / 'remote.txt')}
    if not remote <= owners.keys() or remote.intersection(observations):
        raise ValueError('Unknown or conflicting remote region')
    return seeds, atlas, aliases, weights, observations, access, homes, remote


def distribute(c, kind, regions, data):
    seeds, atlas, aliases, weights, observations, access, homes, remote = data
    control = seeds[c][kind]
    ids = [r['id'] for r in regions]
    pop = [max(1, r['population']) for r in regions]
    relative = sum(access[i] * p for i, p in zip(ids, pop)) / sum(pop)
    provenance = [set() for _ in ids]
    rows = [dict(control) for _ in ids]
    for key, national in control.items():
        # Keep manually calibrated settlement weights intact across the whole
        # opening area, including the comparison regions outside the enclave.
        local = any((i, key) in weights for i in ids)
        scores = []
        for j, i in enumerate(ids):
            score = 0
            for tag in ('L',) if kind == 0 else ('E', 'G'):
                match = min(1, sum(atlas[i][tag].get(k, 0) for k in sorted(aliases.get(key, ()))))
                if match:
                    provenance[j].add(tag)
                score = max(score, match * (0.75 if tag == 'G' else 1))
            scores.append(score)
        located = max(scores) >= 0.16 and max(scores) - min(scores) >= 0.15
        origins = (
            [r for iso, r in homes[key] if iso != c]
            if national < 0.25 and not local and not located
            else []
        )
        for j, (i, r) in enumerate(zip(ids, regions)):
            exposure = max(-2, min(2, access[i] - relative))
            if local:
                scale = weights.get((i, key), 1)
                if (i, key) in weights:
                    provenance[j].add('W')
            elif located:
                # A language map describes a footprint. Leave space for
                # mobility, multilingual areas and imperfect historical borders.
                spread = 0.12 if kind == 0 else 0.19
                scale = (spread + (1 - spread) * scores[j]) * math.exp(0.08 * exposure * (1 - national))
            else:
                scale = math.exp(0.32 * exposure * (1 - national))
                if origins:
                    nearest = min(distances(r, o) for o in origins)
                    scale *= 1 + 2.5 * math.exp(-nearest / 180)
                    if nearest < 500:
                        provenance[j].add('B')
            rows[j][key] *= scale
    known = [{} for _ in ids]
    for j, i in enumerate(ids):
        if i not in observations:
            continue
        source, *pair = observations[i]
        given = pair[kind]
        if not given:
            continue
        row = rows[j]
        rest = sum(v for k, v in row.items() if k not in given)
        if rest:
            correction = max(0.00001, 1 - sum(given.values())) / rest
            for key in row.keys() - given.keys():
                row[key] *= correction
        known[j] = given
        row.update(given)
        provenance[j].add(source)
    # Do not infer settlement preferences from the density of isolated
    # research stations or game placeholders for uninhabited territories.
    active = [j for j, i in enumerate(ids) if i not in remote]
    if not active:
        raise ValueError(c)
    fit([rows[j] for j in active], control, [pop[j] for j in active], [known[j] for j in active])
    for j, i in enumerate(ids):
        if i in remote:
            rows[j] = control.copy()
            provenance[j] = {'remote'}
    return rows, ['+'.join(sorted(s)) or ('single' if len(ids) == 1 else 'local') for s in provenance]


def print_row(row):
    return ' '.join(k + ('%.9f' % (v * 100)).rstrip('0').rstrip('.') for k, v in row.items())


def make(path):
    world = json.loads(Path('data/scenarios/00-world.json').read_bytes())
    countries = {c['id']: c['regions'] for c in world['countries']}
    data = inputs(path, world, countries)
    lines = ['# district\tmother tongues (%)\taffiliations (%)\tlanguage evidence\taffiliation evidence']
    counts = [Counter(), Counter()]
    for c, regions in sorted(countries.items()):
        lang, ls = distribute(c, 0, regions, data)
        group, gs = distribute(c, 1, regions, data)
        for i, r in enumerate(regions):
            lines.append('\t'.join([r['id'], print_row(lang[i]), print_row(group[i]), ls[i], gs[i]]))
            counts[0].update(ls[i].split('+'))
            counts[1].update(gs[i].split('+'))
    print(len(lines) - 1, 'profiles', *counts)
    return '\n'.join(lines) + '\n'


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('atlas', type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    content = make(args.atlas)
    if args.check:
        if OUT.read_text(encoding='utf-8') != content:
            raise SystemExit('Refresh communities-regions.tsv')
    else:
        OUT.write_text(content, encoding='utf-8', newline='\n')
