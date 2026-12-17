"""Offline checks for conversions, missing data and both regression guards."""
import runpy
import tempfile
import unittest
from pathlib import Path

audit = runpy.run_path(str(Path(__file__).with_name("world-validation.py")))


class WorldValidation(unittest.TestCase):
    def test_accounting_units(self):
        quote = audit["quote"]
        for code in ("ZWD", "MZM", "ZMK"):
            self.assertEqual(1250, quote(code, 2004, 1.25))
        self.assertAlmostEqual(1_500_000, quote("TRL", 2005, 1.5))
        self.assertEqual(360, quote("GRD", 2000, 360))
        self.assertAlmostEqual(340.75, quote("GRD", 2001, 1))
        self.assertAlmostEqual(8.75, quote("SVC", 2001, 1))
        self.assertIsNone(quote("ZWD", 2006, 1))
        self.assertIsNone(quote("VEB", 2018, 1))
        self.assertIsNone(quote("SIM-TLS", 2000, 1))
        self.assertIsNone(quote("USD", 2004, None))

    def test_reference_coverage(self):
        refs = audit["reference"]()
        self.assertEqual(200 * 26, len(refs))
        for code in ("KOS", "SDS", "PSX"):
            self.assertGreater(refs[code, 2000]["population"], 0)
        self.assertIsNone(refs["KOS", 2000]["quote"])

    def test_panel_units(self):
        sample = dict(currency="USD", openingStatisticalPopulation=100, statisticalPopulation=110,
                      realRatio=1.2, employment=.93, annualInflation=None, annualQuote=1,
                      annualImportsUsd=125, annualExportsUsd=70, annualGenerationTwh=1)
        reference = dict(real=110, imports=100, inflation=3, unemployment=5, population=105)
        result = {k: gap for k, _, _, gap in audit["compare"](
            sample, None, {"realRatio": 1}, reference, {"real": 100}, 2001)}
        self.assertAlmostEqual(10, result["growth"])
        self.assertAlmostEqual(2, result["unemployment"])
        self.assertAlmostEqual(25, result["imports"])
        self.assertAlmostEqual(0, result["population"])
        self.assertIsNone(result["inflation"])
        self.assertIsNone(result["exports"])

    def test_vitals_are_annual_and_account_for_conflicts_once(self):
        current = dict(date="2002-01-01", population=103, totalBirths=40,
                       totalOrdinaryDeaths=26, totalConflictDeaths=4)
        prior = dict(population=100, totalBirths=20, totalOrdinaryDeaths=12, totalConflictDeaths=1)
        self.assertEqual((20, 14, 3, 3), audit["annual_vitals"](current, prior))
        with self.assertRaisesRegex(ValueError, "population balance"):
            audit["annual_vitals"]({**current, "population": 106}, prior)

    def test_single_country_regression(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "baseline.csv"
            path.write_text("id,metric,absolute_error_2004\nZMB,population,1.2\n")
            audit["check_countries"](path, {("ZMB", "population"): 1.5})
            for errors in ({}, {("ZMB", "population"): 20}):
                with self.assertRaisesRegex(ValueError, "ZMB population"):
                    audit["check_countries"](path, errors)


if __name__ == "__main__":
    unittest.main()
