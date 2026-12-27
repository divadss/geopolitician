"""Regression checks for the war profiles, independent of the .NET runtime."""
from importlib import import_module
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest

profiles = import_module("check-performance")


class ReloadTests(unittest.TestCase):
    def test_requires_exactly_one_reopen_at_the_requested_checkpoint(self):
        digest = "A" * 64
        marker = f"reloaded,62,{digest}\n"
        self.assertEqual(digest, profiles.reloaded_snapshot(marker, 62, {"62": digest}))
        self.assertEqual(digest, profiles.reloaded_snapshot(marker, 62, {}))
        for log in ["", marker * 2, marker.replace("62", "63"), marker.lower()]:
            with self.subTest(log=log), self.assertRaises(ValueError):
                profiles.reloaded_snapshot(log, 62, {})
        with self.assertRaises(ValueError):
            profiles.reloaded_snapshot(marker, 62, {"62": "B" * 64})


class CoverageTests(unittest.TestCase):
    def setUp(self):
        self.strength = [
            [f"2000-01-0{i}", 3, 198, 198, 42, 30, 2000, 100, 8, 0] for i in range(1, 5)
        ]
        self.fronts = [
            ["2000-01-01", 198, 156, 0, 0, 0, 0, 0],
            ["2000-01-02", 198, 156, 9, 0, 15, 0, 1],
            ["2000-01-03", 150, 100, 8, 4, 14, 11, 0],
            ["2000-01-04", 149, 99, 18, 12, 24, 21, 2],
        ]

    def test_only_the_declared_war_counts_and_parallel_fronts_share_a_border(self):
        result = profiles.coalition_summary("test", self.fronts, self.strength)
        self.assertEqual("2000-01-02", result["first_front"])
        self.assertEqual("2000-01-03", result["first_contact"])
        self.assertEqual(2, result["days_at_least_150"])
        self.assertEqual(9, result["peak_pairs_with_front"])
        self.assertEqual(4, result["peak_pairs_in_contact"])
        self.assertEqual(1, result["longest_contact_streak"])
        self.assertEqual(1, result["peak_idle_14_days"])
        self.assertEqual(21, result["peak_fighting"])

    def test_opening_alone_does_not_count_as_a_simulated_day(self):
        result = profiles.coalition_summary("test", self.fronts[:1], self.strength[:1])
        self.assertEqual(0, result["days_at_least_150"])
        self.assertIsNone(result["first_contact"])
        self.assertEqual(0, result["longest_contact_streak"])

    def test_sustained_combat_requires_both_thresholds_every_day(self):
        for country_gap, contact_gap in [(149, 5), (198, 3)]:
            with self.subTest(countries=country_gap, pairs=contact_gap):
                coverage = [[f"2000-01-0{i}", 150, 100, 8, 4, 14, 11, 0] for i in range(1, 8)]
                strength = [[r[0], *self.strength[0][1:]] for r in coverage]
                coverage[3][1] = country_gap
                coverage[3][4] = contact_gap
                coverage[5][4] = 8
                result = profiles.coalition_summary("test", coverage, strength, 4)
                self.assertEqual(3, result["longest_contact_streak"])
                self.assertEqual(4, result["contact_pair_threshold"])
                self.assertEqual(1, profiles.coalition_summary("test", coverage, strength, 8)["longest_contact_streak"])
                self.assertEqual(0, profiles.coalition_summary("test", coverage, strength, 9)["longest_contact_streak"])

    def test_dates_and_physical_bounds(self):
        for column, value in [(0, "2000-02-01"), (1, 199), (2, 7), (3, 15), (4, 9),
                              (5, 43), (6, 15), (7, 4), (7, -1)]:
            with self.subTest(column=column), self.assertRaises(ValueError):
                rows = [r[:] for r in self.fronts]
                rows[2][column] = value
                profiles.coalition_summary("test", rows, self.strength)
        with self.assertRaises(ValueError):
            profiles.coalition_summary("test", self.fronts[:-1], self.strength)


class OperationsTests(unittest.TestCase):
    def test_orders_are_distinct_from_contingents_and_marches(self):
        fronts = [["2000-01-05", 198, 158, 2, 1, 2, 1, 0]]
        row = ["2000-01-05", 8, 5, 1, 7, 2, 3, 3, 2]
        result = profiles.operations_summary("test", [row], fronts)
        self.assertEqual(dict(peak_budget_sectors=8, peak_under_50=1, peak_past_due=2), result)
        for column, value in [(0, "2000-01-04"), (1, -1), (3, 6), (5, 8), (6, 5), (7, 4), (8, -1)]:
            with self.subTest(column=column), self.assertRaises(ValueError):
                invalid = row[:]
                invalid[column] = value
                profiles.operations_summary("test", [invalid], fronts)
        with self.assertRaises(ValueError):
            profiles.operations_summary("test", [], fronts)


class PairedTests(unittest.TestCase):
    def test_coalition_diagnostics_do_not_mask_timing_or_allocation_regressions(self):
        baseline = dict(ms=100, allocated=200, peak=100, day_median_ms=20, day_allocated_median=300,
                        day_p95_ms=40, month_ms=200, operations={"peak_budget_sectors": 471}, gc_ms=1)
        at_limit = dict(baseline, ms=120, allocated=240, peak=120, day_median_ms=24,
                        day_allocated_median=360, day_p95_ms=48, month_ms=240, gc_ms=20)
        self.assertEqual([], profiles.performance_regressions(at_limit, baseline, .2))
        for field in ("ms", "allocated", "peak", "day_median_ms", "day_allocated_median", "day_p95_ms", "month_ms"):
            with self.subTest(field=field):
                over = {**at_limit, field: at_limit[field] + 1}
                self.assertEqual([field], profiles.performance_regressions(over, baseline, .2))
        self.assertEqual([], profiles.performance_regressions({"ms": 100}, baseline, .2))

    def test_two_uninterrupted_worlds_alternate_in_blocks_of_four(self):
        with TemporaryDirectory() as directory:
            folder = Path(directory)
            (folder / "reference").mkdir()
            source = """import os, sys
from pathlib import Path
assert os.getenv('WORLDSIM_PROFILE_PAIRED') == '1'
name = Path(__file__).stem
print("date,operation,ms,allocated_bytes")
for step in range(4):
    print(f"ready,{step}", flush=True)
    if not sys.stdin.readline():
        sys.exit(1)
    with open(sys.argv[1], 'a') as f:
        f.write(name + str(step))
    print(f"2000-01-0{step+2},day,1,100")
    print("x" * 100000, file=sys.stderr)
print(name, file=sys.stderr)
"""
            for name in ("A", "B"):
                (folder / f"{name}.py").write_text(source)
            order = folder / "order"
            command = [sys.executable, folder / "B.py", order]
            target = folder / "days.csv"
            before, after = profiles.paired_profiles(command, folder / "A.py", target, os.environ.copy(), 4)
            self.assertEqual("A0B0B1A1B2A2A3B3", order.read_text())
            self.assertEqual(target.read_text(), (folder / "reference" / target.name).read_text())
            self.assertEqual(5, len(target.read_text().splitlines()))
            self.assertEqual("A", before.strip()[-1])
            self.assertEqual("B", after.strip()[-1])


if __name__ == "__main__":
    unittest.main()
