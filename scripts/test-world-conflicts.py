import unittest
from pathlib import Path

from world_conflicts import severity, validate, write_conflicts


class ConflictTests(unittest.TestCase):
    def setUp(self):
        self.opening = dict(dispute="test", status="war_opened", domestic=False, firstContact="2001-01-01",
                            days=1, actions="Naval, Missile", military=5, civilian=0, peakIntensity=1,
                            participants=2, peakFronts=0)
        self.ledger = dict(events=dict(war_opened=1, crisis_spreads=2, mandate_opened=3, political_crisis=4,
                                       international_crisis=5, domestic_crisis=6), episodes=[self.opening])
        self.sample = dict(date="2001-01-01", conflicts=self.ledger, episodes=1, renewals=0, expansions=2,
                           domestic=0, mandates=3, crises=15)

    def test_one_combined_contact_after_multiple_authorizations_and_fronts(self):
        totals, starts = validate(self.sample, {})
        self.assertEqual(starts["war_opened", "interstate"], 1)
        self.assertEqual(totals["crisis_spreads"], 2)
        self.assertEqual(sum(starts.values()), 1)

    def test_renewal_and_continuation_do_not_count_as_starts(self):
        self.ledger["events"]["war_renewed"] = 1
        self.ledger["episodes"].extend([
            dict(self.opening, dispute="second", status="war_renewed", domestic=True),
            dict(self.opening, dispute="third", status="ongoing", firstContact="1999-05-04")])
        self.sample.update(episodes=6, renewals=3)
        _, starts = validate(self.sample, dict(episodes=5, renewals=2))
        self.assertEqual(starts["war_renewed", "domestic"], 1)
        self.assertEqual(starts["war_opened", "domestic"], 0)

    def test_duplicate_unmatched_and_unconfirmed_contacts_fail(self):
        for rows in ([], [self.opening] * 2, [dict(self.opening, actions="None")],
                     [dict(self.opening, days=0)], [dict(self.opening, firstContact="2000-01-01")]):
            with self.subTest(rows=rows), self.assertRaises(ValueError):
                self.ledger["episodes"] = rows
                validate(self.sample, {})

    def test_next_year_contributes_to_the_same_opening_and_uses_annual_death_bands(self):
        self.opening["acute"] = False
        self.ledger.update(internationalBlocks={}, domesticBlocks={})
        continued = dict(self.opening, days=30, peakFronts=2, military=20, civilian=2, status="ongoing")
        following = dict(self.sample, date="2002-01-01",
                         conflicts=dict(self.ledger, events={}, episodes=[continued]))
        tables = {}

        def save(path, columns, records):
            tables[path.name] = [dict(zip(columns.split(), row, strict=True)) for row in records]

        write_conflicts([dict(eventSeed=42)], lambda r: {2000: self.sample, 2001: following}, Path("."), save)
        opening, = tables["conflict-openings.csv"]
        self.assertEqual(opening["contactDays"], 31)
        self.assertEqual(opening["peakAnnualDeaths"], 22)
        self.assertEqual(opening["activeYears"], 2)
        self.assertEqual(opening["military"], 25)
        self.assertEqual(opening["peakFronts"], 2)
        self.assertEqual(opening["Naval"] + opening["Missile"], 2)
        self.assertEqual(tables["conflict-scale.csv"][0]["activeYears"], 2)

    def test_bands_include_both_civilian_and_military_losses(self):
        for n, label in ((24, "0-24"), (25, "25-999"), (999, "25-999"), (1000, "1000+")):
            self.assertEqual(severity(dict(military=n - 1, civilian=1)), label)


if __name__ == "__main__":
    unittest.main()
