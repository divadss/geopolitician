"""Offline regression checks for the war and technology matrices."""
from importlib import import_module
import unittest

audit = import_module("air-campaign-calibration")


def sample():
    return dict(a="ISR", b="IRN", seed=17, through="2000-06-29", PeaceOn=None, airYear=2000, days=180,
                ServiceDeaths=0, CivilDeaths=0, Strategy=None, Agreement=None, opposedDays=0, landDays=0,
                groundDeaths=0, personDays=0, opposedPersonDays=0, interruptions={}, episodes=0,
                longestContact=0, peakDaily=0, strikeDays=1, combatDays=1, airRaids=1, navalMissiles=0,
                supply=None, reinforcements=0, firstAirlift=None, firstSealift=None, peakAirlift=0, peakSealift=0,
                airCampaign=dict(targeted=1, hits=1, directDeaths=0, equipment={}, strikeSorties=2, escorts=1,
                                 shared=0, flyingLosses=0, groundedLosses=0, platforms={"Bomber": 1},
                                 targets={"Convoy": dict(raids=1, hits=1, killed=0, vehicles=0, supplies=1.25)}))


class AirCampaignCalibration(unittest.TestCase):
    def test_paired_cases_cover_the_same_nine_wars(self):
        for series in ("wars", "technology"):
            cases = audit.cases(series)
            self.assertEqual(27, len(set(cases)))
            self.assertEqual(set(audit.WARS), {case[:2] for case in cases})
        self.assertEqual({17, 42, 73}, {c[2] for c in audit.cases("wars")})
        self.assertEqual({2000, 2010, 2025}, {c[4] for c in audit.cases("technology")})
        self.assertEqual({(a, b, 17, 1827, 2025) for a, b in audit.WARS}, set(audit.cases("modern")))

    def test_coalition_checks_transport_repeated_battles_and_national_totals(self):
        self.assertEqual([case for case in audit.cases("wars") if case[1] == "USA"], audit.cases("coalition"))
        entry = dict(MovementUsed=20, MovementCapacity=20, Date="2000-01-03",
                     country="A", operationPlan=dict(Coast="north"))
        data = dict(Strategy=dict(Members=[dict(Killed=4), dict(Killed=3)]), ServiceDeaths=7,
                    deployment=[entry, dict(entry, country="B", operationPlan=dict(Coast="south"))],
                    regions=[dict(Id="one", RegionId="north"), dict(Id="two", RegionId="north")],
                    peakFronts=1, lastGroundContact=None, airReinforcements=15, seaReinforcements=25)
        row = audit.expedition_summary(data, "example")
        self.assertEqual((1, 1, 15, 25), (row["distinct_coast_days"], row["reopened_regions"],
                                          row["air_reinforcements"], row["sea_reinforcements"]))
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            audit.expedition_summary(dict(data, regions=[data["regions"][0]] * 2), "example")
        with self.assertRaisesRegex(ValueError, "deaths"):
            audit.expedition_summary(dict(data, ServiceDeaths=6), "example")
        with self.assertRaisesRegex(ValueError, "Overbooked"):
            audit.expedition_summary(dict(data, deployment=[dict(entry, MovementUsed=21)]), "example")

    def test_separate_commands_must_not_count_the_same_battle_twice(self):
        lane = dict(Battle="one", Lane=0, Km=5, A=20, B=30, Hours=1)
        front = dict(Sections=[lane], Active=True, Km=5, Density=10)
        day = dict(Date="2000-01-03", active=2, inactive=0, opposedRegions=1, km=10, sea=[], landings=0,
                   fronts=[front, dict(front, Sections=[dict(lane, Lane=1)])])
        data = dict(opposedDays=1, regional=dict(frontDays=[day], peakActive=2, peakInactive=0,
                    peakOpposedRegions=1, simultaneousActive=1, multiRegionDays=0, peakSea=0, air=[],
                    peakLandings=0, parallelLandingDays=0))
        result = audit.regional_summary(data)
        self.assertEqual((2, 1), (result["peak_active"], result["peak_opposed_regions"]))
        day["fronts"][1] = front
        with self.assertRaisesRegex(ValueError, "repeated sector"):
            audit.regional_summary(data)
        front["Density"] = 20
        with self.assertRaisesRegex(ValueError, "density"):
            audit.regional_summary(data)

    def test_follow_up_is_limited_by_the_horizon(self):
        data = sample()
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            audit.summary(dict(data, through="2000-06-28"), True)
        row = audit.summary(dict(data, PeaceOn="2000-06-28"), True)
        self.assertEqual(179, row["elapsed_days"])
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            audit.summary(dict(data, PeaceOn="2000-06-20"), True)

    def test_air_and_ground_on_same_day_share_the_calendar(self):
        data = dict(sample(), days=1, through="2000-01-02", opposedDays=1, landDays=1, episodes=1,
                    longestContact=1, lastGroundContact="2000-01-02")
        self.assertEqual(1, audit.summary(data, True)["combat_days"])
        with self.assertRaisesRegex(ValueError, "timeline"):
            audit.summary(dict(data, combatDays=2), True)

    def test_air_only_day_must_appear_in_chronicle(self):
        data = sample()
        self.assertEqual(1, audit.summary(data, True)["combat_days"])
        with self.assertRaisesRegex(ValueError, "timeline"):
            audit.summary(dict(data, combatDays=0), True)

    def test_convoy_hit_requires_a_cargo_debit(self):
        data = sample()
        self.assertEqual(1.25, audit.summary(data, True)["convoy_tons_lost"])
        data["airCampaign"]["targets"]["Convoy"]["supplies"] = 0
        with self.assertRaisesRegex(ValueError, "cargo"):
            audit.summary(data, True)

    def test_island_contact_and_crew_losses_are_not_an_extra_campaign(self):
        crew = dict(Country="GBR", Killed=8, NavyDeaths=5, ShipsSunk=1, ShipsDamaged=2)
        data = dict(sample(), a="ARG", b="GBR", ServiceDeaths=8, Strategy={"Members": [crew]},
                    MaritimeDays=None, SeaContactDays=1)
        row = audit.summary(data, True)
        self.assertIsNone(row["maritime_days"])
        self.assertEqual((1, 5, 1, 2), (row["sea_contact_days"], row["navy_deaths"],
                                        row["ships_sunk"], row["ships_damaged"]))
        with self.assertRaisesRegex(ValueError, "maritime timeline"):
            audit.summary(dict(data, SeaContactDays=181), True)
        crew["NavyDeaths"] = 9
        with self.assertRaisesRegex(ValueError, "naval losses"):
            audit.summary(data, True)

    def test_offset_is_explicit_and_does_not_change_elapsed_time(self):
        data = sample()
        data["airCampaign"]["platforms"] = {"ArmedDrone": 1}
        with self.assertRaisesRegex(ValueError, "before"):
            audit.summary(data, True)
        row = audit.summary(dict(data, airYear=2025), True)
        self.assertEqual(1, row["armed_drone"])
        self.assertEqual(180, row["elapsed_days"])


if __name__ == "__main__":
    unittest.main()
