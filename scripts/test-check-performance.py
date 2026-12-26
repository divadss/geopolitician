"""Regression checks for the war profiles, independent of the .NET runtime."""
from importlib import import_module
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest

profiles = import_module("check-performance")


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
        self.assertEqual(1, result["peak_idle_14_days"])
        self.assertEqual(21, result["peak_fighting"])

    def test_opening_alone_does_not_count_as_a_simulated_day(self):
        result = profiles.coalition_summary("test", self.fronts[:1], self.strength[:1])
        self.assertEqual(0, result["days_at_least_150"])
        self.assertIsNone(result["first_contact"])

    def test_dates_and_physical_bounds(self):
        for column, value in [(0, "2000-02-01"), (1, 199), (2, 7), (3, 15), (4, 9),
                              (5, 43), (6, 15), (7, 4), (7, -1)]:
            with self.subTest(column=column), self.assertRaises(ValueError):
                rows = [r[:] for r in self.fronts]
                rows[2][column] = value
                profiles.coalition_summary("test", rows, self.strength)
        with self.assertRaises(ValueError):
            profiles.coalition_summary("test", self.fronts[:-1], self.strength)


class PairedTests(unittest.TestCase):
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
