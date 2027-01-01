import csv
from importlib import import_module
from io import StringIO
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from primary_land import supplement, surface

measures = import_module("prepare-irrigation-2000").measures


@patch("primary_land.iso_codes", new=lambda: {"203": "CZE", "275": "PSE"})
class RuralSources(unittest.TestCase):
    def test_area_units_do_not_depend_on_an_unrelated_observation(self):
        missing = {"farms": 5150, "forest": 115, "arable": 27000, "perennials": 6}
        surface(missing)
        self.assertEqual(missing, {"farms": 515000, "forest": 11500, "arable": 27000})
        observed = {"farms": 42800, "area": 77270, "perennials": 1.2}
        surface(observed)
        self.assertEqual(observed, {"farms": 4280000, "area": 7727000, "perennials": 92724})
        missing_crops = {"area": 10}
        surface(missing_crops)
        self.assertEqual(missing_crops, {"area": 1000})

    @staticmethod
    def write_survey(root, unit="1000 ha"):
        text = StringIO()
        out = csv.writer(text)
        out.writerow(["Year", "Area Code (M49)", "Element Code", "Item Code", "Unit", "Value"])
        for code, item, value in (("275", 6620, 191.21), ("275", 6690, 20), ("891", 6620, 3736),
                                  ("891", 6690, 72), ("736", 6610, 131575), ("736", 6621, 16233),
                                  ("203", 6610, 40), ("203", 6690, 0)):
            out.writerow([2000, "'" + code, 5110, item, unit, value])
        out.writerow([2001, "'275", 5110, 6690, unit, 123])
        out.writerow([2000, "'275", 5111, 6690, unit, 456])
        with ZipFile(root / "Inputs_LandUse.zip", "w") as archive:
            archive.writestr("Land (Normalized).csv", text.getvalue())
        water = [{"countryiso3code": "PSE", "indicator": {"id": "ER.H2O.FWAG.ZS"}, "date": "2000", "value": 60}]
        (root / "ER.H2O.FWAG.ZS.json").write_text(json.dumps([{"pages": 1, "total": 1}, water]))

    def test_only_the_opening_survey_can_fill_a_gap(self):
        with tempfile.TemporaryDirectory() as path:
            root = Path(path)
            self.write_survey(root)
            result = supplement({"PSE": {"fish": 5}, "CZE": {"farms": 0}}, root, {"PSX", "SDN", "CZE"})
            self.assertEqual(result["SDN"], {"farms": 131575000, "arable": 16233000})
            self.assertEqual(result["CZE"]["farms"], 0)
            self.assertEqual(result["PSX"]["fish"], 5)
            self.assertNotIn("PSE", result)
            water = measures(root)
            self.assertEqual(water["PSX"], {"cropland": 191210, "equipped": 20000, "farmWater": .6})
            self.assertEqual(water["CZE"]["equipped"], 0)
            self.assertNotIn("SCG", water)
            for area in ("MNE", "SRB", "KOS"):
                self.assertEqual(water[area], {"estimatedCoverage": round(72 / 3736, 8)})

    def test_changed_unit_is_rejected(self):
        with tempfile.TemporaryDirectory() as path:
            self.write_survey(Path(path), "ha")
            with self.assertRaisesRegex(ValueError, "unexpected land area"):
                measures(Path(path))

    def test_partial_or_mislabeled_water_survey_is_rejected(self):
        with tempfile.TemporaryDirectory() as path:
            root = Path(path)
            self.write_survey(root)
            file = root / "ER.H2O.FWAG.ZS.json"
            meta, water = json.loads(file.read_text())
            for key, value in (("pages", 2), ("total", 3)):
                file.write_text(json.dumps([{**meta, key: value}, water]))
                with self.assertRaisesRegex(ValueError, "Incomplete WDI"):
                    measures(root)
            water[0]["indicator"]["id"] = "AG.LND.TOTL.K2"
            file.write_text(json.dumps([meta, water]))
            with self.assertRaisesRegex(ValueError, "unexpected withdrawal"):
                measures(root)


if __name__ == "__main__":
    unittest.main()
