"""Accounting and historical-comparison invariants for the daily-world series."""
from importlib import import_module
import unittest

audit = import_module("campaign-trials")


def sample():
    return [dict(Name=name, EventSeed=seed, Year=2000, days=71, countries=198, military=seed * 10,
                 civilian=3, ships=0, aircraft=0, ammunition=0, contact=seed, deployed=20, peak=seed * 10,
                 fronts=seed, personDays=seed * 10, peace=None, seaDays=0, breaches=0)
            for name in audit.SCENARIOS for seed in range(2)]


class TrialsTests(unittest.TestCase):
    def test_quiet_runs_and_different_horizons(self):
        rows = list(audit.summarize(sample(), range(2)))
        self.assertEqual(len(rows), 10)
        self.assertEqual(rows[0]["military"], 5)
        self.assertEqual(rows[0]["reference"], 1172)
        self.assertIsNone(rows[1]["reference"])
        self.assertEqual(rows[1]["no_contact"], 1)

    def test_duplicate_or_missing_seeds(self):
        rows = sample()
        for bad in (rows[:-1], rows + [rows[-1]]):
            with self.assertRaises(ValueError):
                list(audit.summarize(bad, range(2)))

    def test_reserves_must_train_and_arrive(self):
        row = sample()[0] | dict(mobilizedPeak=1000, assignedPeak=600, reserveDeployedPeak=400,
                                 reserveArrivedPeak=120, firstArrival=63, reserveBreaches=0)
        audit.validate(row)
        for bad in (dict(assignedPeak=1200), dict(reserveArrivedPeak=401), dict(firstArrival=None),
                    dict(firstArrival=75), dict(reserveBreaches=1), dict(reserveDeployedPeak=620)):
            with self.assertRaises(ValueError):
                audit.validate(row | bad)

    def test_arrival_median_excludes_non_arrivals(self):
        rows = [r | dict(mobilizedPeak=800, assignedPeak=600, reserveDeployedPeak=400,
                         reserveArrivedPeak=r["EventSeed"] * 100, firstArrival=63 if r["EventSeed"] else None,
                         reserveBreaches=0) for r in sample()]
        first = next(audit.summarize(rows, range(2)))
        self.assertEqual(first["arrival_runs"], 1)
        self.assertEqual(first["first_arrival"], 63)
        self.assertEqual(first["reserveArrivedPeak"], 50)
        rows[0] = sample()[0]
        with self.assertRaises(ValueError):
            list(audit.summarize(rows, range(2)))

    def test_full_scope_and_balance(self):
        audit.validate(sample()[1] | dict(countries=199))
        for bad in (dict(countries=0), dict(breaches=1), dict(deployed=5), dict(peak=0), dict(ammunition=-1)):
            with self.assertRaises(ValueError):
                audit.validate(sample()[1] | bad)


if __name__ == "__main__":
    unittest.main()
