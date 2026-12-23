"""Offline checks for the national capacity section of the daily-world audit."""
from importlib import import_module
import unittest

audit = import_module("world-war-calibration")


def sample():
    def country(code, abroad, volunteers, trainees):
        ledger = dict(On="2000-02-01", Target={"Fuel": 10}, Stock={"Fuel": 4},
                      Production={"Fuel": 2}, Used={"Fuel": 3}, Pilots=.8, Alert=1,
                      PilotPipeline=.2, Courses=[dict(Share=.2)], ReserveKits=10, RestrictedKits=0,
                      PersonnelAbroad=abroad, Volunteers=volunteers, InTraining=trainees)
        return dict(CountryId=code, Sustainment=ledger, Approaches=dict(Ports=[dict(Lost=4, MerchantTons=5)]))
    mission = dict(Donor="C", Recipient="A", Volunteers=10, Delivered=True, Trainees=50)
    return dict(a="A", b="B", Strategy=None, through="2000-02-01", assistance=dict(Missions=[mission]),
                warCapacity=[country("A", 0, 10, 50), country("B", 0, 0, 0), country("C", 10, 0, 0)])


class CapacityTests(unittest.TestCase):
    def test_outside_donor_is_checked_but_not_added_to_war(self):
        data = sample()
        self.assertEqual(len(audit.verify_capacity(data)), 2)
        data["warCapacity"][2]["Sustainment"]["PersonnelAbroad"] = 0
        with self.assertRaisesRegex(ValueError, "personnel"):
            audit.verify_capacity(data)

    def test_undelivered_mission_cannot_supply_volunteers(self):
        data = sample()
        data["assistance"]["Missions"][0]["Delivered"] = False
        with self.assertRaisesRegex(ValueError, "personnel"):
            audit.verify_capacity(data)
        data["warCapacity"][0]["Sustainment"]["Volunteers"] = 0
        audit.verify_capacity(data)

    def test_magazines_and_personnel(self):
        data = sample()
        book = data["warCapacity"][0]["Sustainment"]
        book["Stock"]["Shells"] = 6
        book["Used"]["Shells"] = 1
        day = dict(Magazine=dict(Tank=3, Tube=2, Rocket=1), Expended=dict(Tank=1, Tube=0, Rocket=0),
                   Deployed=12, Engaged=5, Orders=[])
        book["Capacity"] = day
        audit.verify_capacity(data)
        for bad in (dict(Engaged=13), dict(Magazine=dict(Tank=3, Tube=2, Rocket=2)),
                    dict(Orders=[dict(Due=book["On"], Units=2)])):
            book["Capacity"] = day | bad
            with self.assertRaises(ValueError):
                audit.verify_capacity(data)

    def test_stock_and_courses(self):
        for key, value in (("Stock", {"Fuel": 11}), ("Used", {"Fuel": -1}),
                           ("Production", {"Fuel": -1}), ("Courses", []), ("On", "2000-01-31")):
            with self.subTest(key=key):
                data = sample()
                data["warCapacity"][0]["Sustainment"][key] = value
                with self.assertRaises(ValueError):
                    audit.verify_capacity(data)

    def test_missing_participant_and_merchant_overcount(self):
        data = sample()
        data["warCapacity"][0]["Approaches"]["Ports"][0]["Lost"] = 6
        with self.assertRaisesRegex(ValueError, "shipping"):
            audit.verify_capacity(data)
        data["warCapacity"].pop(0)
        with self.assertRaisesRegex(ValueError, "principal"):
            audit.verify_capacity(data)


if __name__ == "__main__":
    unittest.main()
