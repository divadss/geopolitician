"""The offline input, build and the playable catalog must agree."""
import csv
import json
import unittest
from collections import defaultdict
from importlib import import_module

m = import_module("fiscal-opening")


class OpeningFinance(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with m.OBS.open(encoding="utf-8") as file:
            cls.rows = {r["id"]: r for r in csv.DictReader(file, delimiter="\t")}
        cls.plans = json.loads(m.CAT.read_text())

    def test_build_reproduces_every_opening_treasury(self):
        self.assertEqual(m.IDS, list(self.rows))
        self.assertEqual(m.IDS, list(self.plans))
        funding = m.research_funding(list(self.rows.values()))
        pensions = m.pension_profiles(list(self.rows.values()))
        for key, row in self.rows.items():
            with self.subTest(key=key):
                self.assertLessEqual(int(row["year"]), 2000)
                for value in row.values():
                    if "@" in value:
                        self.assertLessEqual(int(value.split("@")[1]), 2000)
                p = m.profile(row, funding[key], pensions[key])
                self.assertEqual(self.plans[key], p)
                self.assertAlmostEqual(1, sum(p["income"].values()), places=6)
                self.assertGreaterEqual(min(p["income"].values()), 0)
                if row["budgetInsurance"] != "-":
                    self.assertAlmostEqual(float(row["budgetInsurance"].split("@")[0])/100,
                                           p["income"]["insurance"], places=6)
                if row["budgetGrants"] != "-":
                    self.assertAlmostEqual(float(row["budgetGrants"].split("@")[0])/100,
                                           p["income"]["grants"], places=6)

    def test_only_approved_budget_partnerships_are_active_at_opening(self):
        agreements = {key: p['compact'] for key, p in self.plans.items() if 'compact' in p}
        self.assertEqual({'BTN', 'PLW', 'MHL', 'FSM'}, set(agreements))
        for key, p in agreements.items():
            self.assertNotEqual(key, p['donor'])
            self.assertLessEqual(p['since'], m.SCENARIO['start'])
            self.assertGreater(p['until'], m.SCENARIO['start'])
        pledge = agreements['BTN']
        self.assertEqual('IND', pledge['donor'])
        rate = m.CURRENCIES['IND']['unitsPerDollar']
        self.assertEqual(rate, pledge['donorBaseRate'])
        self.assertAlmostEqual(800, rate*pledge['operating'], places=5)
        self.assertAlmostEqual(1430.249, rate*pledge['projects'], places=5)
        self.assertAlmostEqual(5000, rate*(pledge['projects']+4*pledge['schedule'][0]['projects']), places=5)
        self.assertNotIn('donorBaseRate', agreements['PLW'])
        self.assertEqual(5, agreements['PLW']['annualDraw'])
        for key in ('MHL', 'FSM'):
            self.assertEqual('2001-10-01', agreements[key]['until'])
            self.assertEqual(24, agreements[key]['bridgeMonths'])

    def test_only_existing_mandates_and_public_assets_open_as_reserves(self):
        self.assertAlmostEqual(222400, self.plans['NOR']['portfolioUsd']*m.CURRENCIES['NOR']['unitsPerDollar'])
        self.assertAlmostEqual(570.1, self.plans['KIR']['portfolioUsd']*m.CURRENCIES['KIR']['unitsPerDollar'])
        self.assertAlmostEqual(5279.552*18073.628/24453.690, self.plans['BWA']['portfolioUsd'])
        self.assertTrue(self.plans['BWA']['includedInReserves'])
        self.assertEqual(0, self.plans['GAB']['reserve']['monthlyDraw'])
        self.assertEqual(70, self.plans['PLW']['portfolioUsd'])
        self.assertNotIn('reserve', self.plans['PLW'])
        for key in ('QAT', 'IRN', 'RUS', 'KAZ', 'BHR'):
            self.assertNotIn('reserve', self.plans[key])

    def test_social_insurance_fits_inside_the_noncentral_envelope(self):
        for key, plan in self.plans.items():
            with self.subTest(key=key):
                outside = plan.get('independentPensions', 0)*plan['pensionShare'] + plan.get('insuredHealth', 0)
                self.assertGreaterEqual(outside, 0)
                self.assertLessEqual(outside, plan['localRoom'] + 1e-7)
                if self.rows[key]['base'] == 'general':
                    self.assertEqual(0, outside)
                self.assertEqual(plan['pensionShare'] == 0, plan['beneficiaryShare'] == 0)
                self.assertGreaterEqual(plan['beneficiaryShare'], 0)
                self.assertLessEqual(plan['beneficiaryShare'], 1)
        self.assertEqual(0, self.plans['LBN']['pensionShare'])
        self.assertEqual(0, self.plans['LBN']['beneficiaryShare'])
        self.assertNotIn('independentPensions', self.plans['CZE'])
        self.assertGreater(self.plans['CZE']['insuredHealth'], 0)
        self.assertNotIn('independentPensions', self.plans['DEU'])
        self.assertGreater(self.plans['SVN']['independentPensions'], 0)
        self.assertEqual(.06127, self.plans['ESP']['pensionShare'])
        self.assertEqual(.0528, self.plans['SVK']['pensionShare'])

    def test_central_accounts_require_both_sides_in_one_sector_and_year(self):
        cash = {("KEN", 1999, "S1311B"): {"G1": 10, "G2M": 14},
                ("KEN", 2000, "S1311B"): {"G1": 11},
                ("KEN", 2000, "S1311"): {"G2M": 12}}
        main = defaultdict(dict)
        self.assertIsNone(m.matching_center("KEN", 2000, cash, main))
        cash["KEN", 2000, "S1311B"]["G2M"] = 13
        self.assertEqual((11, 13, "cash-S1311B", {}), m.matching_center("KEN", 2000, cash, main))
        cash["KEN", 2000, "S1311"].update(G1=9, G12=0)
        self.assertEqual((9, 12, "cash-S1311", {"budgetInsurance": 0}), m.matching_center("KEN", 2000, cash, main))
        cash["KEN", 2000, "S1311"].update(G2=8, G31_A=1)
        with self.assertRaises(ValueError):
            m.matching_center("KEN", 2000, cash, main)

    def test_reported_income_tax_survives_an_unallocated_breakdown(self):
        p = self.plans["KEN"]
        self.assertGreater(p["income"]["profits"], 0)
        self.assertGreater(p["income"]["earnings"], 0)
        self.assertAlmostEqual(.00001048, p["income"]["insurance"], places=7)
        self.assertEqual(0, self.plans["UGA"]["income"]["insurance"])
        self.assertGreater(self.plans["PRY"]["income"]["insurance"], 0)
        self.assertEqual(0, self.plans["OMN"]["income"]["earnings"])


if __name__ == "__main__":
    unittest.main()
