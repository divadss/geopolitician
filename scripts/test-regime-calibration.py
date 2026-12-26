import json
import tempfile
import unittest
from importlib import import_module
from pathlib import Path

audit = import_module("regime-calibration")


class RegimeAudit(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.file = Path(directory.name) / "politics.jsonl"
        self.series = [
            {"seed": 71, "year": year, "changes": year - 2000, "openings": year - 2000, "closures": 0,
             "institutions": {"on": f"{year}-12-31", "transitions": {"0-1": year - 2000},
                              "ballots": {"revolution": 3}, "afterThreeYears": {"democracy": 1}, "pending": 2}}
            for year in range(2000, 2027)
        ]

    def read(self, copies=1):
        self.file.write_text("\n".join(map(json.dumps, self.series)), encoding="utf-8")
        return list(audit.read_series([self.file] * copies, 170))

    def test_historical_totals_are_frozen_in_2025(self):
        [(seed, historical, last)] = self.read()
        self.assertEqual((seed, historical["changes"], last["year"]), (71, 25, 2026))

    def test_duplicate_seed(self):
        with self.assertRaisesRegex(ValueError, "Duplicate seed"):
            self.read(2)

    def test_a_missing_december_cannot_be_filled_from_a_previous_year(self):
        self.series[1]["sampled"] = 169
        with self.assertRaisesRegex(ValueError, "Incomplete panel"):
            self.read()

    def test_intermediate_years_must_be_contiguous(self):
        del self.series[2]
        with self.assertRaisesRegex(ValueError, "Incomplete time"):
            self.read()

    def test_untracked_revolution(self):
        self.series[-1]["institutions"]["pending"] = 0
        with self.assertRaisesRegex(ValueError, "Unmatched revolution"):
            self.read()

    def test_end_of_december_is_required(self):
        self.series[-1]["institutions"]["on"] = "2026-12-01"
        with self.assertRaisesRegex(ValueError, "Incomplete institutional audit"):
            self.read()


if __name__ == "__main__":
    unittest.main()
