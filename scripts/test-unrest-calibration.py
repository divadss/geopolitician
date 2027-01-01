import csv
import tempfile
import unittest
import zipfile
from importlib import import_module
from pathlib import Path

audit = import_module("unrest-calibration")


class UnrestAudit(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.folder = Path(directory.name)

    def test_presence_is_not_intervention_and_separate_police_losses_are_not_military_losses(self):
        path = self.folder / "sample.zip"
        with zipfile.ZipFile(path, "w") as archive:
            archive.writestr("mmad_ra_events.csv", """cowcode,event_date,sec_engagement_MMAD,military,number_of_people_injured_num_min,number_of_people_killed_num_min
700,2003-01-03,1,1,NA,NA
700,2003-02-04,2,1,NA,NA
700,2003-02-05,2,1,NA,NA
700,2003-02-06,3,0,9,2
700,2003-03-07,3,1,4,1
700,2003-03-08,3,1,3,2
700,2004-01-01,2,0,NA,NA
""")
        observations = audit.read_reference(path)
        result = audit.describe("events", 2003, 2003, observations)
        self.assertEqual(2, result["interventions"])
        self.assertEqual(2, result["military"])
        self.assertEqual(1, result["lethal"])
        self.assertEqual(1, result["deaths_known"])
        self.assertEqual(3, result["deaths"])
        self.assertEqual(7, result["injuries"])
        largest = audit.describe("maximum", 2003, 2003, audit.read_reference(path, aggregate=max))
        self.assertEqual(2, largest["deaths"])
        self.assertEqual(4, largest["injuries"])
        self.assertEqual(result["military"], largest["military"])
        self.assertEqual(1, result["injuries_top5_share"])
        self.assertEqual("", audit.describe("empty", 2005, 2005, observations)["deaths_top5_share"])

    def test_unrelated_csv_is_rejected(self):
        path = self.folder / "economy.csv"
        path.write_text("seed,month,state,gdp\n1,1,DEU,100\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "unrest-audit CSV"):
            audit.read_run(path, 2003, 2003)

    def test_full_months_are_required_and_a_shock_cannot_be_pooled(self):
        path = self.folder / "series.csv"
        header = "seed month state cohort response arrests deaths injuries curfews sanction".split()
        rows = [[71, n, c, "", "", 0, 0, 0, 0, ""] for n in range(37, 49) for c in sorted(audit.STATES)]

        def read(series):
            with path.open("w", newline="") as stream:
                writer = csv.writer(stream)
                writer.writerow(header)
                writer.writerows(series)
            return audit.read_run(path, 2003, 2003)

        self.assertEqual((71, {}), read(rows))
        with self.assertRaisesRegex(ValueError, "duplicate"):
            read(rows + rows[:1])
        with self.assertRaisesRegex(ValueError, "incomplete"):
            read(rows[1:])
        rows[0][3] = "dialogue"
        with self.assertRaisesRegex(ValueError, "shock"):
            read(rows)


if __name__ == "__main__":
    unittest.main()
