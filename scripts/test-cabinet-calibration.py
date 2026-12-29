import json
import tempfile
import unittest
from datetime import date, timedelta
from importlib import import_module
from pathlib import Path

audit = import_module("cabinet-calibration")


class CabinetCalibration(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.file = Path(directory.name) / "terms.jsonl"
        self.poll = dict(Country="XYZ", Date="2000-12-10")
        self.cabinet = dict(Country="XYZ", Poll="2000-12-10", Start="2001-01-03",
                            Parties=2, Seats=50, Total=100, Caretaker=False)
        self.terms = [self.cabinet]
        self.series = [dict(seed=21, year=year, institutions=dict(
            on=f"{year}-12-31", cabinetYear=dict(
                polls=[self.poll] if year == 2000 else [], appointments=self.terms if year == 2001 else [])))
            for year in (2000, 2001)]

    def summarize(self, copies=1):
        self.file.write_text("\n".join(map(json.dumps, self.series)), encoding="utf-8")
        return audit.summarize(audit.simulated([self.file] * copies, {"XYZ"}, 2001)[21], 2001)

    def test_alternation_requires_paired_regular_governments(self):
        series = [obj["institutions"]["cabinetYear"] for obj in self.series]
        self.summarize()
        with self.assertRaisesRegex(ValueError, "leaderChanges"):
            audit.simulated([self.file], {"XYZ"}, 2001, alternation={})
        series[0]["leaderChanges"] = {}
        series[1]["leaderChanges"] = {"XYZ": True, "ZZZ": False}
        self.summarize()
        output = {}
        audit.simulated([self.file], {"XYZ"}, 2001, alternation=output)
        self.assertEqual(output, {21: {("XYZ", 2001): True}})
        expected = {("XYZ", 2001): False, ("NOP", 2001): True}
        rows = list(audit.alternation_summary(expected, output[21], 2001))
        self.assertEqual(rows, [("all", 1, 2, 0, 1, 0, 1), ("2001-2001", 1, 2, 0, 1, 0, 1)])
        series[1]["leaderChanges"]["XYZ"] = "false"
        self.summarize()
        with self.assertRaisesRegex(ValueError, "leaderChanges"):
            audit.simulated([self.file], {"XYZ"}, 2001, alternation={})

    def test_alternation_extract_uses_pre_panel_incumbent_without_names_or_interim_offices(self):
        raw = self.file.with_suffix(".csv")
        result = self.file.with_name("switches.csv")
        raw.write_text("country_name_short,start_date,caretaker,prime_minister,cabinet_party,party_id\n"
                       "XYZ,1998-06-07,0,1,1,first\n"
                       "XYZ,2001-01-03,0,0,1,partner\n"
                       "XYZ,2001-08-03,1,1,1,temporary\n"
                       "XYZ,2002-03-05,0,1,1,second\n"
                       "XYZ,2003-01-22,0,1,1,first\n"
                       "XYZ,2003-12-31,0,1,1,second\n", encoding="utf-8")
        audit.extract_alternation(raw, {"XYZ"}, result)
        self.assertNotIn("second", result.read_text(encoding="utf-8"))
        self.assertEqual(audit.alternation_reference(result, {"XYZ"}, 2003),
                         {("XYZ", 2001): False, ("XYZ", 2002): True, ("XYZ", 2003): False})
        with self.assertRaisesRegex(ValueError, "Incomplete country"):
            audit.alternation_reference(result, {"XYZ", "NOP"}, 2003)
        with self.assertRaisesRegex(ValueError, "opening government"):
            audit.extract_alternation(raw, {"NOP"}, result)

    def test_alternation_controls_match_the_same_fixed_panel(self):
        countries = {key[0] for key in audit.observed(audit.REFERENCE)}
        changes = audit.alternation_reference(audit.ALTERNATION, countries, 2022)
        self.assertEqual((len(changes), sum(changes.values())), (770, 125))
        self.assertEqual([row[3] for row in audit.alternation_summary(changes, changes, 2022)],
                         [125, 30, 29, 31, 23, 12])

    def test_prolonged_outgoing_cabinet_counted_only_after_three_calendar_months(self):
        outgoing = dict(self.cabinet, Start=self.poll["Date"], Caretaker=True, Continuation=True)
        self.series[0]["institutions"]["cabinetYear"]["appointments"] = [outgoing]
        self.cabinet["Start"] = "2001-03-10"
        self.assertEqual(self.summarize()["caretaker"], 0)
        self.cabinet["Start"] = "2001-03-11"
        result = self.summarize()
        self.assertEqual((result["caretaker"], result["medianWait"]), (1, 91))
        self.assertEqual(audit.three_months(date(1999, 11, 30)), date(2000, 2, 29))
        self.assertEqual(audit.three_months(date(2000, 11, 30)), date(2001, 2, 28))

    def test_continuation_can_span_a_second_election_and_an_incomplete_window(self):
        earlier = dict(self.cabinet, Start="2001-03-01", Caretaker=True, Continuation=True)
        self.series[1]["institutions"]["cabinetYear"]["polls"].append(dict(self.poll, Date="2001-04-04"))
        self.terms.extend([earlier, dict(self.cabinet, Poll="2001-04-04", Start="2001-07-04")])
        self.assertEqual(self.summarize()["caretaker"], 1)
        self.terms.append(dict(earlier, Poll="2001-04-04", Start="2001-10-01"))
        self.assertEqual(self.summarize()["caretaker"], 1)

    def test_short_independent_cabinet_is_an_appointment(self):
        self.terms.insert(0, dict(self.cabinet, Start="2001-01-01", Caretaker=True, Parties=0, Seats=0))
        self.assertEqual(self.summarize()["caretaker"], 1)

    def test_reference_is_reproducible_without_party_names(self):
        data = audit.observed(audit.REFERENCE)
        self.assertEqual(audit.summarize(data),
                         dict(countries=35, polls=228, intervals=193, short=34, regular=368,
                              caretaker=50, changes=150, coalitions=292, minorities=111,
                              linked=218, medianWait=31, p90Wait=76.6, completed=334, medianDays=609))
        self.assertEqual(tuple(next(audit.rows(audit.REFERENCE))), audit.FIELDS)

    def test_election_before_new_year_and_half_of_all_seats(self):
        result = self.summarize()
        self.assertEqual((result["linked"], result["medianWait"], result["minorities"]), (1, 24, 1))
        self.assertEqual(result["completed"], 0)
        self.assertIsNone(result["medianDays"])

    def test_temporary_cabinet_ends_the_previous_term_but_does_not_add_a_regular_term(self):
        self.terms.extend([dict(self.cabinet, Start="2001-01-13", Caretaker=True, Seats=0, Parties=0),
                           dict(self.cabinet, Start="2001-02-01", Seats=52, Parties=1)])
        result = self.summarize()
        self.assertEqual((result["completed"], result["medianDays"], result["changes"]), (1, 10, 1))
        self.assertEqual((result["regular"], result["coalitions"], result["caretaker"]), (2, 1, 1))

    def test_vote_without_a_regular_successor_is_retained_and_short_intervals_are_separate(self):
        self.series[1]["institutions"]["cabinetYear"]["polls"].append(dict(self.poll, Date="2001-11-25"))
        result = self.summarize()
        self.assertEqual((result["polls"], result["linked"], result["short"]), (2, 1, 1))

    def test_dates_are_checked_against_chamber_and_year(self):
        self.cabinet["Poll"] = "2001-01-02"
        with self.assertRaisesRegex(ValueError, "Unmatched appointment"):
            self.summarize()
        self.cabinet["Poll"] = "2000-12-10"
        self.series[1]["institutions"]["on"] = "2001-12-01"
        with self.assertRaisesRegex(ValueError, "Incomplete year"):
            self.summarize()

    def test_panel_is_unique_and_contiguous_per_seed(self):
        with self.assertRaisesRegex(ValueError, "Duplicate seed"):
            self.summarize(2)
        self.series.pop()
        with self.assertRaisesRegex(ValueError, "Incomplete annual"):
            self.summarize()

    def test_no_double_counting_or_out_of_range_seats(self):
        self.terms.append(dict(self.cabinet))
        with self.assertRaisesRegex(ValueError, "Overlapping"):
            self.summarize()
        self.terms.pop()
        self.cabinet["Seats"] = 101
        with self.assertRaisesRegex(ValueError, "Invalid government"):
            self.summarize()

    def test_election_runs_include_polls_without_cabinets_and_reset_over_long_terms(self):
        dates = [date(year, 1, 1) for year in (2000, 2001, 2002, 2006, 2007, 2008, 2009)]
        panel = {("XYZ", day): [] for day in reversed(dates)}
        panel["XYZ", dates[0]] = [(dates[0], 1, 33, 100, 1)]
        rows = audit.by_country(panel, {"XYZ", "NOP"}, 2008)
        self.assertEqual(rows["XYZ"], dict(polls=6, short=4, longestRun=2, regular=0, caretaker=1,
                                           changes=0, coalitions=0, minorities=0))
        self.assertTrue(all(value == 0 for value in rows["NOP"].values()))
        self.assertEqual(audit.by_country(panel, {"XYZ"})["XYZ"]["longestRun"], 3)
        with self.assertRaisesRegex(ValueError, "requires elections and governments"):
            audit.summarize(panel)

    def test_country_runs_use_the_same_strict_duration_boundary_as_the_overall_panel(self):
        day = date(2000, 3, 1)
        panel = {("XYZ", day): [(day, 1, 55, 100, 0)], ("XYZ", day + timedelta(days=912)): [],
                 ("XYZ", day + timedelta(days=1825)): [], ("ABC", day): []}
        rows = audit.by_country(panel, {"ABC", "XYZ"})
        self.assertEqual(rows["XYZ"]["longestRun"], 1)
        self.assertEqual(rows["ABC"]["longestRun"], 0)
        for key in ("polls", "short", "regular", "caretaker", "changes", "coalitions", "minorities"):
            self.assertEqual(sum(r[key] for r in rows.values()), audit.summarize(panel)[key])

    def test_end_of_window_does_not_use_future_appointments(self):
        panel = {("XYZ", date(2000, 12, 10)): [(date(2001, 1, 3), 2, 50, 100, 0),
                                                 (date(2002, 1, 1), 1, 60, 100, 0)]}
        self.assertEqual(audit.summarize(panel, 2001)["completed"], 0)


if __name__ == "__main__":
    unittest.main()
