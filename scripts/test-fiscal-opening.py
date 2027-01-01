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

    def test_joint_field_shares_use_the_operators_existing_production(self):
        oil = json.loads((m.ROOT / "data/catalogs/energy-2000.json").read_text())
        claims = defaultdict(float)
        for key, plan in self.plans.items():
            for right in plan.get("sharedOil", []):
                operator = right['operator']
                self.assertNotEqual(key, operator)
                self.assertGreater(right['fraction'], 0)
                claims[operator] += right['fraction']
                self.assertLessEqual(claims[operator], 1)
        self.assertAlmostEqual(claims["SAU"] * oil["SAU"]["extraction"][0], 86.87, places=6)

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

    def test_official_loans_are_part_of_gross_debt_even_when_perimeters_differ(self):
        portfolios = [p['issues'] for p in self.plans.values() if 'issues' in p]
        self.assertEqual(114, len(portfolios))
        for p in portfolios:
            self.assertGreaterEqual(p['official'], p['concessional']-1e-8)
            self.assertLessEqual(p['official'] + p['unsettled'], 1.00000001)
            self.assertGreaterEqual(min(p['concessional'],p['unsettled']), 0)
        self.assertEqual(1, self.plans['TCD']['issues']['official'])
        self.assertAlmostEqual(3800 * 1.6 / (m.NATIONS['PRK']['openingDebtMillions'] / m.UNITS['KPW']),
                               self.plans['PRK']['issues']['unsettled'], places=7)
        self.assertAlmostEqual(.61732, self.plans['SRB']['issues']['unsettled'], places=5)
        self.assertAlmostEqual(.46523, self.plans['SYR']['issues']['unsettled'], places=5)
        self.assertAlmostEqual(19.7778173 / 1259.6894565, self.plans['BEN']['issues']['interest'])

    def test_dollar_denomination_is_inside_the_gross_stock(self):
        exposure = {k:p['issues']['dollarShare'] for k,p in self.plans.items() if 'dollarShare' in p.get('issues', {})}
        self.assertEqual(111, len(exposure))
        self.assertTrue(all(0 <= share <= 1 for share in exposure.values()))
        self.assertNotIn('SRB', exposure)
        self.assertNotIn('SYR', exposure)
        self.assertAlmostEqual(.575588, exposure['TCD'])
        self.assertAlmostEqual(.44021748, exposure['VUT'])
        for code, total in exposure.items():
            terms = self.plans[code]['issues']
            if terms['official'] > 0:
                self.assertLessEqual(terms['official'] * terms['officialDollarShare'], total + 2e-8)
        self.assertAlmostEqual(.605322, self.plans['GHA']['issues']['officialDollarShare'])
        self.assertAlmostEqual(.5182, self.plans['SDN']['issues']['officialDollarShare'])
        self.assertNotIn('officialDollarShare', self.plans['SYR']['issues'])

    def test_planned_receipts_preserve_observed_turnover_and_do_not_create_payroll_tax(self):
        plan = self.plans['PRK']
        self.assertEqual(0, plan['wageRate'])
        self.assertEqual((0, 0), (plan['standard'], plan['reduced']))
        self.assertEqual(0, plan['income']['earnings'])
        self.assertAlmostEqual(8080/20320, plan['income']['sales'], places=6)
        self.assertAlmostEqual(6290/20320, plan['income']['profits'], places=6)
        self.assertAlmostEqual((2250+180+3430)/20320, plan['income']['nonTax'], places=6)
        self.assertAlmostEqual(90/20320, plan['income']['insurance'], places=6)
        spending = .571 * 2040532/2095503
        self.assertAlmostEqual(spending, plan['spending'], places=6)
        self.assertEqual(plan['revenue'], plan['spending'])
        self.assertAlmostEqual(spending*2250/20320, plan['capital'], places=6)
        food = spending * 890 * .72 / 20405.32
        cash = plan['protection'] - food
        self.assertAlmostEqual(spending*.20, plan['health'] + plan['education'] + cash, places=5)
        self.assertAlmostEqual(spending*(.382+.074), cash + plan['civil'], places=5)
        self.assertAlmostEqual(.60*plan['civil']/spending + .42*.143, plan['publicPay'], places=5)
        self.assertAlmostEqual(1, sum(plan['income'].values()), places=6)

    def test_bilateral_loans_use_active_counterparts_and_net_of_retired_principal(self):
        portfolios = {k:p['issues']['creditors'] for k,p in self.plans.items() if 'creditors' in p.get('issues', {})}
        self.assertEqual(110, len(portfolios))
        self.assertEqual(1451, sum(map(len, portfolios.values())))
        for key, claims in portfolios.items():
            self.assertLessEqual(sum(c['share'] for c in claims), 1.00000001)
            self.assertEqual(len(claims), len({c['id'] for c in claims}))
            for claim in claims:
                self.assertIn(claim['id'], self.plans)
                self.assertNotEqual(key, claim['id'])
                self.assertGreater(claim['share'], 0)
                self.assertTrue(0 <= claim['rate'] <= .2)
        canada = next(c for c in portfolios['BEN'] if c['id'] == 'CAN')
        self.assertAlmostEqual(.363 / 1259.6894565, canada['share'], places=9)
        self.assertAlmostEqual(.013 / (.363 + .121 / 2), canada['rate'], places=7)

    def test_mineral_statements_preserve_the_cash_total_without_duplicate_taxes(self):
        plan = self.plans['BWA']
        receipts = plan['income']
        total = 14115.1
        self.assertAlmostEqual(plan['revenue'], m.local('BWA', total, 11536.5)[2] / 100)
        self.assertAlmostEqual(plan['spending'], m.local('BWA', total, 11536.5)[3] / 100)
        self.assertAlmostEqual(8367.8, plan['mineralShare'] * total, places=2)
        self.assertAlmostEqual(1973, (receipts['nonTax'] - plan['mineralShare']) * total, places=2)
        self.assertAlmostEqual(925.3, (receipts['earnings'] + receipts['profits']) * total, places=2)
        self.assertAlmostEqual(64.5, receipts['grants'] * total, places=2)
        for key in ('NAM', 'CHL', 'ZAF', 'COD'):
            entry = self.plans[key]
            self.assertGreater(entry['mineralShare'], 0)
            self.assertLessEqual(entry['mineralShare'], entry['income']['nonTax'])

    def test_central_statements_preserve_local_amounts_and_exclude_net_lending(self):
        for code, revenue, operating, capital, wages, interest, duty in [
                ('ARM', 170015, 180444, 39719, 32863, 17320, 8672),
                ('DOM', 51692, 58466 - 13760, 13760, 18133, 2741, 17211),
                ('TCD', 135400, 99900, 103300, 40000, 10300, 21800),
                ('STP', 171934, 92856, 159298, 27088, 33935 + 1143, 20676),
                # Rounded expenditure lines in the report differ by one million.
                ('VUT', 6996, 9323 - 2567, 2567, 3757, 239, 2406)]:
            with self.subTest(country=code):
                plan = self.plans[code]
                # Convert to the settlement currency at the opening parity.
                output = 100 / m.local(code, 1, 0)[2]
                spending = operating + capital
                self.assertAlmostEqual(plan['revenue'] * output, revenue, places=5)
                self.assertAlmostEqual(plan['spending'] * output, spending, places=5)
                self.assertAlmostEqual(plan['capital'], capital / output, places=6)
                self.assertAlmostEqual(plan['publicPay'], wages / spending, places=6)
                self.assertAlmostEqual(plan['interest'], interest / spending, places=6)
                self.assertAlmostEqual(plan['income']['customs'], duty / revenue, places=7)
        self.assertAlmostEqual(self.plans['ARM']['income']['profits'], 20320 / 170015, places=7)
        self.assertEqual(self.plans['ARM']['income']['insurance'], 0)

    def test_import_tax_revenue_is_not_all_tariffs_and_investments_exclude_equity(self):
        plan = self.plans['PHL']
        revenue, spending = 514762 - 4646, 648974 - 536 - 2634
        taxes = [float(v) for v in self.rows['PHL']['taxStats'].split(',')[1:]]
        duty = round(460034 * taxes[-1] / taxes[0])
        self.assertAlmostEqual(plan['income']['customs'], duty / revenue, places=6)
        self.assertAlmostEqual(plan['income']['sales'], (95006 - duty + 61678 + 78405 + 18084) / revenue, places=6)
        self.assertAlmostEqual(plan['income']['nonTax'], (54728 - 4646 - 1376 + 4226 - 3041) / revenue, places=6)
        self.assertAlmostEqual(plan['income']['grants'], 1376 / revenue, places=6)
        self.assertAlmostEqual(plan['income']['property'], 3041 / revenue, places=6)
        self.assertAlmostEqual(plan['excise'], 61678 / 202701, places=6)
        self.assertAlmostEqual(plan['capital'] / plan['spending'], (109783 - 536) / spending, places=6)
        self.assertAlmostEqual(plan['publicPay'], 225176 / spending, places=6)

    def test_sales_tax_is_net_of_vat_refunds_and_financial_sales_are_not_tax_income(self):
        plan = self.plans['BLZ']
        self.assertAlmostEqual(plan['income']['customs'], (58.8 + 39.8) / 341.5, places=6)
        self.assertAlmostEqual(plan['income']['sales'], (6.8 + 8.9 + 1.9 - 4.2 + 68.6 + 10.1) / 341.5, places=6)
        self.assertAlmostEqual(plan['income']['insurance'], .3 / 341.5, places=6)
        self.assertAlmostEqual(plan['excise'], 6.8 / 92.1, places=6)
        self.assertAlmostEqual(plan['capital'] / plan['spending'], 180.5 / 471.7, places=6)
        self.assertAlmostEqual(plan['publicPay'], .315, places=6)

    def test_project_grants_are_not_import_taxes_or_diamond_royalties(self):
        plan = self.plans['CAF']
        revenue = 60500 + 31600 + 1200
        self.assertAlmostEqual(plan['income']['grants'], (31600 + 1200) / revenue, places=6)
        self.assertAlmostEqual(plan['mineralShare'], 2600 / revenue, places=6)
        self.assertAlmostEqual(plan['income']['customs'], 6600 / revenue, places=6)
        self.assertAlmostEqual(plan['income']['earnings'] + plan['income']['profits'],
                               (5800 + 2300 + 4500) / revenue, places=6)
        self.assertAlmostEqual(plan['excise'], 1500 / 30300, places=6)
        self.assertAlmostEqual(plan['capital'] / plan['spending'], (10300 + 32300) / 105700, places=6)

    def test_commitments_keep_donor_support_and_resource_fees_separate(self):
        plan = self.plans['SLE']
        revenue = 152175 + 106107
        self.assertAlmostEqual(plan['income']['grants'], 106107 / revenue, places=6)
        self.assertAlmostEqual(plan['mineralShare'], (729 + 3 + 786) / revenue, places=6)
        self.assertAlmostEqual(plan['income']['nonTax'] - plan['mineralShare'],
                               (7859 + 1 + 2242 + 499) / revenue, places=6)
        self.assertAlmostEqual(plan['income']['customs'], 75917 / revenue, places=6)
        self.assertAlmostEqual(plan['excise'], 18974 / (18974 + 533 + 4641 + 748), places=6)
        self.assertAlmostEqual(plan['capital'] / plan['spending'], 80512 / 382344, places=6)
        self.assertAlmostEqual(plan['interest'], (50459 + 33456) / 382344, places=6)
        self.assertAlmostEqual(plan['protection'] / plan['revenue'], 7041 / revenue, places=5)

    def test_island_customs_include_other_import_charges_and_exclude_domestic_sales(self):
        plan = self.plans['TON']
        self.assertEqual(plan['firstMonth'], 7)
        self.assertAlmostEqual(plan['income']['customs'], (16.9 + 17.3) / 71.3, places=6)
        self.assertAlmostEqual(plan['income']['sales'], 7.8 / 71.3, places=6)
        self.assertAlmostEqual(plan['income']['earnings'] + plan['income']['profits'], 10.5 / 71.3, places=6)
        self.assertAlmostEqual(plan['publicPay'], 37 / 73.9, places=6)
        self.assertAlmostEqual(plan['capital'] / plan['spending'], 3.3 / 73.9, places=6)
        self.assertAlmostEqual(plan['protection'] / plan['revenue'], 3.2 / 71.3, places=5)

    def test_oil_dividends_and_enterprise_finance_do_not_recur_in_ordinary_payments(self):
        plan = self.plans['SYR']
        output = 904622
        self.assertAlmostEqual(plan['revenue'] * output, 245574, places=4)
        self.assertAlmostEqual(plan['spending'] * output, 239906 - 56000, places=4)
        self.assertAlmostEqual(plan['capital'], (94895-56000) / output, places=6)
        self.assertAlmostEqual(plan['resourceShare'], (50503 + 31108 + 26777 + 3097) / 245574, places=6)
        self.assertAlmostEqual(plan['income']['profits'], (36212 + 262) / 245574, places=6)
        self.assertAlmostEqual(plan['income']['earnings'], 6161 / 245574, places=6)
        self.assertAlmostEqual(plan['income']['property'], (1277 + 1152 + 2096) / 245574, places=6)
        self.assertAlmostEqual(plan['excise'], 12557 / (12557 + 1318 + 7750), places=6)
        self.assertAlmostEqual(plan['publicPay'], (35335 + .42 * 49916) / 183906, places=6)

    def test_domestic_prices_keep_enterprises_and_financing_outside_the_budget(self):
        plan = self.plans['MMR']
        output = 2552732.5
        revenue = 134538.9 - 149.6 - 78.5
        self.assertAlmostEqual(plan['revenue'] * output, revenue, places=4)
        self.assertAlmostEqual(plan['spending'] * output, 221014.8 - 184.4, places=4)
        self.assertAlmostEqual(plan['capital'], 87053.5 / output, places=6)
        self.assertAlmostEqual(plan['interest'], 24474.6 / 220830.4, places=6)
        self.assertAlmostEqual(plan['localRoom'], 58.6 / output, places=6)
        self.assertAlmostEqual(plan['income']['nonTax'], (16942.5 + 41144.1 + 256.1) / revenue, places=6)
        self.assertAlmostEqual(plan['income']['customs'], (5157.3 + 329.4) / revenue, places=6)
        self.assertAlmostEqual(plan['income']['sales'], (42408.4 - 329.4) / revenue, places=6)
        self.assertAlmostEqual(plan['excise'], 285.4 / 42079, places=6)
        self.assertAlmostEqual(plan['income']['profits'] + plan['income']['earnings'], 26138.9 / revenue, places=6)

    def test_authority_uses_the_voted_net_budget_and_a_single_income_tax_total(self):
        plan = self.plans['PSX']
        revenue, spending = m.local('PSX', 4068, 3968 + 100)[2:]
        self.assertAlmostEqual(plan['revenue'], revenue / 100, places=10)
        self.assertAlmostEqual(plan['spending'], spending / 100, places=10)
        self.assertAlmostEqual(plan['publicPay'], 2371 / 4068, places=6)
        self.assertEqual(0, plan['income']['grants'])
        self.assertGreater(plan['income']['profits'], 0)
        self.assertAlmostEqual(plan['income']['profits'] + plan['income']['earnings'], (310 + 26) / 4093, places=6)
        self.assertAlmostEqual(plan['income']['insurance'], 83 / 4093, places=7)
        self.assertAlmostEqual(plan['income']['customs'], 150 / 4093, places=7)

    def test_public_consumption_keeps_staff_costs_and_the_consolidated_perimeter(self):
        for key, amount in [('STP', 27088 + 10540), ('FSM', 119.7)]:
            self.assertAlmostEqual(self.plans[key]['civil'], m.local(key, amount, 0)[2]/100, places=6)
        for key, share in [('DOM', .08720351), ('TCD', .07718263)]:
            self.assertAlmostEqual(self.plans[key]['civil'], share, places=6)

    def test_identified_capital_lines_survive_the_limit_for_sector_estimates(self):
        for key, amount in [('KIR', 25.5), ('BTN', 4424.273), ('STP', 159298)]:
            plan = self.plans[key]
            self.assertTrue(plan['hasCapitalLine'])
            self.assertGreater(plan['capital'], .15)
            self.assertAlmostEqual(plan['capital'], m.local(key, 0, amount)[3]/100, places=10)
        self.assertNotIn('hasCapitalLine', self.plans['SDN'])
        self.assertLessEqual(self.plans['SDN']['capital'], .15)
        self.assertEqual(0, self.plans['TUV']['capital'])
        self.assertAlmostEqual(96657 / 171934, self.plans['STP']['income']['grants'])
        self.assertAlmostEqual(4889 / 171934, self.plans['STP']['concession']['share'])

    def test_federal_accounts_do_not_collect_member_state_grants(self):
        for code, revenue, outlays, grants in [('FSM', 39.7,51.3,18.8),('MHL',74.1,65.1,49.7),('PLW',61.1,79.6,32.1)]:
            cash = self.plans[code]
            output = 12 * sum(r["monthlyOutputMillions"] for r in m.NATIONS[code]['regions'])
            self.assertAlmostEqual(revenue, cash['revenue'] * output)
            self.assertAlmostEqual(outlays, cash['spending'] * output)
            self.assertAlmostEqual(grants, cash['income']['grants'] * revenue, places=5)
        pact = self.plans['FSM']['compact']
        self.assertAlmostEqual(11.7, pact['operating'] + pact['projects'])
        self.assertAlmostEqual(79.3, 11.7 + sum(pact['regional'].values()))
        self.assertAlmostEqual(31.7, self.plans['FSM']['localRoom'] * 10000 / m.local('FSM',100,0)[2], places=4)

    def test_concessions_use_recurring_receipts_and_keep_grants_separate(self):
        for key, amount in [('KIR',31.2), ('MDV',426.5), ('MRT',11455.114093), ('TUV',9.480076)]:
            p = self.plans[key]
            self.assertLessEqual(p['concession']['share'], p['income']['nonTax'])
            self.assertAlmostEqual(amount / m.STATEMENTS[key]['revenue'], p['concession']['share'])
            self.assertEqual('budget', self.rows[key]['base'])
            self.assertEqual('2000', self.rows[key]['year'])
        self.assertAlmostEqual(47.949286-24.864175-4.2, m.STATEMENTS['TUV']['revenue'], places=5)
        self.assertEqual(0, self.plans['TUV']['interest'])
        self.assertEqual(0, self.plans['TUV']['capital'])
        self.assertFalse(self.plans['MDV']['concession']['fleets'])
        self.assertEqual(3, len(self.plans['TUV']['concession']['fleets']))

    def test_federal_contributions_are_included_once_and_not_imputed_to_ordinary_taxes(self):
        federal = self.plans['ARG']
        revenue, spending = m.local('ARG', 55813, 53130 + 9656)[2:]
        self.assertAlmostEqual(federal['revenue'], revenue / 100, places=10)
        self.assertAlmostEqual(federal['spending'], spending / 100, places=10)
        self.assertAlmostEqual(federal['income']['insurance'], 10684 / 55813, places=7)
        self.assertAlmostEqual(federal['interest'], 9656 / 62786, places=6)
        self.assertAlmostEqual(federal['localRoom'], m.local('ARG', 32535 - 18041, 0)[2]/100, places=6)
        plan = self.plans['BRA']
        self.assertAlmostEqual(plan['income']['insurance'], 55717 / 236516, places=7)
        self.assertAlmostEqual(plan['income']['nonTax'], 19864 / 236516, places=7)
        self.assertAlmostEqual(plan['interest'], 45447 / (214904 + 477 + 45447), places=6)
        self.assertEqual(self.plans['MWI']['income']['insurance'], 0)
        self.assertEqual(self.plans['MWI']['firstMonth'], 7)
        self.assertAlmostEqual(self.plans['MWI']['income']['grants'], 6296 / 22104, places=7)
        self.assertEqual(self.plans['MRT']['income']['grants'], 0)
        self.assertLess(self.plans['MRT']['concession']['share'], 16400 / 57900)

    def test_ordinary_accounts_exclude_equity_sales_and_the_nonretirement_roll(self):
        plan = self.plans['HRV']
        receipts, outlays = m.local('HRV', 47030.109723 - 8200 - 266.610723,
                                     48300 - 989.794071 + 400 - 266.610723)[2:]
        self.assertAlmostEqual(plan['revenue'], receipts / 100, places=10)
        self.assertAlmostEqual(plan['spending'], outlays / 100, places=10)
        self.assertAlmostEqual(plan['income']['profits'], 2015.342 / 38563.499, places=7)
        self.assertEqual(0, plan['income']['insurance'])
        self.assertGreater(plan['independentPensions'], 0)
        self.assertGreater(plan['insuredHealth'], 0)
        self.assertEqual(plan['retirement'], dict(men=61, women=56, schedule=[dict(year=2008, men=65, women=60)]))
        opening = next(p for p in m.SCENARIO['pensions'] if p['countryId'] == 'HRV')
        # Use the old-age column directly. The printed total and the sum
        # of all three categories in the 1999 table differ by 3,300.
        self.assertEqual(opening['openingBeneficiaries'], 539438)
        self.assertNotEqual(opening['openingBeneficiaries'], 1017801)
        self.assertAlmostEqual(opening['annualSpendingMillions'], 539438 * 12 * 1592.6 / 1e6)

    def test_nonfinancial_accounts_use_the_currency_and_period_of_the_statement(self):
        for key, factor, total, spending in [('AND', 166.386, 39196.852986 - 102 - 2827.669419, 39196.852986 - 2),
                                              ('MCO', 6.55957, 3686.51, 2659.72139 + 1306.995)]:
            plan = self.plans[key]
            scenario_output = sum(r['monthlyOutputMillions'] for r in m.NATIONS[key]['regions']) * 12
            self.assertAlmostEqual(plan['revenue'] * scenario_output * factor, total, places=5)
            self.assertAlmostEqual(plan['spending'] * scenario_output * factor, spending, places=5)
        self.assertEqual(self.plans['ZWE']['firstMonth'], 1)
        self.assertEqual(self.plans['COK']['firstMonth'], 7)
        self.assertEqual(self.plans['SMR']['revenue'], .269)
        self.assertEqual(self.plans['SMR']['spending'], .297)
        self.assertAlmostEqual(self.plans['CUB']['income']['insurance'], 2151.23 / 14915.2, places=7)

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
        self.assertEqual(141.1, self.plans['PLW']['portfolioUsd'])
        self.assertNotIn('reserve', self.plans['PLW'])
        for key in ('QAT', 'IRN', 'RUS', 'KAZ', 'BHR'):
            self.assertNotIn('reserve', self.plans[key])

    def test_mineral_proceeds_and_reserved_surplus_are_not_an_additional_purchase(self):
        plan = self.plans['BHR']
        revenue, spending = m.local('BHR', 1047.3, 664.1 + 122.9)[2:]
        self.assertAlmostEqual(plan['revenue'], revenue / 100, places=10)
        self.assertAlmostEqual(plan['spending'], spending / 100, places=10)
        self.assertAlmostEqual(plan['publicPay'], 396.4 / 787, places=6)
        self.assertAlmostEqual(plan['capital'], m.local('BHR', 0, 122.9)[3] / 100, places=9)
        self.assertAlmostEqual(plan['resourceShare'], 764.6 / 1047.3, places=6)
        self.assertAlmostEqual(plan['income']['nonTax'], (764.6 + 95.4 + 40.3 + .3 + 13.2 + 56.9) / 1047.3, places=6)
        self.assertAlmostEqual(plan['income']['customs'], 55.8 / 1047.3, places=6)
        self.assertAlmostEqual(plan['income']['sales'], 2 / 1047.3, places=6)
        self.assertEqual(0, plan['income']['profits'])
        self.assertAlmostEqual(plan['income']['grants'], 18.8 / 1047.3, places=6)
        self.assertEqual(0, plan['income']['earnings'])

    def test_partial_roll_replaces_overlapping_estimates_and_protects_recorded_payments(self):
        plan = self.plans['BHR']
        regions = m.NATIONS['BHR']['regions']
        recipients = plan['beneficiaryShare']*sum(r['population'] for r in regions)
        amount = plan['pensionShare']*sum(r['monthlyOutputMillions'] for r in regions)*12
        self.assertGreaterEqual(round(recipients), 8575)
        self.assertGreaterEqual(round(amount, 4), 8575*310*12/1e6)
        self.assertEqual((.02, .03), m.pension_minimum(.015, None, .5, (20, 3), 1000, 100))
        self.assertEqual((.04, .04), m.pension_minimum(.04, None, .5, (20, 3), 1000, 100))
        self.assertEqual((.04, .05), m.pension_minimum(.04, .05, .5, (20, 3), 1000, 100))
        record = dict(id='CZE', currency='CZK', recipients='1000', monthlyAward='5000', year='1999')
        self.assertEqual((1000, 60), m.pension_registers([record])['CZE'])
        for bad in ([record, record], [dict(record, currency='USD')], [dict(record, year=2001)],
                    [dict(record, recipients=0)], [dict(record, monthlyAward='nan')]):
            with self.assertRaises(ValueError):
                m.pension_registers(bad)

    def test_existing_pension_schemes_use_normal_age_without_scheduling_future_reforms(self):
        for codes, ages in [('BHR JOR OMN PRK', (60, 55)), ('GEO', (65, 60)), ('KWT', (50, 50)),
                            ('MHL', (55, 55)), ('FSM PLW PHL', (60, 60)), ('TKM', (62, 57))]:
            for code in codes.split():
                with self.subTest(code=code):
                    self.assertEqual(self.plans[code]['retirement'], dict(men=ages[0], women=ages[1]))
                    self.assertTrue(self.rows[code]['men'].endswith('@2000'))
                    self.assertTrue(self.rows[code]['women'].endswith('@2000'))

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
