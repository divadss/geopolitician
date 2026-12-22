"""Small deterministic tests, independent of the .NET runtime."""
import runpy
import unittest
from pathlib import Path

model = runpy.run_path(str(Path(__file__).with_name("world-ensemble.py")))


def report(seed, peer="mixed"):
    return dict(eventSeed=seed, months=12, calibration="historical", date="2001-01-01",
                samples=[dict(date="2001-01-01", focus=[dict(id="CZE", peers=peer)])])


class EnsembleTests(unittest.TestCase):
    def test_pair_absolute_errors_by_country_including_zero_and_missing_data(self):
        a = dict(id="POL", year="2010", metric="income", unit="%", reference="120", error="-10")
        b = a | dict(id="CZE", error="0")
        missing = a | dict(id="PLW", reference="", error="")
        rows = list(model["paired_errors"]([a, b, missing],
                                           [b | dict(error="3"), missing, a | dict(error="1")]))
        self.assertEqual(rows, [["2010", "income", "%", 2, 5, 2, -3, 1, 1]])

    def test_pairing_rejects_different_observations_even_if_counts_match(self):
        a = dict(id="POL", year="2010", metric="income", unit="%", reference="120", error="8")
        for field in ("id", "year", "metric", "unit", "reference", "error"):
            with self.subTest(field=field), self.assertRaises(ValueError):
                list(model["paired_errors"]([a], [a | {field: ""}]))
        with self.assertRaises(ValueError):
            list(model["paired_errors"]([a], [a, a]))
        with self.assertRaises(ValueError):
            model["compare_runs"]([report(1), report(2)], [report(1), report(3)], None)

    def test_require_distinct_seeds_and_identical_coverage(self):
        for other in (report(1), report(2, "islands"), report(2) | {"months": 24},
                      report(2) | {"calibration": "free"}):
            with self.assertRaises(ValueError):
                model["check"]([report(1), other])
        self.assertEqual(model["check"]([report(1), report(2)]), {"CZE": "mixed"})

    def test_only_confirmed_territorial_loss_explains_a_missing_economy(self):
        a, b = report(1), report(2)
        for data in (a, b):
            data["samples"][0]["focus"].append(dict(id="AAA", peers="mixed"))
        b["samples"].append(dict(date="2002-01-01", focus=[dict(id="CZE", peers="mixed")]))
        with self.assertRaises(ValueError):
            model["check"]([a, b])
        b["samples"][-1]["withoutTerritory"] = ["AAA"]
        self.assertEqual(model["check"]([a, b]), {"CZE": "mixed", "AAA": "mixed"})
        b["samples"][-1]["withoutTerritory"] = ["CZE"]
        with self.assertRaises(ValueError):
            model["check"]([a, b])

    def test_skip_missing_and_changes_of_accounting_unit_but_keep_zero(self):
        old = dict(realRatio=1, debtRatio=.3, annualQuote=30, currency="CZK", employment=1)
        now = dict(realRatio=None, debtRatio=0, annualQuote=1, currency="EUR")
        changes = list(model["changes"](now, old))
        self.assertEqual(len(changes), 1)
        self.assertEqual(changes[0][:5], ("debtRatio", .3, 0, -30, "pp"))

    def test_bias_requires_repeated_deviations_with_consistent_direction_and_coverage(self):
        def review(values):
            errors = {(str(y), "mixed", "reserves", "%"): values for y in range(2000, 2003)}
            return list(model["review_bias"](errors, 2))

        self.assertFalse(review([(12, 30, -30), (11, 40, 40)]))
        self.assertFalse(review([(4, 30, -30), (11, 40, -40)]))
        self.assertFalse(review([(12, 30, -30)]))
        self.assertEqual(review([(12, 30, -30), (11, 40, -40)])[0][2], "low")

    def test_explanation_does_not_repeat_the_flagged_indicator(self):
        old = dict(realRatio=1, employment=.9)
        now = dict(realRatio=.5, employment=.8, paymentArrears=10)
        clues = model["evidence"]("realRatio", now, old)
        self.assertIn("employment -10.0 pp", clues)
        self.assertIn("arrears", clues)
        self.assertNotIn("realRatio", clues)
        self.assertEqual(model["evidence"]("realRatio", {}, {}), "unresolved")

    def test_incidence_is_per_country_year_and_excludes_domestic_wars(self):
        sample = dict.fromkeys(model["BANDS"], 0)
        sample.update(countryMonths=12000, episodes=20, domestic=12, defaultEpisodes=40)
        rates = {row[0]: row for row in model["frequencies"](sample)}
        self.assertEqual(rates["interstate"][3], .8)
        self.assertEqual(rates["defaultEpisodes"][-1], "high")
        self.assertEqual(rates["currencyCrises"][-1], "low")
        self.assertEqual(model["spread"]([1, 8, 2]), [1, 2, 8])


if __name__ == "__main__":
    unittest.main()
