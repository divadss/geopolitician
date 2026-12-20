"""Small offline regression cases for the century audit."""
import copy
import json
from pathlib import Path
import tempfile
import unittest

from horizon import audit, compare, read


def closing(year):
    return dict(year=year, seed=7, population=1000, countries=[
        dict(id='X', population=1000, births=20, deaths=14, migration=-6,
             months=12, real=50, savings=1, debt=.4, privateDebt=.2, cash=0,
             fund=0, industry=1.1, services=1.2, research=.01, milestones=3)],
        events=1, wars=1, renewals=0, coups=0, splits=[], unions=[], timing=dict(monthMs=123))


class Horizon(unittest.TestCase):
    def test_compare_excludes_timing_but_checks_nested_values_and_coverage(self):
        one = [closing(2026)]
        two = copy.deepcopy(one)
        two[0]['timing']['monthMs'] = 1
        compare(one, two)
        with self.assertRaises(ValueError):
            compare(one, two + [closing(2027)])
        two[0]['countries'][0]['services'] += .01
        with self.assertRaisesRegex(ValueError, '2026 field countries'):
            compare(one, two)

    def test_shocks_and_stalled_knowledge_are_diagnostics(self):
        start, end = closing(2026), closing(2027)
        end['countries'][0].update(population=1200, savings=5, debt=3, months=6)
        end.update(population=1200, wars=0, renewals=1, splits=['Y'])
        years, panel = audit('test', [start, end])
        self.assertEqual(panel[1]['populationResidual'], 200)
        self.assertEqual(set(panel[1]['flags'].split('|')),
                         {'partial-year', 'population-shock', 'population-scope',
                          'high-debt', 'high-savings', 'technology-stalled'})
        self.assertEqual(years[-1]['warsTotal'], 1)
        self.assertEqual(years[-1]['newStates'], 'Y')
        self.assertAlmostEqual(years[-1]['renewalsPer100CountryYears'], 100 / 1.5)

    def test_invalid_or_incomplete_series_are_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'run.jsonl'
            for fault in ('gap', 'duplicate', 'population', 'nonfinite'):
                with self.subTest(fault=fault):
                    end = closing(2027)
                    if fault == 'gap':
                        end['year'] += 1
                    if fault == 'duplicate':
                        end['countries'] *= 2
                        end['population'] *= 2
                    if fault == 'population':
                        end['population'] = 0
                    if fault == 'nonfinite':
                        end['countries'][0]['cash'] = float('inf')
                    path.write_text(json.dumps(closing(2026)) + '\n' + json.dumps(end), encoding='utf-8')
                    with self.assertRaises(ValueError):
                        read(path)


if __name__ == '__main__':
    unittest.main()
