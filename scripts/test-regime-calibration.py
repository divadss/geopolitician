import json
import tempfile
import unittest
from contextlib import redirect_stdout
from importlib import import_module
from io import StringIO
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

    def test_periods_follow_the_destination_year_and_keep_prior_exposure(self):
        # The switch of 2005 and the return of 2006 straddle a reporting boundary.
        a = dict.fromkeys(range(1998, 2027), 1) | {1999: 2, 2005: 2, 2026: 3}
        b = dict.fromkeys(range(2000, 2026), 0) | {2024: 2, 2025: 3}
        table = audit.periods({"AAA": a, "BBB": b})
        self.assertEqual(list(table), [2001, 2006, 2011, 2016, 2021])
        for row in table.values():
            self.assertEqual(row["countryYears"], 10)
            self.assertEqual(row["firstYears"] + row["repeatYears"], 10)
            self.assertEqual(row["changes"], row["firstChanges"] + row["repeatChanges"])
            self.assertEqual(row["changes"], row["openings"] + row["closures"])
            self.assertEqual(sum(row[i, j] for i in range(4) for j in range(4)), 10)
        self.assertEqual(table[2001]["firstChanges"], 1)
        self.assertEqual(table[2001]["repeatYears"], 0)
        self.assertEqual(table[2006]["repeatYears"], 5)
        self.assertEqual(table[2006]["followingYears"], 2)
        self.assertEqual(table[2006]["oneYearReturns"], 1)
        self.assertEqual(table[2006]["autocratizations"], 1)
        self.assertEqual(table[2006][2, 1], 1)
        self.assertEqual(table[2021]["democratizations"], 1)
        self.assertEqual(table[2021]["repeatChanges"], 1)
        self.assertEqual(table[2021]["oneYearReturns"], 0)  # 0 -> 2 -> 3
        self.assertEqual(sum(row["changes"] for row in table.values()), 4)
        with self.assertRaisesRegex(ValueError, "Invalid observation"):
            audit.periods({"BBB": b | {2012: True}})

    def test_period_tenure_keeps_prior_history_and_distinguishes_returns_from_further_changes(self):
        a = dict.fromkeys(range(2000, 2027), 1) | {1999: 2, 2001: 2, 2005: 2, 2026: 0}
        b = dict.fromkeys(range(2000, 2026), 0) | {2024: 2, 2025: 3}
        panel = {"AAA": a, "BBB": b}
        rows = audit.periods(panel, by_age=True)
        for key in ("countryYears", "changes", "openings", "closures"):
            for row in rows.values():
                self.assertEqual(row[key], sum(row[age, key] for age in audit.TENURES))
        self.assertEqual(rows[2001]["first", "returns"], 2)  # includes the change from 1999 to 2000
        self.assertEqual(rows[2001]["oneYearReturns"], 1)  # only the changes inside the simulation
        self.assertEqual(rows[2006]["first", "returns"], 1)  # starts a new reporting period
        self.assertEqual(rows[2021]["first", "changes"], 1)
        self.assertEqual(rows[2021]["first", "returns"], 0)  # 0 -> 2 -> 3
        self.assertEqual(rows[2021]["10+", "countryYears"], 9)
        result = StringIO()
        with redirect_stdout(result):
            audit.show_periods({"reference": panel}, by_age=True)
        self.assertIn("duration reference 2021-2025 first 1 1 1 0 0 100.0", result.getvalue())
        self.assertIn("duration reference 2021-2025 6-9 0 0 0 0 0 -", result.getvalue())

    def test_prior_tenure_uses_only_consecutive_observations_available_at_the_start(self):
        series = dict.fromkeys(range(2000, 2026), 2) | {1999: 1, 2024: 1}
        for year, group in ((2001, "first"), (2002, "1-5"), (2006, "1-5"), (2007, "6-9"),
                            (2010, "6-9"), (2011, "10+"), (2024, "10+"), (2025, "first")):
            self.assertEqual(audit.prior_tenure(series, year), group)
        self.assertEqual(audit.prior_tenure({1998: 1, 2000: 2, 2001: 0}, 2001), "10+")

    def test_period_median_excludes_reference_and_missing_origins_have_no_rate(self):
        a = dict.fromkeys(range(2000, 2026), 1)
        result = StringIO()
        with redirect_stdout(result):
            audit.show_periods({"reference": {"AAA": a}, 1: {"AAA": a}, 2: {"AAA": a | {2002: 2}}})
        self.assertIn("period median 2001-2005 5.0 1.0 0.5 0.5", result.getvalue())
        self.assertIn("origin 1 2001-2005 1 5 0 5 0 0 0.0", result.getvalue())
        self.assertIn("origin 1 2021-2025 2 0 0 0 0 0 -", result.getvalue())

    def test_transition_gap_separates_exposure_from_frequency_and_is_reversible(self):
        self.assertEqual((.25, .25, 2, 2, 0, 0), audit.transition_gap(12, 4, 3, 1))
        self.assertEqual((.25, .5, -1, 0, -1, 0), audit.transition_gap(4, 4, 1, 2))
        left = audit.transition_gap(16, 9.5, 6, 3.25)
        right = audit.transition_gap(9.5, 16, 3.25, 6)
        self.assertAlmostEqual(left[2], sum(left[3:]))
        self.assertEqual(left[2:], tuple(-value for value in right[2:]))

    def test_transition_gap_keeps_unseen_origins_out_of_both_effects(self):
        self.assertEqual((.5, None, 2, 0, 0, 2), audit.transition_gap(4, 0, 2, 0))
        self.assertEqual((None, .25, -.5, 0, 0, -.5), audit.transition_gap(0, 2, 0, .5))
        self.assertEqual((None, None, 0, 0, 0, 0), audit.transition_gap(0, 0, 0, 0))
        with self.assertRaises(ValueError):
            audit.show_gaps("2001-2005", {}, [])

    def test_gap_report_pools_country_years_and_counts_every_direction_once(self):
        a = dict.fromkeys(range(2000, 2026), 1)
        b = a | dict.fromkeys(range(2002, 2026), 2)
        panels = {"reference": {"AAA": a | {2002: 2}}, 1: {"AAA": a}, 42: {"AAA": b}}
        result = StringIO()
        with redirect_stdout(result):
            audit.show_periods(panels, decompose=True)
        rows = [r.split() for r in result.getvalue().splitlines() if r.startswith("gap 2001-2005 ")]
        self.assertEqual(len(rows), 13)
        self.assertEqual(rows[-1][2:4], ["all", "all"])
        self.assertEqual([float(v) for v in rows[-1][4:11]], [5, 5, 2, .5, 40, 10, 1.5])
        self.assertAlmostEqual(sum(map(float, rows[-1][11:])), 1.5)
        self.assertTrue(all(r[2] != r[3] for r in rows[:-1]))
        match = next(r for r in rows if r[2:4] == ["1", "2"])
        self.assertEqual(list(map(float, match[4:])), [4, 3.5, 1, .5, 25, 14.2857, .5, .0982, .4018, 0])
        self.assertEqual(rows[0][8:10], ["-", "-"])

    def test_extension_carries_changes_over_2025_and_between_future_periods(self):
        a = {y: int(y in (2025, 2030)) for y in range(2000, 2032)}
        b = {y: 2 if y < 2031 else 3 for y in a}
        levels = {"A": a, "B": b}
        original = audit.periods(levels)
        self.assertEqual(list(original), [2001, 2006, 2011, 2016, 2021])
        periods = audit.extension(levels, 2031)
        self.assertEqual(list(periods), [(2026, 2030), (2031, 2031)])
        first, last = (dict(zip(audit.EXTENSION_FIELDS, row)) for row in periods.values())
        self.assertEqual((10, 2, 0, 2, 1, 1, 1, 20),
                         tuple(first[k] for k in ("countryYears", "changes", "firstChanges", "repeatChanges",
                                                  "oneYearReturns", "changedCountries", "unchanged10Years",
                                                  "changesPer100CountryYears")))
        self.assertEqual((2, 2, 1, 1, 1, 2, 0, 1, 1),
                         tuple(last[k] for k in ("countryYears", "changes", "firstChanges", "repeatChanges",
                                                 "oneYearReturns", "changedCountries", "unchanged10Years",
                                                 "closed", "liberal")))
        self.assertEqual(original, audit.periods(levels))
        for end in (2025, 2032):
            with self.assertRaises(ValueError):
                audit.extension(levels, end)

    def test_extension_needs_matching_panels_and_dates_and_never_uses_a_future_reference(self):
        records = []
        for seed, n in [(71, 27), (83, 28)]:
            for i in range(n):
                y = i + 2000
                records.append({"seed": seed, "year": y, "levels": {"A": 1}, "changes": 0, "countries": 0,
                                "openings": 0, "closures": 0, "democratizations": 0, "autocratizations": 0,
                                "crossingCountries": 0, "institutions": {"on": f"{y}-12-31", "transitions": {},
                                                                         "ballots": {}, "afterThreeYears": {}, "pending": 0}})
        self.file.write_text("\n".join(map(json.dumps, records)), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "common final year"):
            audit.show_extension([self.file], "country\nA\n")
        with self.assertRaisesRegex(ValueError, "December observations"):
            audit.show_extension([self.file], "country\nB\n", 2026)
        out = StringIO()
        with redirect_stdout(out):
            audit.show_extension([self.file], "country\nA\n", 2026)
        self.assertIn("extension median 2026-2026 1.0 0.0", out.getvalue())
        self.assertNotIn("reference", out.getvalue())
        self.assertNotIn("2027", out.getvalue())

    def test_country_years_exclude_warmup_and_2026_and_distinguish_movement_from_reversals(self):
        observations = {y: 1 for y in range(2000, 2026)}
        observations.update({1999: 2, 2001: 2, 2003: 0, 2004: 2, 2005: 3, 2026: 0})
        # 1 2 1 0 2 3 1 ... 1. Only the return in 2002 reverses the preceding year.
        self.assertEqual(audit.country_profile(observations),
                         audit.CountryProfile(1, 22, 2, 1, 6, 4, 1, 20))
        for bad in (None, -1, True, 4):
            with self.assertRaisesRegex(ValueError, "2001"):
                audit.country_profile(observations | {2001: bad})
        del observations[2011]
        with self.assertRaisesRegex(ValueError, "2011"):
            audit.country_profile(observations)

    def test_country_profiles_keep_unchanged_states_and_only_count_one_year_returns(self):
        stable = {y: 0 for y in range(2000, 2026)}
        panel = {"C": stable | {2001: 1, 2003: 1}, "A": stable, "B": stable | {2025: 2}}
        result = StringIO()
        with redirect_stdout(result):
            audit.show_countries(42, panel)
        self.assertEqual(result.getvalue().splitlines(), [
            "profile 42 A 26 0 0 0 0 0 0 26",
            "profile 42 B 25 0 1 0 1 1 0 25",
            "profile 42 C 24 2 0 0 4 0 3 22",
            "distribution 42 3 75 2 1 0 5 1 3 1 1 1",
        ])

    def test_equal_panel_size_cannot_hide_a_country_swap_even_in_the_default_summary(self):
        for row in self.series:
            row.update(levels={"X": 1}, changes=0, countries=0, crossingCountries=0, openings=0,
                       democratizations=0, autocratizations=0, events={}, durations={})
            row["institutions"]["transitions"] = {}
        self.file.write_text("\n".join(map(json.dumps, self.series)), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Different comparison countries"):
            list(audit.summaries([self.file], "country\nY\n"))
        with self.assertRaisesRegex(ValueError, "December observations"):
            list(audit.comparison_panels({}, {"Y": {}}, [self.file], "country\nY\n"))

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

    @staticmethod
    def interventions():
        return {"year": 2000, "levels": {"X": 1}, "institutions": {
            "interventionYear": {"year": 2000, "months": {"X": 2050, "Y": 256}, "attempts": {"X": 1, "Y": 1},
                                 "transfers": {"Y": 1}},
            "interventions": {"months": {"none": 3}, "attempts": {"none": 2}, "transfers": {"none": 1}},
            "exposures": {"total": 3}}}

    def test_intervention_periods_count_multiple_events_once_and_do_not_infer_a_transfer_from_a_change(self):
        periods = audit.defaultdict(audit.Counter)
        audit.intervention_period(periods, "model", 2005, 2, 0, 4095, 3, 2)
        audit.intervention_period(periods, "model", 2005, 0, 0, 4095, 1, 1)
        audit.intervention_period(periods, "model", 2006, 0, 1, 4095, 0, 0)
        audit.intervention_period(periods, "model", 2006, 1, 2, 4095, 1, 0)
        first = periods[2001, "model", "transfer"]
        self.assertEqual((first["countryYears"], first["months"], first["attempts"], first["transfers"]),
                         (2, 24, 4, 3))
        self.assertEqual((first["changes"], first["closures"], first["toClosed"], first["autocratizations"]),
                         (1, 1, 1, 1))
        self.assertEqual(periods[2006, "model", "none"]["fromClosed"], 1)
        later = periods[2006, "model", "failed"]
        self.assertEqual((later["openings"], later["democratizations"], later["transfers"]), (1, 1, 0))

    def test_joint_panel_uses_separate_outcomes_and_previous_decembers(self):
        first = self.interventions()
        last = self.interventions()
        last["year"] = 2001
        last["levels"] = {"X": 0}
        report = last["institutions"]
        report["interventionYear"] = {"year": 2001, "months": {"X": 4095, "Y": 256},
                                      "attempts": {"X": 2, "Y": 1}, "transfers": {"Y": 1}}
        report["interventions"] = {"months": {"none": 16}, "attempts": {"none": 5}, "transfers": {"none": 2}}
        report["exposures"]["total"] = 16
        periods = audit.defaultdict(audit.Counter)
        audit.paired_interventions([first, last], {"X"}, {"X": {24012: [True, False]}},
                                   observed={"X": {2000: 0, 2001: 1}}, breakdown=periods)
        self.assertEqual(set(periods), {(2001, "model", "failed"), (2001, "reference", "transfer")})
        self.assertEqual(periods[2001, "model", "failed"]["toClosed"], 1)
        actual = periods[2001, "reference", "transfer"]
        self.assertEqual((actual["attempts"], actual["transfers"], actual["fromClosed"]), (2, 1, 1))

    def test_partial_exposure_never_appears_as_a_full_year_without_an_attempt(self):
        first, last = self.interventions(), self.interventions()
        last["year"] = last["institutions"]["interventionYear"]["year"] = 2001
        last["institutions"]["interventions"] = {"months": {"none": 6}, "attempts": {"none": 4},
                                                  "transfers": {"none": 2}}
        last["institutions"]["exposures"]["total"] = 6
        periods = audit.defaultdict(audit.Counter)
        audit.paired_interventions([first, last], {"X"}, {"X": {24012: [True], 24013: [False]}},
                                   observed={"X": {2000: 1, 2001: 1}}, breakdown=periods)
        self.assertEqual(set(periods), {(2001, "reference", "partial"), (2001, "model", "partial")})
        actual = periods[2001, "reference", "partial"]
        self.assertEqual((actual["months"], actual["attempts"], actual["transfers"]), (2, 1, 0))
        with self.assertRaisesRegex(ValueError, "Missing comparison interval"):
            audit.paired_interventions([last], {"X"}, {}, observed={}, breakdown=periods)

    def test_paired_events_exclude_partial_years_and_unmatched_countries_only_where_unobserved(self):
        observed = {"X": {24000: [True], 24001: [False, True], 24005: [True], 24011: [False], 24313: [False]},
                    "Y": {24008: [True]}}
        first = self.interventions()
        last = self.interventions()
        last["year"] = last["institutions"]["interventionYear"]["year"] = 2026
        last["institutions"]["interventions"] = {"months": {"none": 6}, "attempts": {"none": 4},
                                                  "transfers": {"none": 2}}
        last["institutions"]["exposures"]["total"] = 6
        self.assertEqual(audit.paired_interventions([first, last], {"X"}, observed), (1, 2, 1, 0, 3, 1, 1, 1))

    def test_paired_events_reject_incomplete_or_corrupt_observations(self):
        for patch in ({"months": {"X": 2049, "Y": 256}}, {"months": {"X": 6, "Y": 256}},
                      {"months": {"X": 2050}}, {"months": {"X": 6146, "Y": 256}}, {"year": 2001},
                      {"attempts": {"Y": 2}}, {"attempts": {"X": True, "Y": 1}}, {"transfers": {"X": -1}},
                      {"attempts": {"X": 0, "Y": 1}}, {"attempts": {"X": 1, "Z": 1}}):
            row = self.interventions()
            row["institutions"]["interventionYear"].update(patch)
            with self.subTest(patch=patch), self.assertRaises(ValueError):
                audit.paired_interventions([row], {"X"}, {})
        row = self.interventions()
        row["institutions"]["exposures"]["total"] += 1
        with self.assertRaisesRegex(ValueError, "exposure"):
            audit.paired_interventions([row], {"X"}, {})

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

    def test_common_cutoff_selects_same_snapshot_without_copying_or_inventing_years(self):
        self.read()
        [(seed, historical, last)] = audit.read_series([self.file], 170, through=2025)
        self.assertEqual((seed, historical["year"], last["year"]), (71, 2025, 2025))
        [(_, series)] = audit.read_series([self.file], 170, yearly=True, through=2025)
        self.assertEqual(series, self.series[:-1])
        for year in (2024, 2027):
            with self.assertRaisesRegex(ValueError, "Comparison year"):
                list(audit.read_series([self.file], 170, through=year))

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

    def institution_row(self):
        return {"year": 2026, "seed": 71, "unfinished": 1, "lost": 2,
                "institutions": {
                    "ballots": {"cabinet_formed": 4, "coalition": 2, "caretaker": 1, "constitutional_poll": 3},
                    "exposures": {"total": 120, "monarchy": 20, "regency": 10, "constituent": 3, "suspended": 7},
                    "priorAttempts": {"months": {"none": 120}}, "interventions": {"months": {"recent": 120}},
                    "formation": {"presidentialAppointments": {"AAA": 2, "BBB": 1}, "failedVotes": {},
                                  "monthsBeyond180Days": {"AAA": 3}},
                    "terms": {"serving": 1, "invalidated": 1, "completedDays": {"n": 2, "median": 90, "p90": 94},
                              "negotiationDays": {"n": 0, "median": None, "p90": None}},
                    "conflicts": {"participants": 3, "ongoing": 1, "civil": 0, "consent": {"Defence": 3}},
                    "afterThreeYears": {}, "pending": 0,
                    **{key: {"type": 2} for key in ("regimes", "forms", "authorities", "systems")},
                    "economy": {key: {"median": 2} for key in ("annualGrowth", "publicDebt", "support")}}}

    def test_censure_and_changes_to_royal_powers_are_not_executive_succession(self):
        row = self.institution_row()
        row["events"] = {"Royal powers expanded": 2, "Royal powers curtailed": 4}
        row["institutions"]["ballots"].update(censureRejected=6, censureCarried=3, crownTransfer=8)
        scores = audit.institution_metrics(row)
        self.assertEqual(scores["events.censureRejected"], 6)
        self.assertEqual(scores["events.censureCarried"], 3)
        self.assertEqual(scores["events.Royal_powers_expanded"], 2)
        self.assertEqual(scores["events.Royal_powers_curtailed"], 4)
        self.assertEqual(scores["events.crownTransfer"], 8)

    def mandate_row(self):
        row = self.institution_row()
        row["institutions"]["afterThreeYears"]["suspended"] = 1
        row["institutions"]["participation"] = {
            "suspended": {"protests": 3, "junta": 4}, "afterRevolution": {"Provisional government": 1},
            "outsideContest": 23,
            "competitive": {"months": 90, "changed": 2, "aboveFive": 3, "mean": 1.52, "max": 7.03},
            "restricted": {"months": 0, "changed": 0, "aboveFive": 0, "mean": None, "max": None}}
        return row

    def test_suspension_periods_difference_cumulative_totals_and_keep_missing_stages_unknown(self):
        def counters(year, annual):
            offset = year - 1999
            values = {"end": year, "months.total": 100 * offset, "months.democracy": 50 * offset,
                      "months.suspended": 10 * offset, "events.charterApproved": 2 * offset,
                      "events.charterRejected": offset}
            if annual:
                values.update({key: 0 for key in audit.STAGE_FIELDS})
                values["stage.capacity"] = 2 * offset + (year >= 2006)
                values["stage.junta"] = 8 * offset - (year >= 2006)
            return values

        rows = [counters(year, True) for year in range(2000, 2027)]
        data = audit.suspension_periods(18, rows)
        self.assertEqual(list(data), [2001, 2006, 2011, 2016, 2021])
        self.assertEqual(data[2001]["months.total"], 500)
        self.assertEqual(data[2001]["stage.capacity"], 10)
        self.assertEqual(data[2006]["stage.capacity"], 11)
        self.assertEqual(data[2006]["events.charterApproved"], 10)
        self.assertEqual(data[2021]["months.suspended"], 50)
        legacy = audit.suspension_periods(19, [counters(year, False) for year in range(2000, 2026)])
        stream = StringIO()
        with redirect_stdout(stream):
            audit.show_suspensions({18: data, 19: legacy})
        lines = [line.split() for line in stream.getvalue().splitlines()]
        col = lines[0].index("stage.capacity")
        self.assertEqual(lines[1][col], "10")
        self.assertEqual(lines[2][col], "-")
        self.assertEqual(lines[3][col], "-")
        self.assertEqual(float(lines[3][lines[0].index("months.total")]), 500)
        self.assertEqual(len(lines), 16)

        with self.assertRaisesRegex(ValueError, "18 in 2002"):
            audit.suspension_periods(18, rows[:1] + rows[2:])
        with self.assertRaisesRegex(ValueError, "18 in 2001"):
            audit.suspension_periods(18, [rows[0], counters(2001, False)])
        # Each annual total can still look valid when a cumulative stage falls.
        rows[1].update({"stage.capacity": 1, "stage.junta": 19})
        with self.assertRaisesRegex(ValueError, "18 in 2001"):
            audit.suspension_periods(18, rows)

    def test_capacity_breakdown_is_optional_and_reconciles_every_observed_month(self):
        row = self.mandate_row()
        record = row["institutions"]["participation"]
        self.assertNotIn("barrier.administration", audit.institution_metrics(row))
        record["suspended"] = {"capacity": 3, "junta": 4}
        record["capacityBarriers"] = {"administration": 2, "territory": 1}
        values = audit.institution_metrics(row)
        self.assertEqual(values["barrier.electorate"], 0)
        self.assertEqual(values["barrier.administration"], 2)
        previous = values | {"end": 2000}
        current = values | {"end": 2001, "barrier.administration": 1, "barrier.electorate": 1}
        with self.assertRaisesRegex(ValueError, "71 in 2001"):
            audit.suspension_periods(71, [previous, current])
        for bad in (None, {}, {"missing": 3}, {"electorate": 3.0}, {"territory": -1, "administration": 4}):
            record["capacityBarriers"] = bad
            with self.assertRaisesRegex(ValueError, "capacity breakdown"):
                audit.institution_metrics(row)

    def test_before_election_weights_reconcile_with_actual_election_days(self):
        row = self.mandate_row()
        row["institutions"]["ballots"]["general_election"] = 6
        record = row["institutions"]["participation"]
        self.assertNotIn("beforeElection.outsideContest", audit.institution_metrics(row))
        record["atElection"] = {
            "outsideContest": 1,
            "competitive": {"contests": 3, "changed": 0, "aboveFive": 0, "mean": 0.02, "max": 0.06},
            "restricted": {"contests": 2, "changed": 1, "aboveFive": 1, "mean": 5.02, "max": 9.02}}
        scores = audit.institution_metrics(row)
        self.assertEqual(scores["beforeElection.restricted.changed"], 1)
        self.assertEqual(scores["beforeElection.competitive.contests"], 3)
        self.assertEqual(scores["certification.competitive.months"], 90)
        for total in (0, 2, -1):
            with self.subTest(outside=total), self.assertRaises(ValueError):
                record["atElection"]["outsideContest"] = total
                audit.institution_metrics(row)

    def test_mandate_audit_keeps_months_apart_from_three_year_outcomes(self):
        scores = audit.institution_metrics(self.mandate_row())
        self.assertEqual(scores["stage.protests"], 3)
        self.assertEqual(scores["afterThreeYears.provisional"], 1)
        self.assertEqual(scores["afterThreeYears.junta"], 0)
        self.assertEqual(scores["certification.competitive.changed"], 2)
        self.assertIsNone(scores["certification.restricted.mean"])
        self.assertNotIn("stage.protests", audit.institution_metrics(self.institution_row()))

    def test_transition_mandate_separates_legal_waiting_from_protests(self):
        row = self.mandate_row()
        stages = row["institutions"]["participation"]["suspended"]
        stages.update(protests=1, mandate=2)
        scores = audit.institution_metrics(row)
        self.assertEqual(scores["stage.mandate"], 2)
        self.assertEqual(scores["stage.protests"], 1)
        stages["mandate"] += 1
        with self.assertRaises(ValueError):
            audit.institution_metrics(row)

    def test_mandate_ledger_rejects_lost_months_or_impossible_gains(self):
        for section, key, wrong in (("competitive", "changed", 91), ("competitive", "months", 89),
                                    ("competitive", "max", 1.0), ("restricted", "mean", 0.0),
                                    ("suspended", "protests", -1), ("suspended", "unknown", 0),
                                    ("afterRevolution", "Provisional government", 0)):
            with self.subTest(section=section, key=key, wrong=wrong):
                row = self.mandate_row()
                row["institutions"]["participation"][section][key] = wrong
                with self.assertRaises(ValueError):
                    audit.institution_metrics(row)

    def test_founding_mandates_account_for_each_charter_and_incomplete_terms(self):
        row = self.institution_row()
        self.assertNotIn("founding.openings", audit.institution_metrics(row))
        report = row["institutions"]
        report["ballots"]["charterApproved"] = 6
        report["founding"] = {
            "noSettlement": 1, "continuing": 1, "openings": 4, "immediate": 0,
            "confirmed": 2, "contested": 1, "interrupted": 1, "pending": 1,
            "untilConfirmed": {"n": 2, "p10": 110, "median": 120, "p90": 130}}
        scores = audit.institution_metrics(row)
        self.assertEqual(scores["founding.openings"], 4)
        self.assertEqual(scores["founding.days.median"], 120)
        record = report["founding"]
        for key, wrong in (("continuing", 2), ("pending", -1), ("immediate", 5),
                           ("contested", 3), ("confirmed", True), ("interrupted", 2)):
            with self.subTest(key=key):
                with self.assertRaises(ValueError):
                    audit.founding_metrics({**record, key: wrong}, 6, "test")
        for bad in (None, float("nan"), -1, 150):
            with self.assertRaises(ValueError):
                audit.founding_metrics({**record, "untilConfirmed": {
                    **record["untilConfirmed"], "median": bad}}, 6, "test")
        record.update(confirmed=0, contested=0, pending=3,
                      untilConfirmed={"n": 0, "p10": None, "median": None, "p90": None})
        self.assertIsNone(audit.institution_metrics(row)["founding.days.median"])
        record["untilConfirmed"]["median"] = 0
        with self.assertRaises(ValueError):
            audit.institution_metrics(row)

    def test_agreement_separates_average_seed_distance_from_pooled_probabilities(self):
        actual = {"AAA": {2001: 0}, "BBB": {2001: 2}}
        other = {"AAA": {2001: 3}, "BBB": {2001: 1}}
        self.assertEqual(audit.agreement(actual, [actual], last=2001), (2, 1, 0, 0, 0))
        single = audit.agreement(actual, [other], last=2001)
        self.assertEqual(single, (2, 0, 2, 2 / 3, 1))
        pooled = audit.agreement(actual, [actual, other], last=2001)
        self.assertEqual(pooled, (2, .5, 1, 1 / 6, .25))
        self.assertEqual(pooled, audit.agreement(actual, [other, actual], last=2001))
        for bad in ([], [other, {}], [{"AAA": {}, "BBB": {2001: 2}}],
                    [{"AAA": {2001: True}, "BBB": {2001: 4}}]):
            with self.assertRaises(ValueError):
                audit.agreement(actual, bad, last=2001)

    def test_agreement_excludes_opening_year_and_unobserved_future(self):
        historical = {"AAA": {y: 1 for y in range(2000, 2026)}}
        trial = {"AAA": {**historical["AAA"], 2000: 0, 2026: 3}}
        self.assertEqual(audit.agreement(historical, [trial]), (25, 1, 0, 0, 0))
        with self.assertRaises(ValueError):
            audit.agreement(historical, [trial], first=2000)
        with self.assertRaises(ValueError):
            audit.agreement(historical, [trial], last=2026)
        output = StringIO()
        with redirect_stdout(output):
            audit.show_agreement({"reference": historical, 42: trial})
        self.assertIn("agreement fixed2000 2001-2025 1 25 1.0", output.getvalue())
        self.assertIn("agreement pooled 2016-2025 1 10 1.0", output.getvalue())

    def test_institution_metrics_distinguish_zeros_censoring_and_missing_observations(self):
        scores = audit.institution_metrics(self.institution_row())
        self.assertEqual(scores["events.general_election"], 0)
        self.assertEqual(scores["events.constitutional_poll"], 3)
        self.assertEqual(scores["formation.presidentialAppointments"], 3)
        self.assertEqual(scores["exceptional.lost"], 2)
        self.assertEqual(scores["exceptional.unfinished"], 1)
        self.assertIsNone(scores["negotiationDays.median"])
        with self.assertRaisesRegex(ValueError, "Rerun regime-audit"):
            audit.institution_metrics(self.series[-1])

    def test_each_country_month_carries_at_most_one_regime_and_mandates_reconcile(self):
        for section, key, value in (("exposures", "regency", 22), ("exposures", "democracy", 118),
                                    ("exposures", "constituent", 8), ("interventions", "months", {}),
                                    ("terms", "serving", 2), ("ballots", "coalition", 4), ("authorities", "other", 2),
                                    ("conflicts", "participants", 4), ("formation", "failedVotes", {"AAA": 3})):
            with self.subTest(key=key):
                row = self.institution_row()
                row["institutions"][section][key] = value
                with self.assertRaisesRegex(ValueError, "71 in 2026"):
                    audit.institution_metrics(row)

    def test_institutions_do_not_mix_end_years_or_skip_intermediate_failures(self):
        for seed, end in ((71, 2025), (72, 2026)):
            for position in range(end - 1999):
                record = self.series[position]
                source = self.institution_row()
                source["institutions"].update({key: record["institutions"][key] for key in ("on", "transitions")})
                record.update(unfinished=1, lost=2, seed=seed, institutions=source["institutions"])
            path = self.file.with_name(str(seed) + ".jsonl")
            path.write_text("\n".join(map(json.dumps, self.series[:end - 1999])), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "common end year"):
            audit.show_institutions(sorted(self.file.parent.glob("*.jsonl")), 170)
        self.series[1]["institutions"]["exposures"]["total"] = 121
        self.read()
        with self.assertRaisesRegex(ValueError, "72 in 2001"):
            audit.show_institutions([self.file], 170)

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
