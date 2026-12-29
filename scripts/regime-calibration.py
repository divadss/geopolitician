"""Reproduce the historical inputs for World 2000 political calibration.

Run from the repository root with the OWID political-regime CSV and the
Powell & Thyne dataset from datasets/coups. Without --write this checks all
artifacts byte for byte.
"""
import argparse
import csv
import io
import json
from datetime import date
from math import isfinite
from statistics import median
from collections import Counter, defaultdict
from pathlib import Path
from typing import NamedTuple


LEVELS = ("Closed autocracy", "Electoral autocracy", "Electoral democracy", "Liberal democracy")


def legacy(rows):
    groups = defaultdict(list)
    for code, series in sorted(rows.items()):
        if 1999 not in series:
            continue
        years = 0
        while years < 20 and series.get(1998 - years) == series[1999]:
            years += 1
        shifts = sum(1 << (1999 - year) for year in range(1980, 2000)
                     if year in series and year - 1 in series and series[year] != series[year - 1])
        groups[years, shifts, series[1999]].append(code)
    lines = []
    for (years, shifts, level), codes in sorted(groups.items()):
        closing = ("Closed", "Restricted", "Electoral", "Liberal")[level]
        key = f"({years}, 0x{shifts:05X}u, {closing})"
        for start in range(0, len(codes), 7):
            cases = " or ".join(json.dumps(code) for code in codes[start:start + 7])
            lines.append(f"        {cases} => {key},")
    return """using static WorldSim.Core.RegimeState;

namespace WorldSim.Simulation;

// V-Dem v16 via OWID, 1979–1999 only. Bit 0 records a change between
// 1998 and 1999. Bit 19 compares 1979 to 1980. Gaps never imply turnover.
internal static class RegimeLegacy
{
    internal const int StartYear = 2000;
    internal static (int Years, uint Shifts, string? ClosingLevel) Before2000(string id) => id switch
    {
""" + "\n".join(lines) + """
        _ => default
    };
}
"""


def benchmark(rows):
    world = json.loads(Path("data/scenarios/00-world.json").read_text(encoding="utf-8"))
    # Montenegro and South Sudan belong to their predecessors on the opening map.
    ids = {c["id"] for c in world["countries"] if c.get("regime") in LEVELS} - {"SDS", "MNE"}
    output = io.StringIO()
    writer = csv.writer(output, lineterminator="\n")
    writer.writerow(("country", "changes", "openings", "closures", "democratizations", "autocratizations"))
    for code in sorted(ids):
        series = rows.get(code, {})
        if len(series) != 26:
            continue
        pairs = [(series[y - 1], series[y]) for y in range(2001, 2026) if series[y] != series[y - 1]]
        writer.writerow((code, len(pairs), sum(a < b for a, b in pairs), sum(a > b for a, b in pairs),
                         sum(a < 2 <= b for a, b in pairs), sum(b < 2 <= a for a, b in pairs)))
    return output.getvalue()


def identifiers():
    world = json.loads(Path("data/scenarios/00-world.json").read_text(encoding="utf-8"))
    ids = {c["name"]: c["id"] for c in world["countries"]}
    ids.update({"Gambia": "GMB", "Sao Tome and Principe": "STP", "Swaziland": "SWZ"})
    return ids


def coups(path):
    ids = identifiers()
    prior, observed = defaultdict(list), Counter()
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for record in csv.DictReader(stream):
            year = int(record["year"])
            if not 1982 <= year <= 2025:
                continue
            # The 1986 intervention in South Yemen predates the union.
            # Do not silently attribute it to a successor on the 2000 map.
            if record["country"] == "Yemen People's Republic; S. Yemen" and year < 1990:
                continue
            if record["country"] not in ids:
                raise ValueError(f"Unknown country in intervention record: {record['country']}")
            outcome = record["outcome"]
            if outcome not in ("failed", "successful"):
                raise ValueError(f"Unknown coup outcome {outcome}")
            on = date.fromisoformat(record["date"])
            if on.year != year:
                raise ValueError(f"Inconsistent date and year for {record['country']}: {on}, {year}")
            if year < 2000:
                prior[ids[record["country"]]].append((on, outcome))
            else:
                observed[outcome] += 1
    print("Coup attempts in 2000–2025:", dict(observed))

    def literal(day):
        return f"new({day.year}, {day.month}, {day.day})" if day else "null"

    lines = []
    for code, events in sorted(prior.items()):
        if len(set(on for on, _ in events)) != len(events):
            raise ValueError(f"Duplicate coup date for {code}")
        takeover = max((on for on, outcome in events if outcome == "successful"), default=None)
        latest = ", ".join(literal(on) for on, _ in sorted(events, reverse=True)[:3])
        lines.append(f'        "{code}" => ({literal(takeover)}, new({latest})),')
    return """using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CoupHistory
{
    // Powell & Thyne (2026), 1982–99 only. Keep the last actual transfer
    // of power separately from up to three recent attempts of either outcome.
    internal static (DateOnly? Takeover, InterventionHistory? Attempts) Opening(string country) => country switch
    {
""" + "\n".join(lines) + """
        _ => default
    };
}
""", observed


INTERVALS = ("recent", "recovery", "medium", "distant", "none")


PRIOR_ATTEMPTS = ("zero", "one", "multiple")


def recurrence(records, coverage, start, end, by_count=False):
    """Count events and country-months by time since the preceding attempt."""
    months, attempts, transfers = Counter(), Counter(), Counter()
    for code, observed in coverage.items():
        events = records.get(code, {})
        previous = earlier = None
        for year in range(start - (18 if by_count else 10), end + 1):
            for m in range(12):
                on = year * 12 + m
                if year >= start and year - 1 in observed:
                    age = on - previous if previous is not None else 121
                    if by_count:
                        number = int(previous is not None and on - previous <= 216)
                        number += int(earlier is not None and on - earlier <= 216)
                        group = PRIOR_ATTEMPTS[number]
                    else:
                        group = INTERVALS[sum(age > n for n in (18, 36, 72, 120))]
                    months[group] += 1
                    if on in events:
                        attempts[group] += len(events[on])
                        transfers[group] += sum(events[on])
                # Within-month events share the same starting information.
                if on in events:
                    earlier = on if len(events[on]) > 1 else previous
                    previous = on
    return {"months": months, "attempts": attempts, "transfers": transfers}


def check_recurrence(counts, expected=None, groups=INTERVALS):
    rows = []
    for group in groups:
        months, attempts, transfers = (counts[key].get(group, 0) for key in ("months", "attempts", "transfers"))
        if months < 0 or not 0 <= transfers <= attempts or attempts and not months:
            raise ValueError(f"Inconsistent intervention history in {group}")
        rows.append((group, months, attempts, transfers, round(1200 * attempts / months, 2) if months else "-"))
    if expected is not None and tuple(sum(row[i] for row in rows) for i in (1, 2, 3)) != expected:
        raise ValueError("Intervention history disagrees with event totals")
    return rows


def check_origins(report, total, successful):
    """Match disjoint actor counts to all interventions, including security forces."""
    attempts, transfers = Counter(report["attempts"]), Counter(report["transfers"])
    actors = ("Command", "Dissidents", "Security")
    if (set(attempts) - set(actors) or set(transfers) - set(actors) or
            any(not 0 <= transfers[k] <= attempts[k] for k in actors) or
            sum(attempts.values()) != total or sum(transfers.values()) != successful):
        raise ValueError("Inconsistent intervention actors")
    return [(actor, attempts[actor], transfers[actor]) for actor in actors]


INTERVENTION_FIELDS = ("countryYears", "months", "attempts", "transfers", "changes", "openings",
                       "closures", "toClosed", "fromClosed", "democratizations", "autocratizations")


def intervention_period(counts, sample, year, was, now, mask, attempts, transfers):
    """Classify a December interval once, even with repeated attempts or several takeovers."""
    kind = ("partial" if mask != 4095 else "transfer" if transfers else "failed" if attempts else "none")
    row = counts[(year - 1) // 5 * 5 + 1, sample, kind]
    row["countryYears"] += 1
    row["months"] += mask.bit_count()
    row["attempts"] += attempts
    row["transfers"] += transfers
    if was != now:
        row["changes"] += 1
        row["openings" if was < now else "closures"] += 1
        row["toClosed"] += now == 0
        row["fromClosed"] += was == 0
        row["democratizations"] += was < 2 <= now
        row["autocratizations"] += now < 2 <= was


def paired_interventions(series, panel, records, *, observed=None, breakdown=None):
    """Compare only shared country-months. Bit zero denotes January."""
    totals = [0, 0, 0]
    months = model = taken = actual = successful = 0
    affected, witnessed = set(), set()
    previous = None
    for row in series:
        year = row["year"]
        report = row["institutions"]
        annual = report.get("interventionYear", {})
        if annual.get("year") != year or set(row.get("levels", {})) != panel:
            raise ValueError(f"Incomplete intervention panel in {year}")
        masks = annual["months"]
        attempts, transfers = Counter(annual["attempts"]), Counter(annual["transfers"])
        if (set(attempts) | set(transfers) | panel) - masks.keys():
            raise ValueError(f"Unobserved country in {year}")
        for code, mask in masks.items():
            n, won = attempts[code], transfers[code]
            if (type(mask) is not int or not 1 <= mask <= 4095 or year == 2000 and mask & 1 or
                    code in panel and not mask & 2048 or type(n) is not int or type(won) is not int or
                    not 0 <= won <= n <= mask.bit_count()):
                raise ValueError(f"Invalid monthly intervention data for {code} in {year}")
            totals[0] += mask.bit_count()
            totals[1] += n
            totals[2] += won
            if code not in panel or year > 2025:
                continue
            months += mask.bit_count()
            model += n
            taken += won
            if n:
                affected.add(code)
            events = records.get(code, {})
            attempts_seen = transfers_seen = 0
            for m in range(12):
                if mask & (1 << m) and (outcomes := events.get(year * 12 + m)):
                    attempts_seen += len(outcomes)
                    transfers_seen += sum(outcomes)
            if attempts_seen:
                actual += attempts_seen
                successful += transfers_seen
                witnessed.add(code)
            if breakdown is not None and year > 2000:
                if previous is None or previous["year"] != year - 1 or observed is None:
                    raise ValueError(f"Missing comparison interval for {year}")
                intervention_period(breakdown, "model", year, previous["levels"][code],
                                    row["levels"][code], mask, n, won)
                intervention_period(breakdown, "reference", year, observed[code][year - 1],
                                    observed[code][year], mask, attempts_seen, transfers_seen)
        previous = row
        check_recurrence(report["interventions"], tuple(totals))
        if totals[0] != report["exposures"]["total"]:
            raise ValueError(f"Unmatched monthly exposure in {year}")
    return len(panel), months, model, taken, actual, successful, len(affected), len(witnessed)


def show_recurrence(path, prior, observed, audits, panel, by_period=False):
    ids = identifiers()
    coverage = {code: set(prior.get(code, {})) | set(observed.get(code, {})) for code in set(ids.values())}
    records = defaultdict(lambda: defaultdict(list))
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for record in csv.DictReader(stream):
            year = int(record["year"])
            if not 1972 <= year <= 2025:
                continue
            # A predecessor outside today's geography cannot be assigned
            # to a successor by name. This affects the warm-up only.
            if year < 1990 and record["country"] not in ids:
                continue
            day = date.fromisoformat(record["date"])
            code = ids[record["country"]]
            records[code][day.year * 12 + day.month - 1].append(record["outcome"] == "successful")
    print("sample interval months attempts successful attemptsPer100CountryYears")
    for start, end in [(1990, 1999), (2000, 2025)]:
        for data in check_recurrence(recurrence(records, coverage, start, end)):
            print(f"{start}-{end}", *data)
        events = recurrence(records, coverage, start, end, by_count=True)
        for data in check_recurrence(events, groups=PRIOR_ATTEMPTS):
            print(f"{start}-{end}", *data)
    paired, periods_by_seed = [], {}
    for seed, series in read_series(audits, len(panel), yearly=True):
        row = series[25]
        report = row.get("institutions", {})
        if "interventions" not in report:
            raise ValueError(f"Missing intervention history for {seed}. Rerun regime-audit with the current simulator.")
        events = Counter(row["events"])
        success = events["Military coup"] + events["Rival officers seized power"] + events["Security forces seized power"]
        failed = events["Coup attempt defeated"] + events["Security coup attempt defeated"]
        totals = (report["exposures"]["total"], success + failed, success)
        for data in check_recurrence(report["interventions"], totals):
            print(seed, *data)
        if "priorAttempts" in report:
            for data in check_recurrence(report["priorAttempts"], totals, PRIOR_ATTEMPTS):
                print(seed, *data)
        if "byOrigin" in report:
            for actor, attempts, transfers in check_origins(report["byOrigin"], success + failed, success):
                print(seed, actor, "-", attempts, transfers, "-")
        if any("interventionYear" in r.get("institutions", {}) for r in series):
            breakdown = defaultdict(Counter) if by_period else None
            paired.append((seed, *paired_interventions(series, panel, records, observed=observed, breakdown=breakdown)))
            if breakdown is not None:
                periods_by_seed[seed] = breakdown
    if paired:
        print("paired seed countries months modelAttempts modelSuccessful observedAttempts observedSuccessful "
              "modelAffected observedAffected")
        for data in paired:
            print("paired", *data)
    if periods_by_seed:
        print("intervention seed period sample outcome", *INTERVENTION_FIELDS)
        for seed, breakdown in periods_by_seed.items():
            for start in range(2001, 2026, 5):
                for sample in ("model", "reference"):
                    # Empty cells must contribute zero to cross-seed means.
                    for outcome in ("none", "failed", "transfer", "partial"):
                        row = breakdown[start, sample, outcome]
                        print("intervention", seed, f"{start}-{start + 4}", sample, outcome,
                              *(row[key] for key in INTERVENTION_FIELDS))


def check_levels(seed, series, panel_size):
    """Match the December panel to the independent ledger, including directions."""
    previous = None
    moves = Counter()
    changed, crossed = set(), set()
    for row in series:
        levels = row.get("levels", {})
        if (len(levels) != panel_size or previous is not None and levels.keys() != previous.keys() or
                any(type(level) is not int or level not in range(4) for level in levels.values())):
            raise ValueError(f"Inconsistent annual panel for {seed} in {row['year']}")
        if previous is not None:
            for code, now in levels.items():
                was = previous[code]
                if was == now:
                    continue
                moves[was, now] += 1
                changed.add(code)
                if was // 2 != now // 2:
                    crossed.add(code)
        expected = {
            "changes": sum(moves.values()), "countries": len(changed), "crossingCountries": len(crossed),
            "openings": sum(n for (a, b), n in moves.items() if a < b),
            "closures": sum(n for (a, b), n in moves.items() if a > b),
            "democratizations": sum(n for (a, b), n in moves.items() if a < 2 <= b),
            "autocratizations": sum(n for (a, b), n in moves.items() if b < 2 <= a),
        }
        matrix = {f"{a}-{b}": n for (a, b), n in moves.items()}
        if (row["institutions"]["transitions"] != matrix or
                any(row.get(k) != n for k, n in expected.items())):
            raise ValueError(f"Unmatched annual transitions for {seed} in {row['year']}")
        previous = levels


def intervals(levels, *, through=2025):
    """Annual transitions. An earlier shift is known only after its second December."""
    for code, series in levels.items():
        previous = None
        for year in range(2001, through + 1):
            if year not in series or year - 1 not in series:
                raise ValueError(f"Missing observation for {code} in {year}")
            was, now = series[year - 1], series[year]
            if any(type(x) is not int or x not in range(len(LEVELS)) for x in (was, now)):
                raise ValueError(f"Invalid observation for {code} in {year}")
            yield series, year, was, now, previous
            if was != now:
                previous = year


TENURES = ("first", "1-5", "6-9", "10+")


def prior_tenure(series, year):
    """Completed years since the last change observed before the interval, including pre-2000 history."""
    for age in range(10):
        y = year - 1 - age
        if y in series and y - 1 in series and series[y] != series[y - 1]:
            return "first" if age == 0 else "1-5" if age <= 5 else "6-9"
    return "10+"


def turnover(levels):
    """Exposure by starting level and time since a recorded change, 2001–25."""
    counts = defaultdict(Counter)
    for series, year, was, now, _ in intervals(levels):
        group = prior_tenure(series, year)
        counts[was, "all"][now] += 1
        counts[was, group][now] += 1
    return counts


PERIOD_FIELDS = ("countryYears", "changes", "openings", "closures", "democratizations", "autocratizations",
                 "firstYears", "firstChanges", "repeatYears", "repeatChanges", "followingYears", "oneYearReturns")


DURATION_FIELDS = ("countryYears", "changes", "openings", "closures", "returns")


def periods(levels, by_age=False, *, through=2025):
    """Group by destination year without resetting a country's history at period boundaries."""
    counts = defaultdict(Counter)
    for series, year, was, now, previous in intervals(levels, through=through):
        row = counts[(year - 1) // 5 * 5 + 1]
        row[was, now] += 1
        row["countryYears"] += 1
        group = "first" if previous is None else "repeat"
        row[group + "Years"] += 1
        if previous == year - 1:
            row["followingYears"] += 1
            row["oneYearReturns"] += now == series[year - 2]
        if by_age:
            age = prior_tenure(series, year)
            row[age, "countryYears"] += 1
            if was != now:
                row[age, "changes"] += 1
                row[age, "openings" if was < now else "closures"] += 1
                row[age, "returns"] += age == "first" and now == series[year - 2]
        if was == now:
            continue
        row["changes"] += 1
        row[group + "Changes"] += 1
        row["openings" if was < now else "closures"] += 1
        row["democratizations"] += was < 2 <= now
        row["autocratizations"] += now < 2 <= was
    return counts


def transition_gap(observed_years, simulated_years, observed, simulated):
    """Split the count difference symmetrically between exposure and conditional frequency."""
    actual = observed / observed_years if observed_years else None
    model = simulated / simulated_years if simulated_years else None
    missing = observed - simulated
    if actual is None or model is None:
        # Without a denominator the rate is unknown, even when the count is zero.
        return actual, model, missing, 0, 0, missing
    exposure = (observed_years - simulated_years) * (actual + model) / 2
    frequency = (observed_years + simulated_years) * (actual - model) / 2
    return actual, model, missing, exposure, frequency, 0


def show_gaps(span, reference, runs):
    """Pool country-years across seeds, then express every count as a mean per run."""
    if not runs:
        raise ValueError("Transition gaps require one or more simulations")
    total = Counter()
    for row in runs:
        total.update(row)
    levels = range(len(LEVELS))
    effects = [0., 0., 0.]

    def emit(origin, target, n, m, actual, model, parts):
        left, right, gap, *values = parts
        print("gap", span, origin, target, n, round(m, 4), actual, round(model, 4),
              "-" if left is None else round(100 * left, 4), "-" if right is None else round(100 * right, 4),
              round(gap, 4), *(round(value, 4) for value in values))

    for origin in levels:
        n = sum(reference[origin, i] for i in levels)
        m = sum(total[origin, i] for i in levels) / len(runs)
        for target in levels:
            if origin == target:
                continue
            actual, model = reference[origin, target], total[origin, target] / len(runs)
            parts = transition_gap(n, m, actual, model)
            emit(origin, target, n, m, actual, model, parts)
            for i, effect in enumerate(parts[3:]):
                effects[i] += effect
    n, m = reference["countryYears"], total["countryYears"] / len(runs)
    actual, model = reference["changes"], total["changes"] / len(runs)
    emit("all", "all", n, m, actual, model, (*transition_gap(n, m, actual, model)[:3], *effects))


def show_periods(panels, by_age=False, *, decompose=False):
    data = {label: periods(levels, by_age) for label, levels in panels.items()}
    print("period sample years", *PERIOD_FIELDS)
    print("origin sample years from countryYears closed restricted electoral liberal changesPer100CountryYears")
    if by_age:
        print("duration sample years age", *DURATION_FIELDS, "changesPer100CountryYears")
    if decompose:
        print("gap years from to referenceYears meanYears referenceChanges meanChanges "
              "referencePer100 pooledPer100 missing exposure frequency unpaired")
    for start in range(2001, 2026, 5):
        span = f"{start}-{start + 4}"
        samples = []
        for label, counts in data.items():
            row = counts[start]
            values = [row[key] for key in PERIOD_FIELDS]
            print("period", label, span, *values)
            if label != "reference":
                samples.append(values)
            for origin in range(len(LEVELS)):
                cells = [row[origin, target] for target in range(len(LEVELS))]
                n = sum(cells)
                rate = round(100 * (n - cells[origin]) / n, 2) if n else "-"
                print("origin", label, span, origin, n, *cells, rate)
            if by_age:
                for age in TENURES:
                    cells = [row[age, key] for key in DURATION_FIELDS]
                    n, changes = cells[:2]
                    rate = round(100 * changes / n, 2) if n else "-"
                    print("duration", label, span, age, *cells, rate)
        if len(samples) > 1:
            print("period", "median", span, *(median(column) for column in zip(*samples)))
        if decompose:
            show_gaps(span, data["reference"][start],
                      [rows[start] for label, rows in data.items() if label != "reference"])


EXTENSION_FIELDS = ("countryYears", "changes", "openings", "closures", "democratizations", "autocratizations",
                    "firstChanges", "repeatChanges", "oneYearReturns", "changedCountries", "unchanged10Years",
                    "closed", "restricted", "electoral", "liberal", "changesPer100CountryYears")


def extension(levels, through):
    """Simulation only. Retain the 2025 boundary, earlier tenure and cross-period returns."""
    if not levels or through <= 2025:
        raise ValueError("The simulation must include December 2026 or later")
    counts = periods(levels, through=through)
    result = {}
    for start in range(2026, through + 1, 5):
        end = min(start + 4, through)
        row = counts[start]
        stock = Counter()
        for series in levels.values():
            stock[series[end]] += 1
            row["changedCountries"] += any(series[y] != series[y - 1] for y in range(start, end + 1))
            row["unchanged10Years"] += all(series[y] == series[end] for y in range(end - 10, end))
        for index, name in enumerate(("closed", "restricted", "electoral", "liberal")):
            row[name] = stock[index]
        row["changesPer100CountryYears"] = round(100 * row["changes"] / row["countryYears"], 3)
        result[start, end] = [row[key] for key in EXTENSION_FIELDS]
    return result


def show_extension(audits, reference, through=None):
    panel = {r["country"] for r in csv.DictReader(io.StringIO(reference))}
    rows = {}
    for seed, series in read_series(audits, len(panel), yearly=True, through=through):
        if series[0].get("levels", {}).keys() != panel:
            raise ValueError(f"December observations required for {seed}. Rerun regime-audit with the current simulator.")
        levels = {code: {row["year"]: row["levels"][code] for row in series} for code in panel}
        rows[seed] = extension(levels, series[-1]["year"])
    if not rows:
        raise ValueError("An extension requires an audit")
    spans = next(iter(rows.values())).keys()
    if any(table.keys() != spans for table in rows.values()):
        raise ValueError("Use --through for a common final year of the extension")
    print("extension sample years", *EXTENSION_FIELDS)
    for start, end in spans:
        samples = []
        for seed, table in rows.items():
            samples.append(table[start, end])
            print("extension", seed, f"{start}-{end}", *samples[-1])
        if len(samples) > 1:
            print("extension median", f"{start}-{end}", *(median(column) for column in zip(*samples)))


class CountryProfile(NamedTuple):
    closed: int
    restricted: int
    electoral: int
    liberal: int
    changes: int
    crossings: int
    returns: int
    longest: int


def country_profile(values):
    """Count the 26 observed Decembers and the 25 intervals between them."""
    counts = [0] * len(LEVELS)
    longest = run = changes = crossings = reversals = 0
    earlier = previous = None
    for year in range(2000, 2026):
        current = values.get(year)
        if type(current) is not int or current not in range(len(LEVELS)):
            raise ValueError(f"Missing or invalid regime in {year}")
        counts[current] += 1
        if previous is not None and current != previous:
            changes += 1
            crossings += current // 2 != previous // 2
            # A-B-A counts once. A-B-C is a further change, not a reversal.
            reversals += current == earlier
            run = 0
        run += 1
        longest = max(longest, run)
        earlier, previous = previous, current
    return CountryProfile(*counts, changes, crossings, reversals, longest)


def show_countries(label, levels):
    profiles = {code: country_profile(values) for code, values in sorted(levels.items())}
    if label == "reference":
        print("profile sample country closedYears restrictedYears electoralYears liberalYears changes crossings",
              "oneYearReturns longestRun")
    for code, profile in profiles.items():
        print("profile", label, code, *profile)
    if label == "reference":
        print("distribution sample countries closedYears restrictedYears electoralYears liberalYears changes crossings",
              "oneYearReturns unchanged changedOnce changedRepeatedly")
    totals = [sum(column) for column in zip(*profiles.values())]
    frequency = Counter(min(2, row.changes) for row in profiles.values())
    print("distribution", label, len(profiles), *totals[:-1], *(frequency[n] for n in range(3)))


def comparison_panels(prior, observed, audits, reference):
    panel = {r["country"] for r in csv.DictReader(io.StringIO(reference))}
    before = {code: prior.get(code, {}) for code in panel}
    yield "reference", {code: before[code] | observed[code] for code in panel}
    for seed, series in read_series(audits, len(panel), yearly=True):
        if series[0].get("levels", {}).keys() != panel:
            raise ValueError(f"December observations required for {seed}. Rerun regime-audit with the current simulator.")
        yield seed, {code: before[code] | {row["year"]: row["levels"][code] for row in series[:26]}
                     for code in panel}


class Agreement(NamedTuple):
    observations: int
    exact: float
    absolute: float
    ranked: float
    democratic: float


def agreement(reference, runs, first=2001, last=2025):
    """Equal country-years, equal seeds. Compare categories only after the opening December."""
    n = len(runs)
    if not reference or not n or not 2001 <= first <= last <= 2025 or any(run.keys() != reference.keys() for run in runs):
        raise ValueError("Incomplete regime panel or invalid comparison years")
    exact = distance = ranked = democratic = 0
    for code in sorted(reference):
        truth = reference[code]
        sample = [run[code] for run in runs]
        for year in range(first, last + 1):
            actual = truth.get(year)
            counts = [0] * len(LEVELS)
            if type(actual) is not int or actual not in range(len(LEVELS)):
                raise ValueError(f"Missing historical category for {code} in {year}")
            for series in sample:
                level = series.get(year)
                if type(level) is not int or level not in range(len(LEVELS)):
                    raise ValueError(f"Missing simulated category for {code} in {year}")
                counts[level] += 1
                distance += abs(level - actual)
            exact += counts[actual]
            # Squared cumulative probability errors across the three boundaries.
            # The middle boundary separates democracies from autocracies.
            cumulative = 0
            for cut in range(len(LEVELS) - 1):
                cumulative += counts[cut]
                error = (cumulative - n * (actual <= cut)) ** 2
                ranked += error
                if cut == 1:
                    democratic += error
    size = len(reference) * (last - first + 1)
    return Agreement(size, exact / (size * n), distance / (size * n),
                     ranked / (size * n * n * (len(LEVELS) - 1)), democratic / (size * n * n))


def show_agreement(panels):
    reference = panels["reference"]
    runs = {label: series for label, series in panels.items() if label != "reference"}
    frozen = {code: dict.fromkeys(range(2001, 2026), series[2000]) for code, series in reference.items()}
    print("agreement sample years seeds observations meanExactShare meanDistance rankedProbabilityScore democracyBrier")
    for start, end in ((2001, 2025), (2001, 2005), (2006, 2015), (2016, 2025)):
        for label, rows in [("fixed2000", [frozen]), *((k, [v]) for k, v in runs.items()),
                            ("pooled", list(runs.values()))]:
            result = agreement(reference, rows, start, end)
            print("agreement", label, f"{start}-{end}", len(rows), result.observations,
                  *(round(value, 6) for value in result[1:]))


def show_turnover(label, levels):
    if label == "reference":
        print("sample from age years closed restricted electoral liberal changesPer100CountryYears")
    for (start, group), numbers in sorted(turnover(levels).items()):
        total = sum(numbers.values())
        rate = 100 * (total - numbers[start]) / total
        print(label, start, group, total, *(numbers[to] for to in range(4)), round(rate, 2))


def read_series(paths, panel_size, yearly=False, through=None):
    """Keep 2026+ for diagnostics, never score those years against 2000–2025."""
    seen = set()
    for path in paths:
        years = defaultdict(list)
        with path.open(encoding="utf-8") as stream:
            for line in stream:
                row = json.loads(line)
                if "seed" in row:
                    years[row["seed"]].append(row)
                elif row.get("panel") != panel_size:
                    raise ValueError(f"Different comparison panel in {path}")
        if not years:
            raise ValueError(f"No observations in {path}")
        for seed, series in years.items():
            if seed in seen:
                raise ValueError(f"Duplicate seed {seed} in {path}")
            seen.add(seed)
            if series[-1]["year"] < 2025 or [r["year"] for r in series] != list(range(2000, series[-1]["year"] + 1)):
                raise ValueError(f"Incomplete time series for {seed} in {path}")
            for r in series:
                if r.get("sampled", panel_size) != panel_size:
                    raise ValueError(f"Incomplete panel for {seed} in {r['year']}")
                if r["changes"] != r["openings"] + r["closures"]:
                    raise ValueError(f"Inconsistent transitions for {seed} in {r['year']}")
                if "institutions" not in r:
                    continue
                observations = r["institutions"]
                if observations["on"] != f"{r['year']}-12-31" or sum(observations["transitions"].values()) != r["changes"]:
                    raise ValueError(f"Incomplete institutional audit for {seed} in {r['year']}")
                if observations["ballots"].get("revolution", 0) != sum(observations["afterThreeYears"].values()) + observations["pending"]:
                    raise ValueError(f"Unmatched revolution for {seed} in {r['year']}")
            if any("levels" in row for row in series):
                check_levels(seed, series, panel_size)
            if through is not None:
                if not 2025 <= through <= series[-1]["year"]:
                    raise ValueError(f"Comparison year {through} must be between 2025 and {series[-1]['year']} for {seed}")
                series = series[:through - 1999]
            if yearly:
                yield seed, series
            else:
                yield seed, series[25], series[-1]


def summaries(paths, reference, through=None):
    panel = list(csv.DictReader(io.StringIO(reference)))
    codes = {r["country"] for r in panel}
    for seed, row, last in read_series(paths, len(panel), through=through):
        if "levels" in row and row["levels"].keys() != codes:
            raise ValueError(f"Different comparison countries for {seed}")
        events = Counter(row["events"])
        durations = row["durations"]
        measures = {key: row[key] for key in ("changes", "countries", "openings", "closures",
                                               "democratizations", "autocratizations", "crossingCountries")}
        measures.update(coups=events["Military coup"] + events["Rival officers seized power"] + events["Security forces seized power"],
                        failed=events["Coup attempt defeated"] + events["Security coup attempt defeated"],
                        palace=events["Palace coup"],
                        junta=durations.get("Military junta", {}).get("medianMonths"),
                        interim=durations.get("Provisional government", {}).get("medianMonths"))
        if "institutions" in last:
            government = last["institutions"]
            elections = Counter(government["ballots"])
            after = Counter(government["afterThreeYears"])
            exposures = Counter(government["exposures"])
            measures.update(end=last["year"], cabinets=elections["cabinet_formed"], coalitions=elections["coalition"],
                            caretaker=elections["caretaker"], general=elections["general_election"],
                            early=elections["early_election_called"], crownTransfers=elections["crownTransfer"],
                            committeeTransfers=elections["committeeTransfer"],
                            postRevolutionDemocracy=after["democracy"], afterThreeYears=sum(after.values()),
                            unresolved=government["pending"], strikeMonths=exposures["strike"],
                            countryMonths=exposures["total"], ongoing=government["conflicts"]["ongoing"],
                            cabinetDays=government["terms"]["completedDays"]["median"],
                            negotiationDays=government["terms"]["negotiationDays"]["median"])
        yield seed, measures


SUSPENSION_STAGES = ("junta", "collapse", "occupation", "waiting", "protests", "insecure", "sittingChamber",
                     "capacity", "noDelegates", "draft", "strike", "negotiating", "publicVote", "mandate")


CAPACITY_BARRIERS = ("territory", "administration", "electorate")


def participation_metrics(record, months, after, elections, where):
    stages = SUSPENSION_STAGES
    regimes = {"Military junta": "junta", "Provisional government": "provisional",
               "Occupation administration": "occupation", "Fragmented authority": "collapse"}
    status = Counter(record["suspended"])
    authority = Counter(record["afterRevolution"])
    outside = record["outsideContest"]
    if (status.keys() - set(stages) or authority.keys() - regimes.keys()
            or any(type(n) is not int or n < 0 for n in (*status.values(), *authority.values(), outside))
            or sum(status.values()) != months["suspended"] or sum(authority.values()) != after["suspended"]):
        raise ValueError(f"Inconsistent suspension ledger for {where}")
    values = {f"stage.{k}": status[k] for k in stages}
    if "capacityBarriers" in record:
        detail = record["capacityBarriers"]
        if (not isinstance(detail, dict) or detail.keys() - set(CAPACITY_BARRIERS)
                or any(type(n) is not int or n < 0 for n in detail.values())
                or sum(detail.values()) != status["capacity"]):
            raise ValueError(f"Inconsistent capacity breakdown for {where}")
        values.update({f"barrier.{k}": detail.get(k, 0) for k in CAPACITY_BARRIERS})
    values.update({f"afterThreeYears.{name}": authority[k] for k, name in regimes.items()})
    values.update(certification_metrics(record, months["total"] - months["suspended"], "months",
                                        "certification", where))
    if "atElection" in record:
        values.update(certification_metrics(record["atElection"], elections["general_election"], "contests",
                                            "beforeElection", where))
    return values


def certification_metrics(record, expected, unit, prefix, where):
    total = record["outsideContest"]
    if type(total) is not int or total < 0:
        raise ValueError(f"Invalid exclusions for {prefix} in {where}")
    values = {f"{prefix}.outsideContest": total}
    for group in ("competitive", "restricted"):
        block = record[group]
        count, changed, gains = (block[k] for k in (unit, "changed", "aboveFive"))
        mean, maximum = block["mean"], block["max"]
        if (any(type(n) is not int or n < 0 for n in (count, changed, gains))
                or max(changed, gains) > count
                or (count == 0 and (mean is not None or maximum is not None))
                or (count and (not isinstance(mean, (float, int)) or not isinstance(maximum, (float, int))
                               or not 0 <= mean <= maximum <= 100))):
            raise ValueError(f"Inconsistent certification ledger for {group} in {where}")
        total += count
        for key in (unit, "changed", "aboveFive", "mean", "max"):
            values[f"{prefix}.{group}.{key}"] = block[key]
    if total != expected:
        raise ValueError(f"Inconsistent participation for {where}")
    return values


def founding_metrics(record, approved, where):
    names = ("noSettlement", "continuing", "openings", "immediate", "confirmed",
             "contested", "interrupted", "pending")
    days = record["untilConfirmed"]
    quantiles = [days[key] for key in ("p10", "median", "p90")]
    if (any(type(record[k]) is not int or record[k] < 0 for k in names)
            or record["noSettlement"] + record["continuing"] + record["openings"] != approved
            or record["confirmed"] + record["interrupted"] + record["pending"] != record["openings"]
            or record["immediate"] > record["openings"] or record["contested"] > record["confirmed"]
            or type(days["n"]) is not int or days["n"] != record["confirmed"]
            or not days["n"] and any(q is not None for q in quantiles)
            or days["n"] and (any(type(q) not in (int, float) or not isfinite(q) or q < 0 for q in quantiles)
                              or quantiles != sorted(quantiles))):
        raise ValueError(f"Inconsistent founding mandates for {where}")
    values = {f"founding.{k}": record[k] for k in names}
    values.update({f"founding.days.{k}": days[k] for k in ("p10", "median", "p90")})
    return values


def institution_metrics(row):
    """Check stock/flow identities before comparing institutional diagnostics."""
    report = row.get("institutions")
    if not report or "formation" not in report or "lost" not in row:
        raise ValueError("Current institutional audit required. Rerun regime-audit.")
    elections = Counter(report["ballots"])
    months = Counter(report["exposures"])
    after = Counter(report["afterThreeYears"])
    formation = report["formation"]
    terms = report["terms"]
    conflicts = report["conflicts"]
    where = f'{row["seed"]} in {row["year"]}'
    completed = terms["completedDays"]
    if (months["total"] <= 0 or any(not 0 <= v <= months["total"] for v in months.values())
            or months["regency"] > months["monarchy"] or months["leaderVacant"] > months["committee"]
            or months["constituent"] > months["suspended"] or months["prolongedStrike"] > months["strike"]
            or months["democracy"] + months["suspended"] > months["total"]
            or any(sum(report[key]["months"].values()) != months["total"]
                   for key in ("interventions", "priorAttempts"))):
        raise ValueError(f"Inconsistent country-months for {where}")
    if (completed["n"] + terms["serving"] + terms["invalidated"] != elections["cabinet_formed"]
            or elections["coalition"] + elections["caretaker"] > elections["cabinet_formed"]
            or sum(formation["failedVotes"].values()) != elections["cabinet_formation_failed"]
            or sum(formation["presidentialAppointments"].values()) > elections["cabinet_formed"]):
        raise ValueError(f"Inconsistent cabinet ledger for {where}")
    if sum(conflicts["consent"].values()) != conflicts["participants"] or conflicts["civil"] > conflicts["ongoing"]:
        raise ValueError(f"Inconsistent war mandates for {where}")
    if len({sum(report[key].values()) for key in ("regimes", "forms", "authorities", "systems")}) != 1:
        raise ValueError(f"Inconsistent government count for {where}")

    values = {"end": row["year"]}
    if "founding" in report:
        values.update(founding_metrics(report["founding"], elections["charterApproved"], where))
    if "participation" in report:
        values.update(participation_metrics(report["participation"], months, after, elections, where))
    for key in ("total", "democracy", "suspended", "cohabitation", "monarchy", "regency", "committee",
                "leaderVacant", "emergency", "strike", "prolongedStrike", "contested", "caretaker",
                "constituent", "nonresident", "unclassified"):
        values[f"months.{key}"] = months[key]
    for key in ("general_election", "constitutional_poll", "executive_election", "constitutional_presidency",
                "legislature_convened", "early_election_called", "charterApproved", "charterRejected",
                "cabinet_formed", "coalition", "caretaker", "confidence_agreement", "government_lost_confidence",
                "censureCarried", "censureRejected", "crownTransfer", "committeeTransfer",
                "revolution", "war_consent", "war_consent_denied",
                "mandate_opened", "war_opened"):
        values[f"events.{key}"] = elections[key]
    for key in ("Royal powers expanded", "Royal powers curtailed"):
        values[f"events.{key.replace(' ', '_')}"] = row.get("events", {}).get(key, 0)
    for key in ("presidentialAppointments", "failedVotes", "monthsBeyond180Days"):
        values[f"formation.{key}"] = sum(formation[key].values())
    for name in ("completedDays", "negotiationDays"):
        for key in ("n", "median", "p90"):
            values[f"{name}.{key}"] = terms[name][key]
    values["cabinets.serving"] = terms["serving"]
    values["cabinets.invalidated"] = terms["invalidated"]
    for key in ("democracy", "autocracy", "suspended", "missing"):
        values[f"afterThreeYears.{key}"] = after[key]
    values["afterThreeYears.pending"] = report["pending"]
    values["exceptional.unfinished"] = row["unfinished"]
    values["exceptional.lost"] = row["lost"]
    for key in ("ongoing", "civil", "participants"):
        values[f"conflicts.{key}"] = conflicts[key]
    for key in ("annualGrowth", "publicDebt", "support"):
        values[f"economy.{key}.median"] = report["economy"][key]["median"]
    return values


EXPOSURE_FIELDS = ("months.total", "months.democracy", "months.suspended",
                   "events.charterApproved", "events.charterRejected")
STAGE_FIELDS = tuple("stage." + name for name in SUSPENSION_STAGES)
BARRIER_FIELDS = tuple("barrier." + name for name in CAPACITY_BARRIERS)


def suspension_periods(seed, series):
    """Count actual country-months in the whole world, not just the fixed December panel."""
    result = defaultdict(Counter)
    for previous, current in zip(series, series[1:]):
        year = current["end"]
        if year > 2025:
            break
        where = f"{seed} in {year}"
        if year != previous["end"] + 1:
            raise ValueError(f"Missing observation before {where}")
        keys = EXPOSURE_FIELDS
        for group in (STAGE_FIELDS, BARRIER_FIELDS):
            if (group[0] in current) != (group[0] in previous):
                raise ValueError(f"Inconsistent suspension coverage for {where}")
            if group[0] in current:
                keys += group
        delta = {key: current[key] - previous[key] for key in keys}
        if (min(delta.values()) < 0 or delta["months.democracy"] + delta["months.suspended"] > delta["months.total"]
                or "stage.junta" in delta and sum(delta[key] for key in STAGE_FIELDS) != delta["months.suspended"]
                or "barrier.territory" in delta and sum(delta[key] for key in BARRIER_FIELDS) != delta.get("stage.capacity")):
            raise ValueError(f"Inconsistent annual exposure for {where}")
        result[(year - 1) // 5 * 5 + 1].update(delta)
    return result


def show_suspensions(data):
    fields = EXPOSURE_FIELDS + STAGE_FIELDS + BARRIER_FIELDS
    print("exposure sample years", *fields)
    for start in range(2001, 2026, 5):
        span = f"{start}-{start + 4}"
        samples = []
        for seed, series in data.items():
            values = [series[start].get(key) for key in fields]
            print("exposure", seed, span, *(value if value is not None else "-" for value in values))
            samples.append(values)
        if len(samples) > 1:
            print("exposure", "mean", span,
                  *(round(sum(col) / len(col), 2) if None not in col else "-" for col in zip(*samples)))


def show_institutions(paths, panel_size, through=None, by_period=False):
    rows, exposures = {}, {}
    for seed, series in read_series(paths, panel_size, yearly=True, through=through):
        scores = [institution_metrics(row) for row in series]
        rows[seed] = scores[-1]
        if by_period:
            exposures[seed] = suspension_periods(seed, scores)
    if len({scores["end"] for scores in rows.values()}) != 1:
        raise ValueError("Institutional comparison requires a common end year")
    print("institution", *rows, "min", "median", "max")
    for key in dict.fromkeys(k for row in rows.values() for k in row):
        values = [scores.get(key) for scores in rows.values()]
        summary = (min(values), median(values), max(values)) if None not in values else ("-", "-", "-")
        print(key, *(v if v is not None else "-" for v in values), *summary)
    if by_period:
        show_suspensions(exposures)


def summarize(paths, reference, attempts, through=None):
    panel = list(csv.DictReader(io.StringIO(reference)))
    totals = [sum(int(row[key]) for row in panel) for key in
              ("changes", "openings", "closures", "democratizations", "autocratizations")]
    rows = dict(summaries(paths, reference, through))
    if len({r.get("end") for r in rows.values() if "end" in r}) > 1:
        raise ValueError("Institutional comparison requires a common end year. Specify --through.")
    header = list(dict.fromkeys(key for scores in rows.values() for key in scores))
    print("seed", *header)
    print("reference", totals[0], sum(int(r["changes"]) > 0 for r in panel), *totals[1:],
          sum(int(r["democratizations"]) + int(r["autocratizations"]) > 0 for r in panel),
          attempts["successful"], attempts["failed"], *(["-"] * (len(header) - 9)))
    for seed, values in rows.items():
        print(seed, *(values.get(key) if values.get(key) is not None else "-" for key in header))
    if len(rows) > 1:
        for name, aggregate in (("min", min), ("median", median), ("max", max)):
            print(name, *(aggregate([row[key] for row in rows.values()])
                          if all(row.get(key) is not None for row in rows.values()) else "-" for key in header))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv", type=Path)
    parser.add_argument("coups", type=Path)
    parser.add_argument("audits", type=Path, nargs="*")
    parser.add_argument("--write", action="store_true")
    parser.add_argument("--recurrence", action="store_true",
                        help="Compare attempt rates and, with --periods, regime changes by intervention outcome")
    parser.add_argument("--turnover", action="store_true", help="Compare tenure by category and, with --periods, by five-year interval")
    parser.add_argument("--periods", action="store_true", help="Compare five-year transitions, origin levels and returns")
    parser.add_argument("--decompose", action="store_true",
                        help="Split missing transitions by origin exposure and frequency (requires --periods)")
    parser.add_argument("--extension", action="store_true", help="Inspect five-year simulated dynamics after 2025 separately from observations")
    parser.add_argument("--by-country", action="store_true", help="Compare years in each category and reversals by country")
    parser.add_argument("--agreement", action="store_true", help="Compare December panels with history and a fixed 2000 reference")
    parser.add_argument("--institutions", action="store_true", help="Check all institutional ledgers and compare end-of-run metrics")
    parser.add_argument("--through", type=int, help="Common last year of the institutional summary (2025 or later)")
    args = parser.parse_args()
    if args.decompose and (not args.periods or not args.audits):
        parser.error("--decompose requires --periods and at least one regime-audit file")
    if args.extension and (not args.audits or args.through is not None and args.through < 2026):
        parser.error("--extension requires simulation data to December 2026 or later")
    if (args.institutions or args.agreement or args.through is not None) and not args.audits:
        parser.error("--agreement, --institutions and --through require at least one regime-audit file")
    prior, observed = defaultdict(dict), defaultdict(dict)
    with args.csv.open(encoding="utf-8-sig", newline="") as stream:
        for record in csv.DictReader(stream):
            code, year = record["Code"], int(record["Year"])
            if not (1979 <= year <= 2025 and len(code) == 3 and code.isalpha() and code.isupper()):
                continue
            target = prior if year < 2000 else observed
            if year in target[code]:
                raise ValueError(f"Duplicate observation for {code} {year}")
            target[code][year] = LEVELS.index(record["Political regime"])
    history, attempts = coups(args.coups)
    reference = benchmark(observed)
    for path, content in ((Path("src/WorldSim.Simulation/RegimeLegacy.cs"), legacy(prior)),
                          (Path("src/WorldSim.Simulation/CoupHistory.cs"), history),
                          (Path("docs/calibration/regime-benchmark.csv"), reference)):
        if args.write:
            path.write_bytes(content.encode("utf-8"))
        elif path.read_bytes() != content.encode("utf-8"):
            raise SystemExit(f"Unexpected data in {path}")
        print(path)
    if args.audits:
        summarize(args.audits, reference, attempts, args.through)
    if args.institutions:
        show_institutions(args.audits, len(reference.splitlines()) - 1, args.through, args.periods)
    if args.extension:
        show_extension(args.audits, reference, args.through)
    if args.turnover or args.by_country or args.agreement or args.periods:
        panels = {}
        for label, levels in comparison_panels(prior, observed, args.audits, reference):
            if args.agreement or args.periods:
                panels[label] = levels
            if args.turnover:
                show_turnover(label, levels)
            if args.by_country:
                show_countries(label, levels)
        if args.agreement:
            show_agreement(panels)
        if args.periods:
            show_periods(panels, args.turnover, decompose=args.decompose)
    if args.recurrence:
        panel = {r["country"] for r in csv.DictReader(io.StringIO(reference))}
        show_recurrence(args.coups, prior, observed, args.audits, panel, args.periods)


if __name__ == "__main__":
    main()
