"""Offline checks for the paired ground loss diagnostic."""
import csv
from importlib import import_module
from pathlib import Path
import tempfile
import unittest

calibration = import_module("ground-calibration")


def sample(days, people, killed):
    return dict(a="A", b="B", seed=1, days=30, opposedDays=days,
                opposedPersonDays=people, groundDeaths=killed, ServiceDeaths=killed + 5)


class GroundCalibration(unittest.TestCase):
    def test_prisoners_and_indirect_deaths_are_separate(self):
        row = dict(groundDeaths=0, ServiceDeaths=1, CivilDeaths=0, IndirectDeaths=8, captured=0,
                   personDays=0, Strategy={"Members": [{"Killed": 1, "MarchDeaths": 1}]})
        calibration.validate(row)
        with self.assertRaisesRegex(ValueError, "prisoner reports"):
            calibration.validate(dict(row, captured=1))
        with self.assertRaisesRegex(ValueError, "Off-front"):
            calibration.validate(dict(row, Strategy={"Members": [{"Killed": 1, "OccupationDeaths": 2}]}))
        with self.assertRaisesRegex(ValueError, "excess mortality"):
            calibration.validate(dict(row, IndirectDeaths=-1))

    def test_monthly_strength_uses_the_reference_window_only(self):
        day = {k: 0 for k in calibration.deployment.COUNTS}
        day.update(country="USA", ActivePersonnel=1000, Assigned=80, Waiting=10, Front=50, Rear=20,
                   beach=0, theatre=70, ground=50, Scale="Expedition", Constraint=None, Interruption=None)
        case = dict(a="USA", b="IRQ", days=45, seed=2, deployment=[
            dict(day, Date="2000-01-30"), dict(day, Date="2000-02-01")])
        refs = {("USA", "IRQ", 45, "USA"): dict(low=340000, high=None)}
        first, second = calibration.deployment.by_month(case, refs)
        self.assertEqual(7, first["deployedPct"])
        self.assertEqual(70, first["observed"])
        self.assertIsNone(second["historicalMetric"])
        case["deployment"][0]["MovementUsed"] = 1
        with self.assertRaisesRegex(ValueError, "Movement capacity exceeded"):
            list(calibration.deployment.by_month(case, refs))
        case["deployment"][0]["MovementUsed"] = 0
        case["deployment"][0]["Travelling"] = 100
        with self.assertRaisesRegex(ValueError, "Inconsistent roster"):
            list(calibration.deployment.by_month(case, refs))

    def test_isolates_each_factor(self):
        old = sample(10, 1000, 10)
        self.assertEqual(calibration.explain(old, sample(20, 2000, 20)), [10, 0, 0])
        self.assertEqual(calibration.explain(old, sample(10, 2000, 20)), [0, 10, 0])
        self.assertEqual(calibration.explain(old, sample(10, 1000, 5)), [0, 0, -5])

    def test_symmetric_attribution_and_missing_contact(self):
        old, new = sample(10, 1000, 10), sample(20, 4000, 80)
        effects = calibration.explain(old, new)
        self.assertEqual(effects, [23.33] * 3)
        self.assertEqual(calibration.explain(new, old), [-x for x in effects])
        self.assertEqual(calibration.explain(old, sample(0, 0, 0)), [None] * 3)

    def test_strength_distinguishes_zero_absence_and_missing_measurements(self):
        reports = {(a, b, days): {} for a, b, seed, days in calibration.cases(True)}
        reports["ARG", "GBR", 83] = {"firstBeach": {}, "peakTheatre": {"GBR": 12}, "peakGround": {"ARG": 12000}}
        reports["USA", "IRQ", 45] = {"peakTheatre": {"USA": 0}}
        reports["RUS", "UKR", 1096] = {"peakTheatre": {"RUS": 160000}}
        with tempfile.TemporaryDirectory() as root:
            out = Path(root)
            calibration.compare_strength(reports, out)
            with (out / "strength.csv").open(encoding="utf-8") as file:
                rows = {(r["a"], r["country"]): r for r in csv.DictReader(file)}
            self.assertEqual(rows["ARG", "GBR"]["observed"], "0")
            self.assertEqual(rows["ARG", "ARG"]["comparison"], "at or above lower bound")
            self.assertEqual(rows["USA", "USA"]["comparison"], "below")
            self.assertEqual(rows["USA", "GBR"]["comparison"], "not a participant")
            self.assertEqual(rows["IRQ", "GBR"]["comparison"], "not recorded")
            self.assertEqual(rows["RUS", "RUS"]["comparison"], "within")

    def test_invalid_landing_and_pause_totals(self):
        report = dict(groundDeaths=0, ServiceDeaths=0, personDays=0, peakTheatre={"A": 10},
                      peakGround={"A": 5}, peakBeach={"A": 5}, firstBeach={"A": 6},
                      interruptions={"Ceasefire": 2}, expiredWithoutMandate=1)
        with self.assertRaisesRegex(ValueError, "Landed strength"):
            calibration.validate(report)
        report["firstBeach"]["A"] = 4
        calibration.validate(report)
        with self.assertRaisesRegex(ValueError, "pause classification"):
            calibration.validate(dict(report, expiredWithoutMandate=3))

    def test_pairs_by_horizon_and_rejects_mismatches(self):
        old = sample(10, 1000, 10)
        short = dict(sample(1, 200, 3), days=5)
        with tempfile.TemporaryDirectory() as root:
            out = Path(root)
            baseline = out / "before.csv"
            with baseline.open("w", newline="", encoding="utf-8") as file:
                writer = csv.DictWriter(file, fieldnames=old)
                writer.writeheader()
                writer.writerows([short, old])
            calibration.compare_exposure([old, short], baseline, out)
            with (out / "effects.csv").open(encoding="utf-8") as file:
                rows = list(csv.DictReader(file))
            self.assertEqual([r["oldGround"] for r in rows], ["10", "3"])
            with self.assertRaisesRegex(ValueError, "Missing baseline"):
                calibration.compare_exposure([dict(old, seed=2)], baseline, out)
            with baseline.open("a", newline="", encoding="utf-8") as file:
                csv.DictWriter(file, fieldnames=old).writerow(short)
            with self.assertRaisesRegex(ValueError, "Duplicate baseline"):
                calibration.compare_exposure([old], baseline, out)


class HistoricalCampaigns(unittest.TestCase):
    driver = import_module("historical-campaigns")

    def test_controls_cannot_be_scored_during_fit(self):
        cases = self.driver.read("campaign-input.csv")
        self.driver.validate_inputs(cases)
        self.assertEqual(3, sum(c["holdout"] == "1" for c in cases))
        with self.assertRaisesRegex(ValueError, "Withheld"):
            self.driver.score([{"holdout": "1"}])

    def test_army_cannot_be_on_both_sides(self):
        cases = self.driver.read("campaign-input.csv")
        cases[0]["participants"] = cases[0]["participants"].replace("PAK/", "IND/")
        with self.assertRaisesRegex(ValueError, "duplicate participant"):
            self.driver.validate_inputs(cases)

    def test_partial_or_unsourced_observation_is_rejected(self):
        cases = self.driver.read("campaign-input.csv")
        observed = next(row for row in cases if row["observationA"])
        for field, invalid in [("counterB", ""), ("counterA", "1.1"), ("airSource", "")]:
            original = observed[field]
            observed[field] = invalid
            with self.assertRaisesRegex(ValueError, "countermeasure"):
                self.driver.validate_inputs(cases)
            observed[field] = original

    def test_air_preparation_is_separate_from_ground_contact(self):
        for file in ("historical-distribution.csv", "historical-replication.csv", "historical-verification.csv"):
            rows = self.driver.read(file)
            for case in self.driver.read("campaign-input.csv"):
                medians = {r["metric"]: float(r["median"]) for r in rows if r["case"] == case["case"]}
                if case["objective"] == "liberation":
                    self.assertGreater(medians["airDays"], 0)
                    self.assertGreater(medians["airDeaths"], 0)
                    self.assertLess(medians["airDeaths"], medians["military"])
                else:
                    self.assertEqual(0, medians["airDays"])
                    self.assertEqual(0, medians["airDeaths"])

    def test_distributions_keep_missing_references_distinct_from_zero(self):
        rows = self.driver.read("historical-distribution.csv")
        self.assertEqual(9, len({r["case"] for r in rows}))
        for r in rows:
            self.assertEqual("30", r["seeds"])
            self.assertLessEqual(float(r["p10"]), float(r["median"]))
            self.assertLessEqual(float(r["median"]), float(r["p90"]))
            if not r["low"]:
                self.assertEqual("", r["errorPct"])
                self.assertEqual("", r["passes"])


if __name__ == "__main__":
    unittest.main()
