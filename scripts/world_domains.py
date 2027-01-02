"""Annual domain measures for audit-all. Missing observations never earn a score."""
import csv
import math
from collections import defaultdict
from functools import lru_cache
from statistics import median, quantiles

from world_domain_reference import PANEL, WDI, ENERGY, read

# Domain, physical unit or scale, and measurement. Names match the annual report.
FUELS = " ".join(f + suffix for f in ("oil", "gas", "coal", "products")
                 for suffix in ("Production", "Imports", "Exports", "Shortage"))
GROUPS = {
    "economy": "gdp annualGdp perCapita realGdp growth inflation debtUsd debt investment exports imports "
               "quote reserves unemployment productivity employment businessConfidence liquidityStress paymentArrears "
               "monthlyBalance fiscalBalance publicRevenue overdueBills "
               "annualEmployment annualPrices annualRealConsumption annualRealHouseholdIncome",
    "population": "population residents statisticalPopulation populationGrowth area density births deaths migration "
                  "birthRate deathRate migrationRate urban",
    "households": "consumption income lifeExpectancy health education electricityAccess drinkingWater inequality "
                  "livingStandard satisfaction cultureAccess sportStrength sportParticipation softPower foodShortfall waterStress pollution homicideRate",
    "politics": "politicalRights support stability crisisPressure administration corruption turnout legitimacy parties admitted "
                "elections coups failedCoups regimeChanges juntaMonths interimMonths revolutions collapses strikeMonths",
    "energy": "generation powerDemand powerUsed powerImports powerExports powerNet powerUse powerPrice independence "
              "efficiency cleanPower unserved energyPoverty energy " + FUELS,
    "defense": "militaryShare activePersonnel airPersonnel aircraft airSpending militarySpending navalSpending "
               "movementSpending logisticsSpending movingFormations fleets readiness intelligence activeSites mobilizedPersonnel",
    "conflict": "warStarts civilStarts renewals activeWars warCount borderPressure militaryLosses civilianLosses battleDeaths completedWars "
                "warDuration treaties nuclearUse nuclearStopped nuclearPartial nuclearBreaches "
                "ammunitionLost bombardments airCommitted airIntercepted",
    "diplomacy": "hostilePairs pacts sanctions tariffActions hybridExposed externalGrants",
    "regions": "regions regionOutput regionHealth regionEducation regionJobs",
    "risks": "disasters healthCrises currencyCrises creditSqueezes disruption trauma",
    "mobility": "internationalVisits incomingCommuters skilledBalance refugeesAbroad",
    "agriculture": "farmWorkers foodUnaffordable foodUnavailable foodHarvestShare foodNetImportShare foodStockMonths",
    "technology": "technologyTransfer innovation milestones chipCapacity researchShare industryKnowledge servicesKnowledge",
}
CRISIS_EVENTS = {
    "diplomacy": "diplomatic_severed diplomatic_restored payment_area",
    "economy": "assets_frozen payment_controls",
    "technology": "chip_shortage",
    "risks": "pandemic travel_controls digital_failure utility_failure cable_failure",
    "defense": "mission_escort mission_peace mission_coalition foreign_withdrawal",
    "conflict": "network_branch international_attack proclaimed_state sea_raid",
    "mobility": "border_deal",
    "agriculture": "water_treaty river_crisis",
}
for domain, names in CRISIS_EVENTS.items():
    GROUPS[domain] += " " + names
PARAMETERS = {
    "economy": "ImportResponse ExportResponse LabourMobility InputDependence ProductionResponse CashRetention "
               "InformalityResponse AdjustmentMonths CapitalWear CreditShare ManufacturingLearning",
    "population": "BirthScale MortalityScale MigrationScale UrbanizationScale UrbanFertilityGap",
    "households": "FarmExpansion FarmRationing CareImpact EducationImpact SkillRetention HealthBurdenPersistence CrimeResponse",
    "politics": "CoupRisk CoupSuccess ReformRisk ProtestResponse ElectionBias",
    "energy": "PowerEfficiencyGain ExtractionPriceResponse FieldAppraisal GridPlanning",
    "defense": "DefenseUtilization IntelligenceAdvantage",
    "conflict": "FatalityScale PeaceMomentum NationalConflictPressure",
    "diplomacy": "RegionalIncidentRisk HybridPressure BranchRisk PandemicRisk",
    "regions": "LabourMobility MigrationScale CareImpact EducationImpact",
    "risks": "CreditShare HealthBurdenPersistence PandemicRisk",
    "mobility": "MigrationScale SkillRetention",
    "agriculture": "FarmExpansion FarmRationing",
    "technology": "EducationImpact SkillRetention",
}
DOMAIN = {k: group for group, names in GROUPS.items() for k in names.split()}
RANKING = {key: key for key in """gdp annualGdp perCapita realGdp growth inflation investment exports aircraft
    airPersonnel airSpending statisticalPopulation populationGrowth area density births deaths migration employment
    education electricityAccess drinkingWater health urban inequality livingStandard satisfaction businessConfidence cultureAccess sportStrength sportParticipation softPower
    support stability crisisPressure administration corruption generation powerImports powerExports powerUse powerPrice independence
    efficiency cleanPower unserved oilProduction gasProduction coalProduction energyPoverty energy foodShortfall
    waterStress pollution monthlyBalance fiscalBalance publicRevenue overdueBills warCount borderPressure""".split()}
RANKING.update(debt="debtUsd", debtRatio="debt", population="residents")

# Tolerances used for normalization, not fitted targets. Some references are
# useful cross-checks but differ too much in scope to drive parameter selection.
BASE = dict(population=3, growth=12, unemployment=4, inflation=4, debt=15,
            imports=25, exports=25, reserves=45, quote=20, generation=15,
            consumption=20, income=20, productivity=15)
PROXY = {"activePersonnel", "battleDeaths", "politicalRights", "inequality", "investment", "powerDemand"}
SCALES = dict(BASE, birthRate=3, deathRate=2, researchShare=.8, migrationRate=5, lifeExpectancy=4, urban=5, electricityAccess=6,
              drinkingWater=6, militaryShare=1, homicideRate=4, annualGdp=25, powerNet=45,
              oilProduction=30, gasProduction=30, coalProduction=30, cleanPower=10, coups=2, failedCoups=2)
WORLD = {"coups", "failedCoups"}
REFERENCES = {**WDI, **ENERGY, "politicalRights": "V-Dem", **dict.fromkeys(WORLD, "Powell-Thyne")}
COUNTERS = set("""elections warStarts civilStarts renewals tariffActions hybridExposed disasters healthCrises
    currencyCrises creditSqueezes completedWars treaties nuclearUse nuclearStopped nuclearPartial nuclearBreaches
    ammunitionLost bombardments airCommitted airIntercepted
    coups failedCoups revolutions collapses juntaMonths interimMonths strikeMonths regimeChanges""".split())
COUNTERS.update(" ".join(CRISIS_EVENTS.values()).split())
EVENTS = sorted(k for k in COUNTERS if not k.endswith("Months") and
                k not in ("airCommitted", "airIntercepted", "ammunitionLost"))
UNITS = {}
for unit, keys in {
    "tonnes": "ammunitionLost",
    "million USD": "gdp annualGdp realGdp debtUsd exports imports reserves militarySpending airSpending navalSpending "
                   "movementSpending logisticsSpending externalGrants",
    "USD": "perCapita", "km2": "area", "people/km2": "density", "years": "lifeExpectancy", "days": "warDuration",
    "local/USD": "quote", "kWh/person": "powerUse", "kWh/USD": "efficiency", "level": "politicalRights",
    "per1000": "birthRate deathRate migrationRate", "per100000": "homicideRate",
    "index": "industryKnowledge servicesKnowledge powerPrice innovation productivity income consumption annualPrices technologyTransfer",
    "million opening USD": "annualRealConsumption annualRealHouseholdIncome",
    "million local": "paymentArrears", "months": "foodStockMonths strikeMonths interimMonths juntaMonths",
    "ratio": "foodHarvestShare foodNetImportShare",
    "%": "sportParticipation monthlyBalance fiscalBalance publicRevenue overdueBills chipCapacity researchShare growth unemployment inflation debt investment militaryShare urban inequality electricityAccess drinkingWater cleanPower",
    "fraction": "liquidityStress disruption trauma foodUnaffordable foodUnavailable pollution waterStress foodShortfall education health employment energy independence energyPoverty unserved",
    "score": "cultureAccess sportStrength softPower borderPressure support stability crisisPressure administration legitimacy turnout livingStandard satisfaction corruption "
             "businessConfidence intelligence readiness",
    "CV": "regionOutput regionHealth regionEducation regionJobs",
    "TWh": "generation powerImports powerExports powerNet powerDemand powerUsed " + FUELS,
}.items():
    UNITS.update(dict.fromkeys(keys.split(), unit))
RELATIVE = {"annualGdp", "activePersonnel", "battleDeaths", *ENERGY} - {"cleanPower"}


def registry():
    for k, group in DOMAIN.items():
        kind = ("proxy" if k in PROXY else "historical" if k in SCALES else "event" if k in EVENTS else "diagnostic")
        yield [k, group, UNITS.get(k, "count"), kind, "world-reference" if k in BASE else REFERENCES.get(k),
               SCALES.get(k), next((name for name, value in RANKING.items() if value == k), None), PARAMETERS[group]]


def write(folder, name, columns, rows):
    with (folder / (name + ".csv")).open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(columns.split())
        writer.writerows(rows)


@lru_cache(maxsize=1)
def references():
    data = {}
    for r in read(PANEL):
        pair = r.pop("id"), int(r.pop("year"))
        if pair in data or r.keys() != REFERENCES.keys():
            raise ValueError(f"Domain reference schema or duplicate {pair}")
        data[pair] = {k: float(v) for k, v in r.items() if v}
        if not all(map(math.isfinite, data[pair].values())):
            raise ValueError(f"Nonfinite reference {pair}")
    return data


def difference(key, model, observed):
    if model is None or observed is None:
        return None
    if key in RELATIVE:
        # Bounded signed percentage, with a 1 TWh floor for tiny net flows.
        floor = 1 if key in ENERGY else 1e-6
        return 200 * (model - observed) / max(floor, abs(model) + abs(observed))
    return model - observed


def interval(n, exposure):
    """Approximate Poisson limits (Byar); exact upper limit for no events."""
    if n < 0 or exposure <= 0:
        raise ValueError("Invalid event exposure")
    def bound(x, z):
        return x * (1 - 1 / (9 * x) + z / (3 * math.sqrt(x))) ** 3
    return (100 * bound(n, -1.96) / exposure if n else 0,
            100 * (bound(n + 1, 1.96) if n else -math.log(.025)) / exposure)


def ratio(numerator, denominator):
    return numerator / denominator if denominator and denominator > 0 else None


def values(c, d, previous):
    """Flows cover the settled year. Stocks and per-resident capacity use closing values."""
    code = c["id"]
    if d.get("months") != 12 or d.get("gridMonths") != 12 or d["personMonths"] <= 0:
        raise ValueError(f"{code}: incomplete year")
    pop = d["personMonths"] / 12
    start = previous["population"] if previous else c["openingPopulation"]
    v = {k: d.get(k, 0) if k in COUNTERS else d.get(k, c.get(k)) for k in DOMAIN.keys() - BASE.keys()}
    v.update(residents=c["population"], migration=c["netMigration"], annualGdp=d["nominalGdp"],
             populationGrowth=100 * (c["population"] / start - 1) if start else None,
             perCapita=ratio(d["gdp"] * 1e6, c["population"]), density=ratio(c["population"], d["area"]),
             birthRate=1000 * c["births"] / pop,
             deathRate=1000 * (c["deaths"] + d["militaryLosses"] + d["civilianLosses"]) / pop,
             migrationRate=1000 * c["netMigration"] / pop,
             homicideRate=1e5 * d["homicides"] / pop if d.get("crimeMonths") == 12 else None,
             foodShortfall=c["foodGap"], energy=c["energyCoverage"],
             powerNet=d["powerImports"] - d["powerExports"], powerUse=1e9 * d["powerUsed"] / pop,
             efficiency=ratio(1000 * d["powerUsed"], d["realGdp"]),
             cleanPower=ratio(100 * d["cleanTwh"], c["annualGenerationTwh"]),
             unserved=ratio(d["powerUnserved"], d["powerDemand"]),
             militaryShare=ratio(100 * d["militarySpending"], d["nominalGdp"]) if d.get("defenseMonths") == 12 else None,
             battleDeaths=d["militaryLosses"] + d["civilianLosses"],
             warDuration=ratio(d.get("durationDays", 0), v["completedWars"]))
    for k in ("investment", "inequality", "urban", "electricityAccess", "drinkingWater"):
        if v[k] is not None:
            v[k] *= 100
    return v


def check(code, d, v):
    for k, x in v.items():
        if x is None:
            continue
        maximum = {"fraction": 1, "score": 100}.get(UNITS.get(k), math.inf)
        if k in ("urban", "electricityAccess", "drinkingWater", "cleanPower", "inequality"):
            maximum = 100
        signed = {"powerNet", "migrationRate", "migration", "populationGrowth", "skilledBalance", "foodNetImportShare",
                  "monthlyBalance", "fiscalBalance"}
        if not math.isfinite(x) or x > maximum + 1e-6 or (x < -1e-6 and k not in signed):
            raise ValueError(f"{code}: invalid {k} {x}")
    for left, right in (("treaties", "completedWars"), ("airIntercepted", "airCommitted"), ("admitted", "parties")):
        if v[left] is not None and (v[right] is None or v[left] > v[right]):
            raise ValueError(f"{code}: {left} exceeds {right}")
    if not math.isclose(d["powerUsed"] + d["powerUnserved"], d["powerDemand"], abs_tol=1e-6):
        raise ValueError(f"{code}: electricity demand imbalance")
    if not math.isclose(v["foodShortfall"], v["foodUnaffordable"] + v["foodUnavailable"], abs_tol=1e-6):
        raise ValueError(f"{code}: food shortfall imbalance")
    if v["completedWars"] and not v["warDuration"]:
        raise ValueError(f"{code}: missing conflict duration")


def annual_events(sample, prior):
    rows = sample["domains"].values()
    exposure = sum(d.get("months", 0) for d in rows) / 12
    counts = {key: sum(d.get(key, 0) for d in rows) for key in EVENTS}
    deaths = sum(d.get("militaryLosses", 0) + d.get("civilianLosses", 0) for d in rows)
    for key, actual in (("totalConflictDeaths", deaths), ("militaryTakeovers", counts["coups"]), ("domestic", counts["civilStarts"]),
                        ("episodes", counts["warStarts"] + counts["civilStarts"])):
        if sample[key] - prior.get(key, 0) != actual:
            raise ValueError(f"{sample['date']}: inconsistent {key}")
    return exposure, counts


def observations(folder):
    yield from read(folder / "countries.csv")
    extra = folder / "domain-errors.csv"
    if extra.exists():
        yield from read(extra)


def summarize(folder):
    coverage, errors = defaultdict(lambda: [0, 0, 0, 0]), defaultdict(list)
    quality, available = defaultdict(list), defaultdict(int)
    models = defaultdict(list)
    for r in observations(folder):
        pair = int(r["year"]), r["metric"]
        code, k = r["id"], r["metric"]
        n = coverage[pair]
        n[0] += 1
        n[1] += bool(r["model"])
        n[2] += bool(r["reference"])
        if r["model"]:
            models[pair].append(float(r["model"]))
        if k in SCALES and code != "WLD":
            available[code] += bool(r["reference"])
        if r["error"]:
            n[3] += 1
            absolute = abs(float(r["error"]))
            errors[pair].append(absolute)
            if k in SCALES and code != "WLD":
                quality[code].append((absolute / SCALES[k], k, int(r["year"])))
    def typical(xs):
        return median(xs) if xs else None

    def tail(xs):
        return quantiles(xs, n=10, method="inclusive")[8] if len(xs) > 1 else typical(xs)

    write(folder, "coverage", "year metric panel model reference compared medianAbsolute p90Absolute medianModel p90Model",
          ([*pair, *n, typical(errors[pair]), tail(errors[pair]), typical(models[pair]), tail(models[pair])]
           for pair, n in sorted(coverage.items())))
    rows = []
    by_domain = []
    for code, count in sorted(available.items()):
        entries = quality[code]
        for group in GROUPS:
            items = [e for e in entries if DOMAIN[e[1]] == group]
            if items:
                by_domain.append([code, group, len(items), median(x for x, _, _ in items), *max(items)])
        rows.append([code, count, len(entries), len({k for _, k, _ in entries}),
                     median(x for x, _, _ in entries) if entries else None,
                     *max(entries, default=(None, None, None))])
    write(folder, "country-domains", "id domain compared medianScaled worstScaled metric year", by_domain)
    write(folder, "country-quality", "id available compared metrics medianScaled worstScaled metric year", rows)


def export(annual, folder):
    if not any(s.get("domains") for s in annual.values()):
        # Do not combine cached exports with an earlier report format.
        if (folder / "domain-errors.csv").exists():
            raise ValueError("Use a fresh output directory for legacy reports")
        return
    write(folder, "registry", "metric domain unit mode reference scale ranking parameters", registry())
    previous, prior = {}, {}
    cumulative, totals = defaultdict(int), defaultdict(int)
    exposure = 0
    rare, warnings = [], []
    with (folder / "domain-errors.csv").open("w", newline="") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow("id year metric model reference error unit".split())
        for year, sample in sorted(annual.items()):
            if not sample.get("domains"):
                raise ValueError(f"Missing domain audit in {year}")
            years, counts = annual_events(sample, prior)
            exposure += years
            prior = sample
            for code in sample.get("withoutTerritory", []):
                previous.pop(code, None)
            for c in sample["focus"]:
                code = c["id"]
                d = sample["domains"].get(code, {})
                v = values(c, d, previous.get(code))
                check(f"{year} {code}", d, v)
                previous[code] = c
                refs = references().get((code, year), {})
                for key in sorted(v):
                    x = v[key]
                    observed = refs.get(key)
                    unit = "symmetric%" if key in RELATIVE else "pp" if UNITS.get(key) == "%" else UNITS.get(key, "count")
                    # Coups are country events, only global totals have reference observations.
                    writer.writerow([code, year, key, x, observed, difference(key, x, observed), unit])
                    if key.startswith("region") and key != "regions" and v["regions"] > 1 and x is not None:
                        if x < 1e-6 or x > 1:
                            warnings.append([year, code, key, x, "uniform" if x < 1e-6 else "high dispersion"])
                if v["militaryShare"] is not None and v["militaryShare"] > 20:
                    warnings.append([year, code, "militaryShare", v["militaryShare"], "high defense burden"])
            for key, n in counts.items():
                cumulative[key] += n
                observed = references().get(("WLD", year), {}).get(key)
                if key in WORLD:
                    writer.writerow(["WLD", year, key, n, observed, difference(key, n, observed), "count"])
                if observed is not None:
                    totals[key] += observed
                low, high = interval(cumulative[key], exposure)
                rare.append([year, key, n, cumulative[key], exposure, 100 * cumulative[key] / exposure,
                             low, high, totals[key] if observed is not None else None, exposure < 500 or cumulative[key] < 5])
    write(folder, "rare-events", "through event annual cumulative countryYears per100 low95 high95 observed smallSample", rare)
    write(folder, "domain-warnings", "year id metric value reason", warnings)
    summarize(folder)


def error_limit(key, previous):
    return float(previous) * 1.10 + SCALES[key] * .05


def _event_regressions(points, alerts, failures):
    """Assess both outcomes of one rare event on a panel, not two copies of a singleton.

    There is one world count per outcome and year. Preserve every annual
    absolute deviation (including zeros), so opposite signs never cancel.
    A one-event change in timing or outcome can pass only if compensated
    by an improvement elsewhere. Coverage, total error and the worst year
    remain hard gates, even when the annual median is unchanged.
    """
    if not points:
        return
    old = [p[2] for p in points]
    now = [p[3] for p in points]
    for year, key, before, current in points:
        limit = error_limit(key, before)
        if current > limit:
            alerts.append([year, key, "absoluteEventError", before, current])
        if current > max(1, limit):
            failures.append(f"{year} {key} absolute event error {current:g} > {max(1, limit):g}")
    if sum(now) > sum(old):
        failures.append(f"coup attempts, total absolute error {sum(now):g} > {sum(old):g}")
    if max(now) > max(old):
        failures.append(f"coup attempts, worst annual error {max(now):g} > {max(old):g}")
    if len(points) > 1:
        for label, statistic in (("median", median), ("p90", lambda x: quantiles(x, n=10, method="inclusive")[8])):
            previous = statistic(old)
            current = statistic(now)
            if current > error_limit("coups", previous):
                failures.append(f"coup attempts, {label} absolute event error {current:g} > {error_limit('coups', previous):g}")


def regressions(folder, baseline=PANEL.with_name("world-domains-baseline.csv")):
    """Coverage and historical errors are gates. Unusual diagnostic shifts prompt review."""
    current = {(r["year"], r["metric"]): r for r in read(folder / "coverage.csv")}
    alerts, failures, event_errors = [], [], []
    for old in read(baseline):
        year, key = pair = old["year"], old["metric"]
        row = current.get(pair)
        if row is None or any(int(row[k]) < int(old[k]) for k in ("reference", "compared")):
            failures.append(f"{year} {key} coverage")
            continue
        if key in WORLD and old["medianAbsolute"] and int(old["compared"]) == 1:
            if int(row["compared"]) != 1 or not row["medianAbsolute"] or row["medianAbsolute"] != row["p90Absolute"]:
                failures.append(f"{year} {key} invalid world observation")
            else:
                event_errors.append((year, key, float(old["medianAbsolute"]), float(row["medianAbsolute"])))
        elif key in SCALES and old["medianAbsolute"]:
            for field in ("medianAbsolute", "p90Absolute"):
                limit = error_limit(key, old[field])
                if float(row[field]) > limit:
                    failures.append(f"{year} {key} {field} > {limit:.5g}")
        if int(row["model"]) < int(old["model"]):
            alerts.append([*pair, "coverage", old["model"], row["model"]])
        for field in ("medianModel", "p90Model"):
            if old[field] and row[field]:
                previous, now = float(old[field]), float(row[field])
                if abs(now - previous) > .15 * max(abs(previous), .01):
                    alerts.append([*pair, field, previous, now])
    _event_regressions(event_errors, alerts, failures)
    write(folder, "domain-drift", "year metric field previous current", alerts)
    if failures:
        raise ValueError("Domain regressions: " + ", ".join(failures))
