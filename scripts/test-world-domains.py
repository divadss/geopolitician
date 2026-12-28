"""Cross-language contract and audit checks, without a running simulator."""
import re
import tempfile
import unittest
from pathlib import Path

import world_domains as m
from world_domain_reference import ROOT, YEARS, read
from world_metrics import measure, paired, scores


class DomainTests(unittest.TestCase):
    def test_international_events_are_counted_once_and_have_no_invented_targets(self):
        names = " ".join(m.CRISIS_EVENTS.values()).split()
        self.assertEqual(len(names), len(set(names)))
        source = (ROOT / "src/WorldSim.Cli/DomainAudit.cs").read_text()
        for name in names:
            self.assertIn(name, m.EVENTS)
            self.assertNotIn(name, m.SCALES)
            self.assertEqual(source.count(f'"{name}" => "{name}"'), 1)

    def test_every_ranked_statistic_has_one_measurement_and_all_parameters_are_linked(self):
        rankings = (ROOT / "web/src/rankings.ts").read_text().split("} as const")[0]
        self.assertEqual(set(re.findall(r"^  (\w+):", rankings, re.M)), m.RANKING.keys())
        self.assertEqual(set(m.RANKING.values()) - m.DOMAIN.keys(), set())
        source = (ROOT / "src/WorldSim.Simulation/CalibrationParameters.cs").read_text()
        names = set(re.findall(r"\[nameof\((\w+)\)\]", source))
        self.assertEqual(names, set(" ".join(m.PARAMETERS.values()).split()))
        self.assertEqual(len(m.DOMAIN), sum(len(x.split()) for x in m.GROUPS.values()))
        self.assertEqual(m.SCALES.keys() | m.PROXY, m.BASE.keys() | m.REFERENCES.keys())
        self.assertEqual(set(m.SCALES) & m.PROXY, set())
        self.assertTrue(all(k in m.DOMAIN and scale > 0 for k, scale in m.SCALES.items()))
        self.assertEqual(len(list(m.registry())), len(m.DOMAIN))

    def test_historical_units_and_missing_values(self):
        refs = m.references()
        self.assertEqual(len(refs), len(YEARS) * 199)
        self.assertAlmostEqual(refs["CZE", 2004]["annualGdp"], 120147.9, delta=1)
        self.assertLess(refs["CZE", 2004]["powerNet"], 0)
        for code in ("SAH", "PSX", "KOS"):
            self.assertIn("powerNet", refs[code, 2000])
        self.assertIn("birthRate", refs["PSX", 2000])
        self.assertIn("birthRate", refs["KOS", 2000])
        self.assertNotIn("annualGdp", refs["KOS", 2000])
        self.assertEqual(sum(refs["WLD", y]["coups"] for y in YEARS), 36)
        self.assertEqual(m.difference("powerNet", 0, 0), 0)
        self.assertEqual(m.difference("migrationRate", -4, -2), -2)
        self.assertIsNone(m.difference("birthRate", 12, None))
        self.assertIsNone(m.ratio(0, 0))
        self.assertEqual(m.ratio(0, 8), 0)

    def test_rare_events_count_only_the_increment_and_zero_has_uncertainty(self):
        sample = dict(date="2001-01-01", domains={"A": dict(months=12, coups=1, warStarts=1, militaryLosses=14),
                                                 "B": dict(months=6, civilianLosses=4)},
                      episodes=1, domestic=0, militaryTakeovers=3, totalConflictDeaths=20)
        prior = dict(militaryTakeovers=2, totalConflictDeaths=2)
        years, counts = m.annual_events(sample, prior)
        self.assertEqual((years, counts["coups"], counts["nuclearUse"]), (1.5, 1, 0))
        sample["domains"]["A"].update(nuclearStopped=1, nuclearBreaches=1, ammunitionLost=8.5)
        _, updated = m.annual_events(sample, prior)
        self.assertEqual((updated["nuclearUse"], updated["nuclearStopped"], updated["nuclearBreaches"]), (0, 1, 1))
        self.assertNotIn("ammunitionLost", updated)
        self.assertEqual(m.UNITS["ammunitionLost"], "tonnes")
        self.assertAlmostEqual(m.interval(0, 100)[1], 3.688879, places=5)
        for key in ("militaryTakeovers", "totalConflictDeaths", "domestic", "episodes"):
            with self.assertRaisesRegex(ValueError, key):
                m.annual_events({**sample, key: 99}, prior)

    def test_conflict_deaths_must_match_each_january_snapshot_even_if_the_two_year_total_matches(self):
        prior = dict(totalConflictDeaths=2248, episodes=0, domestic=0, militaryTakeovers=0)
        first = dict(prior, date="2006-01-01", totalConflictDeaths=2750,
                     domains={"A": dict(months=12, militaryLosses=200, civilianLosses=302)})
        second = dict(first, date="2007-01-01", totalConflictDeaths=2817,
                      domains={"A": dict(months=12, militaryLosses=22, civilianLosses=45)})
        m.annual_events(first, prior)
        m.annual_events(second, first)
        first["domains"]["A"]["civilianLosses"] -= 2
        second["domains"]["A"]["civilianLosses"] += 2
        for sample, previous in ((first, prior), (second, first)):
            with self.assertRaisesRegex(ValueError, "totalConflictDeaths"):
                m.annual_events(sample, previous)

    def test_relationships_are_checked_separately_from_error_scores(self):
        v = dict(treaties=1, completedWars=1, airIntercepted=2, airCommitted=2, admitted=1, parties=3,
                 warDuration=180, foodShortfall=.2, foodUnavailable=.15, foodUnaffordable=.05)
        d = dict(powerDemand=5, powerUsed=4, powerUnserved=1)
        m.check("CZE", d, v)
        m.check("CZE", d, dict(v, monthlyBalance=-7.3, fiscalBalance=-1.2))
        for key in ("publicRevenue", "overdueBills"):
            with self.assertRaisesRegex(ValueError, key):
                m.check("CZE", d, {**v, key: -1})
        for k in ("treaties", "airIntercepted", "admitted", "foodShortfall"):
            with self.assertRaises(ValueError):
                m.check("CZE", d, {**v, k: 7})
        with self.assertRaisesRegex(ValueError, "electricity"):
            m.check("CZE", dict(d, powerDemand=6), v)

    def test_world_counts_use_real_annual_observations_and_keep_a_strict_error_budget(self):
        def compare(before, after):
            alerts, failures = [], []
            points = [(str(i // 2), "coups" if i % 2 == 0 else "failedCoups", a, b)
                      for i, (a, b) in enumerate(zip(before, after, strict=True))]
            m._event_regressions(points, alerts, failures)
            return alerts, failures

        previous = [0, 3, 0, 0, 0, 2, 0, 0, 0, 0]
        alerts, failures = compare(previous, [0, 3, 0, 0, 0, 1, 1, 0, 0, 0])
        self.assertFalse(failures)
        self.assertEqual(alerts, [["3", "coups", "absoluteEventError", 0, 1]])
        # A single unexplained event, an exactly offset two-event spike,
        # missing coverage and an increased tail remain detectable.
        self.assertTrue(compare(previous, [0, 3, 0, 0, 0, 2, 1, 0, 0, 0])[1])
        self.assertTrue(compare(previous, [0, 3, 0, 0, 0, 0, 2, 0, 0, 0])[1])
        self.assertTrue(compare([0], [1])[1])
        self.assertTrue(compare([0, 0, 0, 0, 3, 0], [1, 1, 0, 0, 1, 0])[1])
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            columns = "id year metric model reference error unit"
            m.write(out, "countries", columns, [])
            m.write(out, "domain-errors", columns, [["WLD", 2000, "coups", 1, 1, 0, "count"]])
            m.summarize(out)
            path = out / "old.csv"
            (out / "coverage.csv").rename(path)
            m.write(out, "domain-errors", columns, [["WLD", 2000, "coups", 1, None, None, "count"]])
            m.summarize(out)
            with self.assertRaisesRegex(ValueError, "coverage"):
                m.regressions(out, path)

    def test_new_scores_feed_optimizer_without_proxy_or_missing_observations(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            folder = out / "42"
            folder.mkdir()
            columns = "id year metric model reference error unit"
            m.write(folder, "countries", columns, [])
            rows = [["A", 2000, "birthRate", 12, 9, 3, "per1000"], ["A", 2000, "powerNet", 5, None, None, "%"],
                    ["A", 2000, "inequality", 18, 30, -12, "pp"], ["B", 2000, "birthRate", 0, None, None, "per1000"]]
            m.write(folder, "domain-errors", columns, rows)
            old = measure(out, [42])
            self.assertEqual(scores(old, 2000, 2000), {"birthRate": 1})
            m.summarize(folder)
            quality = list(read(folder / "country-quality.csv"))
            self.assertEqual([r["medianScaled"] for r in quality], ["1.0", ""])
            baseline = folder / "coverage.csv"
            m.regressions(folder, baseline)
            m.write(folder, "domain-errors", columns, rows[1:])
            with self.assertRaises(ValueError):
                paired(old, measure(out, [42]))
            path = folder / "old.csv"
            baseline.rename(path)
            changed = [["A", 2000, "birthRate", 29, 9, 20, "per1000"], *rows[1:]]
            m.write(folder, "domain-errors", columns, changed)
            m.summarize(folder)
            with self.assertRaisesRegex(ValueError, "medianAbsolute"):
                m.regressions(folder, path)
            m.write(folder, "domain-errors", columns, rows[1:])
            m.summarize(folder)
            with self.assertRaisesRegex(ValueError, "coverage"):
                m.regressions(folder, path)


if __name__ == "__main__":
    unittest.main()
