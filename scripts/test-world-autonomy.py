from importlib import import_module
import unittest

review = import_module("world-autonomy").review
branches = import_module("world-autonomy").branches


class Autonomy(unittest.TestCase):
    def test_runtime_rules_without_dates(self):
        path = "src/WorldSim.Simulation/Decision.cs"
        for code in ('if (c.Id == "CHN")', 'if ("ITA" != owner)', '"CH-GE" => 1.35,',
                     'return region is "JP-47";', 'case "BRA":', '("MEX", "USA") => 2.2,', 'if (string.Equals(id, "IRN"))', 'if (c.Id.Equals("USA"))'):
            self.assertEqual(list(branches(path, [code], {0})), [1], code)
        self.assertEqual(list(branches(path, ['if (c.Id ==', ' "IND")'], {0})), [2])
        self.assertEqual(list(branches(path, ['if (c.Id ==', ' "IND")'], {1})), [2])
        self.assertFalse(list(branches(path, ['if (currency == "USD")', '// case "ITA":'], {0, 1})))
        self.assertFalse(list(branches(path, ['if (c.Id == "CHN")', '    return x;'], {1})))
        self.assertFalse(list(branches("tests/WorldSim.Tests/X.cs", ['"CHE" => 1'], {0})))

    def test_calendar_branch_across_lines(self):
        lines = ['if (id == "AAA" &&', '    month.Year >= 2023)', '    return .4;']
        self.assertEqual(list(review("src/WorldSim.Simulation/X.cs", lines, {1})), [2])
        self.assertFalse(list(review("tests/X.cs", lines, {1})))

    def test_catalogue_rows_are_independent(self):
        path = "data/catalogs/agreements.csv"
        lines = ["country,effectiveOn,bonus", "AAA,2000-01-01,3", "BBB,2001-02-01,4"]
        self.assertEqual(list(review(path, lines, {1, 2})), [3])
        self.assertFalse(list(review("src/X.cs", ['if (id == "AAA") return new(2000, 1, 1);'], {0})))

    def test_catalogue_and_observations(self):
        lines = ['"country": "BBB",', '"effectiveOn": "2000-09-10",', '"bonus": 4']
        self.assertTrue(list(review("data/catalogs/opening-law.json", lines, {2})))
        self.assertFalse(list(review("data/catalogs/opening-history.json",
                                     ['"country": "BBB",', '"year": 2005, "birthRate": 0.02'], {1})))
        self.assertFalse(list(review("data/scenarios/experiment.json", lines, {1})))


if __name__ == "__main__":
    unittest.main()
