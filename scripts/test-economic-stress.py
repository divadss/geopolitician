from datetime import date
from importlib import import_module
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

stress = import_module("economic-stress")


class EconomicStress(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        for case in stress.CASES:
            self.write(case)

    def write(self, case, *, change=None):
        with (self.folder / f"42-{case}.jsonl").open("w") as stream:
            for month in range(1, 25 if case in ("control", "world") else 13):
                row = dict.fromkeys(stress.LEVELS + stress.DIFFERENCES, 1)
                row.update(seed=42, countries=198, date=date(2000 + month // 12, 1 + month % 12, 1).isoformat(),
                           mode=case, output=100, inflation=.01)
                if month == 3 and case != "control":
                    row.update(output=95, imports=.9, exports=.9, inflation=.04, wars=2, banks=2, tariffs=2,
                               oil=2, blocked="AAA", portThroughput=0)
                if change and change[0] == month:
                    row.update(change[1])
                print(json.dumps(row), file=stream)

    def test_compare_like_periods_and_units(self):
        results = list(stress.compare(self.folder, 42))
        self.assertEqual(len(results), 84)
        prices = next(r for r in results if r[1:3] == ["prices", 3])
        self.assertEqual(prices[4], -5)
        self.assertEqual(prices[4 + len(stress.LEVELS) + stress.DIFFERENCES.index("inflation")], .03)
        self.assertEqual(results[-1][3], "2002-01-01")

    def test_reject_invalid_controls_and_shocks(self):
        for case, month, change, error in (
                ("oil", 1, {"seed": 1}, "invalid month"),
                ("bank", 2, {"output": 91}, "pre-shock divergence"),
                ("world", 24, {"imports": 2}, "failed settlement"),
                ("world", 24, {"reserves": -1}, "failed settlement"),
                ("port", 3, {"portThroughput": .1}, "ineffective blockade"),
                ("prices", 3, {"inflation": .01}, "no measured effect")):
            with self.subTest(case=case, change=change):
                self.write(case, change=(month, change))
                with self.assertRaisesRegex(ValueError, error):
                    list(stress.compare(self.folder, 42))
                self.write(case)


if __name__ == "__main__":
    unittest.main()
