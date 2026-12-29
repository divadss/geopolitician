"""Offline checks for conversions, missing data and both regression guards."""
import csv
import json
import runpy
import tempfile
import unittest
from pathlib import Path

audit = runpy.run_path(str(Path(__file__).with_name("world-validation.py")))


class WorldValidation(unittest.TestCase):
    def test_full_historical_baseline_extends_the_same_five_year_run(self):
        directory = Path(__file__).resolve().parents[1] / "docs/calibration"
        with (directory / "world-baseline-2004.csv").open() as stream:
            early = list(csv.DictReader(stream))
        with (directory / "world-baseline-2025.csv").open() as stream:
            full = list(csv.DictReader(stream))
        self.assertEqual(early, [r for r in full if int(r["year"]) <= 2004])
        self.assertEqual(len(full), 335)
        self.assertEqual(len({(r["year"], r["metric"]) for r in full}), len(full))
        self.assertEqual({int(r["year"]) for r in full}, set(range(2000, 2026)))
        for row in full:
            self.assertGreater(int(row["count"]), 0)
            self.assertEqual(row["unit"], "pp" if row["metric"] in audit["POINTS"] else "%")

    def test_constant_territory_keeps_all_residents_and_accounts_for_genuine_losses(self):
        first = dict(id="AAA", population=100, statisticalPopulation=90, openingPopulation=100,
                     openingStatisticalPopulation=90, employment=.95, annualEmployment=52, realRatio=1,
                     annualRealConsumption=70, annualRealHouseholdIncome=80, annualGenerationTwh=15)
        prior = dict(first, population=70, statisticalPopulation=60,
                     referenceArea={k: v for k, v in first.items()
                                    if k not in {"id", "openingPopulation", "openingStatisticalPopulation"}})
        fixed = dict(prior["referenceArea"], population=98, statisticalPopulation=88,
                     realRatio=.95, annualGenerationTwh=14)
        live = dict(prior, currency="USD", realRatio=.55, annualGenerationTwh=8, debtRatio=.25,
                    annualImportsUsd=4, annualExportsUsd=7, annualQuote=1, referenceArea=fixed)
        result = {k: v for k, v, _, _ in audit["compare"](live, prior, first, {}, {}, 2001)}
        self.assertAlmostEqual(result["growth"], -5)
        self.assertEqual((result["population"], result["generation"]), (89, 14))
        self.assertEqual((result["debt"], result["imports"]), (25, 4))
        self.assertEqual(live["realRatio"], .55)
        self.assertEqual(prior["population"], 70)
        for override in (dict(population=1), dict(employment=2), dict(annualGenerationTwh=-1),
                         dict(realRatio=float("nan")), dict(debtRatio=0)):
            with self.assertRaises(ValueError):
                audit["reference_area"](dict(live, referenceArea=dict(fixed, **override)))

    def test_opening_supplement_never_overwrites_or_looks_ahead(self):
        catalogs = audit["SCENARIO"].parents[1] / "catalogs"
        primary = json.loads((catalogs / "opening-calibration-2000.json").read_text())["countries"]
        observations = json.loads((catalogs / "opening-economy-2000.json").read_text())
        self.assertEqual(len(observations), len({(r["country"], r["field"]) for r in observations}))
        for r in observations:
            code, field = r["country"], r["field"]
            self.assertNotIn(code, {"MNE", "SDS"})
            self.assertNotIn(field, primary[code])
            self.assertTrue(r["source"])
            self.assertLessEqual(r["year"], 1999 if field == "preOpeningGrowth" else 2000)
            self.assertGreaterEqual(r["year"], 1995)
            if field == "incomeShares":
                self.assertEqual(len(r["values"]), 5)
                self.assertEqual(r["values"], sorted(r["values"]))
                self.assertAlmostEqual(sum(r["values"]), 1, delta=.003)
            else:
                self.assertEqual(len(r["values"]), 1)
        # The source records dissaving even though it cannot finance any new projects.
        lookup = {(r["country"], r["field"]): r["values"][0] for r in observations}
        self.assertLess(lookup["SLE", "grossSavingShare"], 0)
        self.assertAlmostEqual(lookup["TWN", "investmentShare"], 2718886 / 10328549)
        self.assertNotIn(("ARG", "incomeShares"), lookup)  # Urban only
        self.assertNotIn(("AGO", "incomeShares"), lookup)  # Consumption survey

    def test_complete_opening_covers_every_active_country_without_circular_estimates(self):
        catalogs = audit["SCENARIO"].parents[1] / "catalogs"

        def read(name):
            return json.loads((catalogs / f"{name}-2000.json").read_text())

        fields = {"consumptionShare", "investmentShare", "preOpeningGrowth", "openingGrowth",
                  "monthlyHours", "productivity", "researchOutputShare", "incomeShares", "grossSavingShare",
                  "bankCapitalShare", "privateCreditShare", "nonperformingShare"}
        active = {r["id"] for r in json.loads(audit["SCENARIO"].read_text())["countries"]} - {"SDS", "MNE"}
        self.assertEqual(len(active), 198)
        primary = read("opening-calibration")["countries"]
        covered = {(code, field) for code in active for field in fields if field in primary.get(code, {})}
        covered.update((r["country"], r["field"]) for r in read("opening-economy"))
        for r in read("banking"):
            covered.update((r["countryId"], field)
                           for field in ("bankCapitalShare", "privateCreditShare", "nonperformingShare"))
        completion = read("opening-economy-completion")
        direct = covered | {(r["country"], r["field"]) for r in completion
                            if r["source"] not in {"peers", "GFDD-returns"}}
        for r in completion:
            code, field = r["country"], r["field"]
            self.assertNotIn((code, field), covered)
            self.assertTrue(1995 <= r["year"] <= (1999 if field == "preOpeningGrowth" else 2000))
            self.assertEqual(len(r["values"]), 5 if field == "incomeShares" else 1)
            if r["source"] == "peers":
                self.assertEqual(len(r["peers"]), 7)
                self.assertEqual(len(set(r["peers"])), 7)
                self.assertNotIn("PRK", r["peers"])
                self.assertNotIn(code, r["peers"])
                self.assertTrue(all((peer, field) in direct for peer in r["peers"]))
            if field == "incomeShares":
                self.assertAlmostEqual(sum(r["values"]), 1, places=7)
                self.assertEqual(r["values"], sorted(r["values"]))
                self.assertGreater(min(r["values"]), 0)
            covered.add((code, field))
        self.assertEqual(covered, {(code, field) for code in active for field in fields})
        # The urban-only and expenditure surveys rejected above must stay excluded.
        for code in ("ARG", "AGO"):
            source = next(r["source"] for r in completion if (r["country"], r["field"]) == (code, "incomeShares"))
            self.assertEqual(source, "SWIID")

    def test_research_intensity_uses_only_observed_neighbours(self):
        methods = runpy.run_path(str(Path(__file__).with_name("complete-opening-economy.py")))
        catalogs = audit["SCENARIO"].parents[1] / "catalogs"
        def records(name):
            return json.loads((catalogs / f"{name}-2000.json").read_text())

        field = "researchOutputShare"
        estimates = records("opening-economy-completion")
        sample = {k: v[field] for k, v in records("opening-calibration")["countries"].items()
                  if field in v and k not in ("MNE", "SDS", "PRK")}
        for source in records("opening-economy") + estimates:
            if source["field"] == field and source["source"] != "peers" and source["country"] != "PRK":
                sample[source["country"]] = source["values"][0]
        world = json.loads(audit["SCENARIO"].read_text())
        profiles = methods["features"]({c["id"]: c for c in world["countries"] if c["id"] not in ("MNE", "SDS")}, {})
        for row in estimates:
            if row["field"] == field and row["source"] == "peers":
                value, peers = methods["neighbours"](row["country"], field, sample, profiles)
                self.assertEqual(row["peers"], peers)
                self.assertNotIn(row["country"], sample)
                self.assertEqual(value, sorted(sample[k] for k in peers)[3])
                self.assertEqual(row["values"], [round(value, 9)])

    def test_opening_proxies_keep_units_and_reject_inconsistent_capital(self):
        methods = runpy.run_path(str(Path(__file__).with_name("complete-opening-economy.py")))
        catalogs = audit["SCENARIO"].parents[1] / "catalogs"
        rows = json.loads((catalogs / "opening-economy-completion-2000.json").read_text())
        for row in rows:
            if row["source"] == "SWIID":
                self.assertEqual(row["field"], "incomeShares")
                expected = methods["quintiles"](row["gini"])
                self.assertEqual(row["values"], [round(value, 9) for value in expected])
        with self.assertRaises(ValueError):
            methods["quintiles"](36.2)
        data = {("AAA", f"GFDD.EI.{key:02}", 2000): value
                for key, value in [(5, 1), (6, 10), (9, 1.5), (10, 15)]}
        self.assertEqual(methods["capital"](data, "AAA"), (2000, .1))
        data["AAA", "GFDD.EI.10", 2000] = 9
        self.assertIsNone(methods["capital"](data, "AAA"))
        data["AAA", "GFDD.EI.10", 2000] = 0
        self.assertIsNone(methods["capital"](data, "AAA"))

    def test_regional_inputs_match_opening_territories_and_years(self):
        catalogs = audit["SCENARIO"].parents[1] / "catalogs"
        world = json.loads(audit["SCENARIO"].read_text())
        data = json.loads((catalogs / "regional-economy-2000.json").read_text())
        regions = {r["id"]: c["id"] for c in world["countries"] for r in c["regions"]}
        covered = json.loads((catalogs / "regional-output-2000.json").read_text())["countries"]
        self.assertEqual(data["year"], int(world["start"][:4]))
        for region, row in data["output"].items():
            self.assertNotIn(region, covered.get(regions[region], {}).get("regionalGdp", {}))
            self.assertGreater(row["relativeOutput"], 0)
            self.assertGreater(row["cells"], 0)
        for region, site in data["power"].items():
            self.assertIn(region, regions)
            self.assertGreater(site["plants"], 0)
            self.assertGreater(site["capacityMW"], 0)
        for field in ("hours", "areaHours", "activity", "unemployment"):
            for code, row in data[field].items():
                self.assertIn(code, regions.values())
                self.assertTrue(1995 <= row["year"] <= data["year"])
                self.assertTrue(row["survey"])
                if field in ("hours", "areaHours"):
                    keys = ("industry", "services") if field == "hours" else ("urban", "rural")
                    self.assertTrue(all(5 <= row[k] <= 85 for k in keys))
                else:
                    self.assertTrue(all(0 <= row[k] <= 1 for k in ("urban", "rural")))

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

    def test_opening_areas_include_constituents_once_and_keep_other_administrations(self):
        areas = audit["opening_areas"]()
        self.assertEqual(["SRB", "MNE"], areas["SRB"])
        self.assertEqual(["SDN", "SDS"], areas["SDN"])
        self.assertEqual(["KOS"], areas["KOS"])
        self.assertEqual(198, len(areas))
        codes = [row["id"] for row in json.loads(audit["SCENARIO"].read_text())["countries"]]
        self.assertCountEqual(codes, [member for area in areas.values() for member in area])

    def test_fixed_territory_uses_total_real_output_at_both_dates_and_preserves_rates(self):
        refs = {("AAA", 2000): dict(population=100, real=300, household=250),
                ("BBB", 2000): dict(population=50, real=100),
                ("AAA", 2004): dict(population=110, real=360, generation=10, household=275, debt=40),
                ("BBB", 2004): dict(population=60, real=80, generation=4, debt=90)}
        areas = audit["area_targets"]
        targets = areas(refs, ["AAA", "BBB"], 2004)
        self.assertEqual(170, targets["population"])
        self.assertEqual(14, targets["generation"])
        self.assertAlmostEqual(10, targets["growth"])
        first = dict(realRatio=1, openingPopulation=150, population=150, annualRealConsumption=300)
        sample = dict(realRatio=1.1, statisticalPopulation=170, openingStatisticalPopulation=170, population=170,
                      openingPopulation=170, currency="USD", debtRatio=.5, employment=.9, annualRealConsumption=340,
                      annualImportsUsd=10, annualExportsUsd=10, annualGenerationTwh=14, annualQuote=1)
        result = {k: obs for k, _, obs, _ in audit["compare"](
            sample, None, first, refs["AAA", 2004], refs["AAA", 2000], 2004, targets)}
        self.assertEqual(170, result["population"])
        self.assertAlmostEqual(10, result["growth"])
        self.assertEqual(40, result["debt"])
        self.assertAlmostEqual(100, result["consumption"])
        self.assertEqual(110, refs["AAA", 2004]["population"])
        self.assertEqual({}, areas(refs, ["BBB"], 2004))

    def test_missing_constituent_is_never_zero_or_a_change_of_growth_base(self):
        refs = {("X", 2000): dict(real=200), ("Y", 2000): dict(real=None),
                ("X", 2004): dict(real=220, population=55, generation=7),
                ("Y", 2004): dict(real=50, population=5, generation=None)}
        targets = audit["area_targets"]
        self.assertEqual({"population": 60}, targets(refs, ["X", "Y"], 2004))
        refs["Y", 2000]["real"] = 20
        refs["Y", 2004].update(real=None, generation=0)
        self.assertEqual({"population": 60, "generation": 7}, targets(refs, ["X", "Y"], 2004))
        self.assertEqual({}, targets(refs, ["X", "Y"], 2026))

    def test_supplement_does_not_invent_observations(self):
        refs = audit["reference"]()
        self.assertEqual(22_745_431, refs["TWN", 2004]["population"])
        self.assertAlmostEqual(15.9794, refs["TWN", 2004]["growth"], places=4)
        self.assertAlmostEqual(18.6094, refs["KOS", 2004]["growth"], places=4)
        self.assertIsNone(refs["SAH", 2004]["population"])
        self.assertIsNone(refs["TWN", 2024]["population"])
        self.assertEqual(43.2, refs["CZE", 2024]["debt"])
        self.assertNotIn("debt", refs["CZE", 2025])

    def test_consumption_is_real_per_person_and_requires_a_comparable_base(self):
        index = audit["per_capita_index"]
        self.assertAlmostEqual(120, index(1440, 120, 1000, 100))
        self.assertEqual(0, index(0, 110, 1000, 100))
        self.assertIsNone(index(None, 110, 1000, 100))
        self.assertIsNone(index(1200, 0, 1000, 100))
        self.assertIsNone(index(1200, 110, 0, 100))
        refs = audit["reference"]()
        self.assertGreater(refs["CZE", 2024]["household"], 0)
        self.assertNotIn("household", refs["CZE", 2025])

    def test_panel_units(self):
        sample = dict(debtRatio=.6, currency="USD", openingStatisticalPopulation=100, statisticalPopulation=110,
                      realRatio=1.2, employment=.93, annualInflation=None, annualQuote=1,
                      annualImportsUsd=125, annualExportsUsd=70, annualGenerationTwh=1)
        reference = dict(debt=56, real=110, imports=100, inflation=3, unemployment=5, population=105)
        result = {k: gap for k, _, _, gap in audit["compare"](
            sample, None, {"realRatio": 1}, reference, {"real": 100}, 2001)}
        self.assertAlmostEqual(4, result["debt"])
        self.assertAlmostEqual(10, result["growth"])
        self.assertAlmostEqual(2, result["unemployment"])
        self.assertAlmostEqual(25, result["imports"])
        self.assertAlmostEqual(0, result["population"])
        self.assertIsNone(result["inflation"])
        self.assertIsNone(result["exports"])
        self.assertNotIn("consumption", result)

    def test_consumption_compares_each_series_with_its_own_opening_year(self):
        first = dict(realRatio=1, openingPopulation=90, population=110, statisticalPopulation=100,
                     annualRealConsumption=1000)
        current = dict(realRatio=1, currency="USD", population=130, statisticalPopulation=110, employment=.9,
                       annualQuote=1, annualImportsUsd=0, annualExportsUsd=0, annualGenerationTwh=0,
                       annualRealConsumption=1440)
        initial = dict(population=200, household=8000)
        observed = dict(population=250, household=10000)
        result = {k: (model, actual, error) for k, model, actual, error in audit["compare"](
            current, first, first, observed, initial, 2001)}
        model, actual, error = result["consumption"]
        self.assertAlmostEqual(120, model)
        self.assertAlmostEqual(100, actual)
        self.assertAlmostEqual(20, error)

    def test_output_per_job_and_income_per_person_use_different_denominators(self):
        first = dict(realRatio=1, annualEmployment=50, annualRealHouseholdIncome=500,
                     openingPopulation=100, population=100, statisticalPopulation=95)
        row = dict(first, realRatio=1.5, annualEmployment=75, annualRealHouseholdIncome=720,
                   population=140, currency="USD", annualQuote=1, annualImportsUsd=0,
                   annualExportsUsd=0, annualGenerationTwh=0, employment=.93)
        initial = dict(productivity=9000, income=200)
        current = dict(productivity=10000, income=240)
        result = {k: (x, y, error) for k, x, y, error in audit["compare"](
            row, first, first, current, initial, 2001)}
        self.assertAlmostEqual(100, result["productivity"][0])
        self.assertAlmostEqual(-10, result["productivity"][2])
        self.assertAlmostEqual(120, result["income"][0])
        self.assertAlmostEqual(0, result["income"][2])
        missing = {k: error for k, _, _, error in audit["compare"](
            dict(row, annualEmployment=0), first, first, current, dict(productivity=9000), 2001)}
        self.assertIsNone(missing["productivity"])
        self.assertIsNone(missing["income"])

    def test_living_standards_coverage(self):
        refs = audit["reference"]()
        self.assertAlmostEqual(52418, refs["USA", 2024]["income"])
        self.assertEqual(100, refs["CZE", 2010]["income"])
        self.assertGreater(refs["UGA", 2024]["productivity"], 0)
        self.assertAlmostEqual(1350.3284274, refs["CHN", 2000]["income"])
        self.assertAlmostEqual(7599.28853995, refs["CHN", 2023]["income"])
        self.assertAlmostEqual(19201.0594567, refs["CAN", 2000]["income"])
        self.assertEqual(38, sum("income" in row for (_, year), row in refs.items() if year == 2000))
        self.assertNotIn("income", refs["CHN", 2024])
        self.assertNotIn("productivity", refs["PLW", 2024])

    def test_vitals_are_annual_and_account_for_conflicts_once(self):
        current = dict(date="2002-01-01", population=103, totalBirths=40,
                       totalOrdinaryDeaths=26, totalConflictDeaths=4)
        prior = dict(population=100, totalBirths=20, totalOrdinaryDeaths=12, totalConflictDeaths=1)
        self.assertEqual((20, 14, 3, 3), audit["annual_vitals"](current, prior))
        with self.assertRaisesRegex(ValueError, "population balance"):
            audit["annual_vitals"]({**current, "population": 106}, prior)

    def test_trade_errors_separate_extremes_and_exclude_missing_series(self):
        rows = list(audit["trade_errors"]({
            (2004, "imports"): [-80, -75, 0, 100, 200],
            (2004, "reserves"): [-95],
            (2004, "exports"): [],
            (2004, "debt"): [300],
        }))
        self.assertEqual([(2004, "imports", 5, 80, 160, 1, 1),
                          (2004, "reserves", 1, 95, 95, 1, 0)], rows)

    def test_exported_baseline_keeps_country_domain_and_year_checks_together(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            baseline = root / "summary.csv"
            baseline.write_text("year,metric,count,median_absolute_error\n2004,debt,1,1\n")
            (root / "world-country-errors-2004.csv").write_text("id,metric,absolute_error_2004\nZMB,debt,1\n")
            domain = root / "world-domains-baseline.csv"
            results = root / "results"
            results.mkdir()
            headers = "year,metric,model,reference,compared,medianAbsolute,p90Absolute,medianModel,p90Model\n"
            domain.write_text(headers + "2004,imports,1,1,1,2,2,10,10\n")
            (results / "coverage.csv").write_text(domain.read_text())
            audit["check_baseline"](baseline, results, {("ZMB", "debt"): 1}, {(2004, "debt"): (1, 1)}, True)
            domain.write_text(headers + "2004,exports,1,1,1,2,2,10,10\n")
            with self.assertRaises(ValueError) as caught:
                audit["check_baseline"](baseline, results, {}, {}, True)
            message = str(caught.exception)
            self.assertIn("ZMB debt missing", message)
            self.assertIn("2004 exports coverage", message)
            self.assertIn("2004 debt fell below coverage", message)
            self.assertNotIn("2003", message)

    def test_single_country_regression(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "baseline.csv"
            path.write_text("id,metric,absolute_error_2004\nZMB,population,1.2\n")
            audit["check_countries"](path, {("ZMB", "population"): 1.5})
            for errors in ({}, {("ZMB", "population"): 20}):
                with self.assertRaisesRegex(ValueError, "ZMB population"):
                    audit["check_countries"](path, errors)

    def test_country_gate_reports_all_failures_without_relaxing_tolerance(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "baseline.csv"
            path.write_text("id,metric,absolute_error_2004\nZMB,population,1.2\nAFG,growth,1\nESP,debt,0\n")
            current = {("ZMB", "population"): 5, ("AFG", "growth"): float("nan")}
            with self.assertRaises(ValueError) as failure:
                audit["check_countries"](path, current)
            self.assertEqual(["ZMB population", "AFG growth", "ESP debt"],
                             [line.split(" missing")[0] for line in str(failure.exception).splitlines()])


if __name__ == "__main__":
    unittest.main()
