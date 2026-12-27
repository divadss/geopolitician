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

    def test_regime_window_keeps_exact_years_and_does_not_depend_on_future_observations(self):
        observations = {1979: 2, 1980: 1, 1983: 0, 1996: 0, 1997: 1, 1998: 1, 1999: 2}
        source = audit.legacy({"AAA": observations, "BBB": {1992: 1}})
        self.assertIn('"AAA" => (0, 0x80005u, Electoral)', source)
        self.assertNotIn('"BBB"', source)
        self.assertEqual(source, audit.legacy({"AAA": observations | {2000: 0, 2010: 1}}))
        self.assertIn('"AAA" => (2, 0x00000u, Closed)', audit.legacy({"AAA": {1997: 0, 1998: 0, 1999: 0}}))

    def test_annual_changes_and_age_use_the_previous_year_only(self):
        observations = {y: 1 for y in range(1998, 2027)}
        observations.update({1999: 2, 2001: 2, 2002: 3, 2026: 3})
        counts = audit.turnover({"AAA": observations})
        self.assertEqual(counts[1, "first"][2], 1)
        self.assertEqual(counts[2, "first"][3], 1)
        self.assertEqual(sum(sum(row.values()) for (start, age), row in counts.items() if age == "all"), 25)
        self.assertEqual(counts[1, "10+"][3], 0)
        del observations[2011]
        with self.assertRaisesRegex(ValueError, "Missing observation"):
            audit.turnover({"AAA": observations})

    def test_annual_levels_must_match_each_direction_and_affected_country(self):
        first = {"year": 2000, "levels": {"AAA": 0, "BBB": 3}, "changes": 0, "countries": 0, "openings": 0,
                 "closures": 0, "democratizations": 0, "autocratizations": 0, "crossingCountries": 0,
                 "institutions": {"transitions": {}}}
        second = first | {"year": 2001, "levels": {"AAA": 2, "BBB": 3}, "changes": 1, "countries": 1, "openings": 1,
                          "democratizations": 1, "crossingCountries": 1, "institutions": {"transitions": {"0-2": 1}}}
        audit.check_levels(7, [first, second], 2)
        for levels in ({"AAA": 2}, {"CCC": 2, "BBB": 3}, {"AAA": -1, "BBB": 3}, {"AAA": 1, "BBB": 3}):
            with self.assertRaisesRegex(ValueError, "annual"):
                audit.check_levels(7, [first, second | {"levels": levels}], 2)
        with self.assertRaisesRegex(ValueError, "annual"):
            audit.check_levels(7, [first, second | {"crossingCountries": 0}], 2)

    def test_intervention_actors_are_disjoint_and_include_security_attempts(self):
        report = {"attempts": {"Command": 3, "Dissidents": 2, "Security": 1},
                  "transfers": {"Command": 2, "Security": 1}}
        self.assertEqual(audit.check_origins(report, 6, 3),
                         [("Command", 3, 2), ("Dissidents", 2, 0), ("Security", 1, 1)])
        for actors in ({"Command": 2}, {"Security": 3}, {"Unknown": 1, "Command": 2}):
            with self.assertRaisesRegex(ValueError, "actors"):
                audit.check_origins(report | {"transfers": actors}, 6, 3)

    def test_historical_totals_are_frozen_in_2025(self):
        [(seed, historical, last)] = self.read()
        self.assertEqual((seed, historical["changes"], last["year"]), (71, 25, 2026))

    def test_separates_forced_takeovers_from_normal_turnover(self):
        for row in self.series:
            row.pop("institutions")
            row.update(countries=4, democratizations=1, autocratizations=1, crossingCountries=1,
                       events={"Security forces seized power": 2, "Military coup": 3,
                               "Rival officers seized power": 1, "Coup attempt defeated": 4,
                               "Security coup attempt defeated": 1, "Palace coup": 3, "Succession": 9},
                       durations={})
        self.read()
        [(seed, counts)] = audit.summaries([self.file], "country\n" + "test\n" * 170)
        self.assertEqual((seed, counts["coups"], counts["failed"], counts["palace"]), (71, 6, 5, 3))

    def test_past_successes_keep_their_own_date_and_future_outcomes_are_held_out(self):
        heading = "date,year,country,outcome\n"
        self.file.write_text(heading +
                             "1999-05-10,1999,Qatar,failed\n"
                             "1995-06-27,1995,Qatar,successful\n"
                             "1997-03-01,1997,Qatar,failed\n"
                             "1996-02-20,1996,Qatar,failed\n"
                             "2000-01-01,2000,Qatar,successful\n"
                             "2026-02-01,2026,Qatar,failed\n", encoding="utf-8")
        generated, measured = audit.coups(self.file)
        self.assertIn('"QAT" => (new(1995, 6, 27), new(new(1999, 5, 10), new(1997, 3, 1), new(1996, 2, 20)))', generated)
        self.assertNotIn("2000", generated)
        self.assertEqual({"successful": 1}, measured)

    def test_history_includes_the_whole_network_window_and_not_unrelated_predecessors(self):
        heading = "date,year,country,outcome\n"
        self.file.write_text(heading + "1982-03-24,1982,Bangladesh,successful\n"
                             "1981-12-31,1981,Ghana,successful\n"
                             "1986-01-13,1986,Yemen People's Republic; S. Yemen,successful\n", encoding="utf-8")
        generated, measured = audit.coups(self.file)
        self.assertIn('"BGD" => (new(1982, 3, 24), new(new(1982, 3, 24)))', generated)
        self.assertNotIn('"YEM"', generated)
        self.assertNotIn('"GHA"', generated)
        self.assertFalse(measured)
        self.file.write_text(heading + "1986-01-13,1986,unknown,failed\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Unknown country"):
            audit.coups(self.file)

    def test_repeated_attempts_share_the_same_exposure_and_leave_it_individually(self):
        month = 2000 * 12
        events = {"AAA": {month - 216: [True], month - 213: [False], month + 5: [False, True]}}
        counts = audit.recurrence(events, {"AAA": {1999}}, 2000, 2000, by_count=True)
        self.assertEqual({"multiple": 7, "one": 3, "zero": 2}, counts["months"])
        self.assertEqual({"zero": 2}, counts["attempts"])
        self.assertEqual({"zero": 1}, counts["transfers"])
        audit.check_recurrence(counts, (12, 2, 1), audit.PRIOR_ATTEMPTS)

    def test_coup_dates_must_be_unique_and_not_cross_the_cutoff(self):
        heading = "date,year,country,outcome\n"
        self.file.write_text(heading + "2000-01-01,1999,Qatar,successful\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Inconsistent date"):
            audit.coups(self.file)
        self.file.write_text(heading + "1999-12-01,1999,Qatar,failed\n" * 2, encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Duplicate coup date"):
            audit.coups(self.file)

    def test_recurrence_uses_the_previous_month_and_counts_simultaneous_events_once_in_exposure(self):
        month = 2000 * 12
        events = {"AAA": {month - 19: [True], month: [False, True], month + 19: [False]}}
        counts = audit.recurrence(events, {"AAA": {1999, 2000}, "BBB": {1999}}, 2000, 2001)
        self.assertEqual({"recent": 22, "recovery": 2, "none": 12}, counts["months"])
        self.assertEqual({"recovery": 3}, counts["attempts"])
        self.assertEqual(1, counts["transfers"]["recovery"])
        audit.check_recurrence(counts, (36, 3, 1))
        with self.assertRaisesRegex(ValueError, "disagrees"):
            audit.check_recurrence(counts, (36, 3, 2))

    def test_recurrence_records_idle_months_and_expires_after_ten_years(self):
        month = 2001 * 12
        for distance, expected in ((18, "recent"), (36, "recovery"), (72, "medium"),
                                   (120, "distant"), (121, "none")):
            events = {"AAA": {month - distance: [True], month: [False]}}
            counts = audit.recurrence(events, {"AAA": {2000}}, 2001, 2001)
            self.assertEqual(1, counts["attempts"][expected])
            self.assertEqual(12, sum(counts["months"].values()))
            self.assertEqual(0, sum(counts["transfers"].values()))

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
