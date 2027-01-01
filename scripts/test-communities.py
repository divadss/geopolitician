"""Audit the shipped World 2000 opening tables without network or GIS libraries."""

import csv
import json
import re
import unittest
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CATALOG = ROOT / 'data/catalogs'
RESEARCH = ROOT / 'data/research/communities'


def rows(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        return [r for r in csv.reader(stream, delimiter='\t') if r and not r[0].startswith('#')]


def shares(cell, national=False):
    items = [re.fullmatch(r'([^0-9]+)([0-9.]+)', item).groups() for item in cell.split()]
    values = {k: float(v) for k, v in items}
    if len(values) != len(items) or not all(0 < v <= 100 for v in values.values()):
        raise ValueError(cell)
    if national and sum(values.values()) < 100 - 1e-8:
        values['ostatní'] = 100 - sum(values.values())
    if abs(sum(values.values()) - 100) > 1e-7:
        raise ValueError(cell)
    return values


class RegionalProfiles(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        world = json.loads((ROOT / 'data/scenarios/00-world.json').read_bytes())
        cls.areas = {c['id']: c['regions'] for c in world['countries']}
        cls.countries = rows(CATALOG / 'communities-2000.tsv')
        cls.profiles = rows(CATALOG / 'communities-regions.tsv')
        cls.remote = {r for (r,) in rows(RESEARCH / 'remote.txt')}

    def test_exact_coverage(self):
        regions = [r['id'] for area in self.areas.values() for r in area]
        self.assertEqual(len(set(regions)), 3470)
        self.assertEqual(Counter(regions), Counter(r[0] for r in self.profiles))
        self.assertCountEqual(list(self.areas), [r[0] for r in self.countries])
        self.assertEqual(self.remote, {i for i, _, _, a, b in self.profiles if a == b == 'remote'})
        self.assertFalse(any(a == b == 'local' for _, _, _, a, b in self.profiles))
        for code, source, languages, nations in rows(RESEARCH / 'observations.tsv'):
            row = next(r for r in self.profiles if r[0] == code)
            for cell, evidence in zip([languages, nations], row[3:], strict=True):
                if cell != '-':
                    self.assertIn(source, evidence.split('+'), code)

    def test_population_weighted_totals_and_catalog_order(self):
        by_id = {i: (shares(l), shares(n)) for i, l, n, _, _ in self.profiles}
        for code, _, languages, nations in self.countries:
            people = {r['id']: max(1, r['population']) for r in self.areas[code]}
            for column, cell in enumerate((languages, nations)):
                target = shares(cell, national=True)
                for region in people:
                    self.assertEqual(list(target), list(by_id[region][column]), region)
                for name, value in target.items():
                    total = sum(pop * by_id[i][column][name] for i, pop in people.items())
                    self.assertAlmostEqual(
                        total / sum(people.values()), value, delta=1e-7, msg=f'{code} {name}'
                    )

    def test_labels_and_geographic_references(self):
        labels = json.loads((ROOT / 'web/src/observer/community-en.json').read_bytes())
        keys = set()
        for _, official, languages, nations in self.countries:
            keys.update(official.split())
            keys.update(shares(languages, True))
            keys.update(shares(nations, True))
        self.assertFalse({x.replace('_', ' ') for x in keys if x != 'ostatní'} - labels.keys())
        regions = {i: (shares(l), shares(n)) for i, l, n, _, _ in self.profiles}
        seen = set()
        for factor, names, ids in rows(RESEARCH / 'weights.tsv'):
            self.assertGreater(float(factor), 0)
            for i in ids.split():
                for name in names.split(','):
                    self.assertTrue(any(name in group for group in regions[i]), (i, name))
                    self.assertNotIn((i, name), seen)
                    seen.add((i, name))


if __name__ == '__main__':
    unittest.main()
