"""Regression tests for the conditional calibration and annual scenario validation."""
import runpy
import unittest
from pathlib import Path

module = runpy.run_path(str(Path(__file__).with_name("world-territories.py")))
compare, outcomes = module["compare"], module["outcomes"]


class TerritoryCalibration(unittest.TestCase):
    def setUp(self):
        self.rows = {}
        for code, (low, high) in module["TARGETS"].items():
            hits = int(50 * (low + high))
            self.rows[code] = dict(id=code, successes=hits, rate=hits / 10000,
                                   years=None if code == "SML" else {"2025": hits})
        self.probe = dict(start=2000, end=2025, trials=10000, results=list(self.rows.values()))

    def test_strict_federation_ceiling(self):
        self.assertTrue(all(r["passed"] for r in compare(self.probe, [])))
        self.rows["CSK"].update(successes=10, rate=.001, years={"2020": 10})
        self.assertEqual(["CSK"], [r["id"] for r in compare(self.probe, []) if not r["passed"]])

    def test_reject_early_ratification(self):
        row = self.rows["BOU"]
        row["years"] = {"2019": row["successes"]}
        with self.assertRaises(ValueError):
            list(compare(self.probe, []))

    def test_reject_incomplete_counts(self):
        self.rows["SDS"]["years"] = {}
        with self.assertRaises(ValueError):
            list(compare(self.probe, []))

    def test_count_first_effective_year_and_distinguish_declaration(self):
        samples = []
        for y in range(2000, 2030):
            society = dict(federations=[], independent=[], constitutionalProcesses=[
                dict(id="KOS", stage="Declared" if y >= 2008 else "Negotiations"),
                dict(id="BOU", stage="Consultation" if y >= 2019 else "Monitoring")])
            samples.append(dict(date=f"{y+1}-01-01", society=society))
        report = dict(id="world-2000", opening="2000-01-01", failures=0, passed=True, regions=3470, samples=samples)
        self.assertEqual({"KOS": 2008}, outcomes(report))
        samples[-6]["society"]["constitutionalProcesses"][1]["stage"] = "Independent"
        with self.assertRaises(ValueError):
            outcomes(report)


if __name__ == "__main__":
    unittest.main()
