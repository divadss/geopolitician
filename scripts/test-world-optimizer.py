"""Regression tests for the offline parameter search, without running a world."""
import contextlib
import io
import json
import runpy
import tempfile
import unittest
from pathlib import Path
from threading import Barrier, Lock
from types import SimpleNamespace
from unittest.mock import patch

from world_metrics import diagnostics, guard, limits, losses, paired, scores

model = runpy.run_path(str(Path(__file__).with_name("world-optimizer.py")))


def row(seed=2000, year=2001, code="UGA", metric="imports", unit="%", reference="100"):
    return seed, year, code, metric, unit, reference


class OptimizerTests(unittest.TestCase):
    def test_holdout_runs_only_after_the_candidate_is_frozen(self):
        registry = dict(p=dict(minimum=.01, initial=.02, maximum=.12))
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            args = SimpleNamespace(parameters=["p"], start=2001, split=2002, end=2003, seed=2,
                                   trials=1, seeds=[2000, 42], jobs=2, tolerance=.03, out=out)
            calls = []

            def evaluate(pool, folder, seeds, end, start, parameters, resume=None, save=False, pending=None):
                calls.append((folder.name, end))
                if folder.name == "trial-0003":
                    raise model["TrialViolation"]("failed synthetic trial")
                if end > args.split:
                    self.assertTrue((out / "proposed.json").exists())
                    if parameters:
                        self.assertEqual(parameters, json.loads((out / "proposed.json").read_text()))
                # The higher setting wins in training. In the control year it loses.
                gap = 10 if parameters.get("p", .02) > .02 else 20
                return {row(seed=seed, year=y): gap if y <= args.split else 100 - gap
                        for y in range(start, end + 1) for seed in seeds}

            with (patch.dict(model["search"].__globals__, evaluate=evaluate, limits=lambda _: []),
                  patch("subprocess.check_output", return_value=json.dumps(registry)),
                  contextlib.redirect_stdout(io.StringIO())):
                _, _, trial, flags = model["search"](args)
            self.assertEqual((trial, flags), (2, []))
            self.assertTrue((out / "frontier.csv").is_file())
            self.assertIn("accounting", (out / "trials.csv").read_text())
            self.assertEqual([("validation", 2003), ("final", 2003)], calls[-2:])
            self.assertTrue(all(y <= args.split for _, y in calls[:-2]))

    def test_parallel_trials_share_available_workers_without_touching_holdout(self):
        registry = dict(p=dict(minimum=.01, initial=.02, maximum=.12))
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            args = SimpleNamespace(parameters=["all"], start=2000, split=2002, end=2003, seed=2,
                                   trials=1, seeds=[2000, 42], jobs=4, tolerance=.03, out=out)
            started = set()
            lock = Lock()
            first_batch = Barrier(4, timeout=10)

            def simulate(task):
                folder, seed, end, start, resume, save = task
                if folder.name in ("baseline", "trial-0001"):
                    first_batch.wait()
                with lock:
                    self.assertNotIn((folder.name, seed), started)
                    started.add((folder.name, seed))
                self.assertEqual(end > args.split, (out / "proposed.json").exists())
                path = folder / str(seed)
                path.mkdir()
                data = dict(passed=True, failures=0, eventSeed=seed, date=f"{end+1}-01-01")
                (path / "audit.json").write_text(json.dumps(data))
                return path

            def measure(folder, seeds):
                p = json.loads((folder / "parameters.json").read_text()).get("p", .02)
                return {row(seed=seed): 1 / p for seed in seeds}

            with (patch.dict(model["search"].__globals__, simulate=simulate, measure=measure,
                             limits=lambda _: [], ensemble={"check": lambda _: None},
                             audit={"CLI": "unused", "validate": lambda *_: None}),
                  patch("subprocess.check_output", return_value=json.dumps(registry)),
                  contextlib.redirect_stdout(io.StringIO())):
                model["search"](args)
            self.assertEqual(len(started), 12)
            self.assertEqual((out / "proposed.json").read_text(), (out / "final/parameters.json").read_text())
            self.assertEqual([r.split(",")[1] for r in (out / "trials.csv").read_text().splitlines()[1:]],
                             ["0", "1", "2", "3"])

    def test_control_year_cannot_select_parameters(self):
        panel = {row(): 12, row(year=2002): 5}
        score = scores(panel, 2001, 2001)
        panel[row(year=2002)] = 5000
        self.assertEqual(score, scores(panel, 2001, 2001))
        self.assertGreater(scores(panel, 2002, 2002)["imports"], score["imports"])

    def test_equal_seed_and_year_weights_regardless_of_coverage(self):
        panel = {row(): 25, row(seed=42): 50, row(seed=42, code="CZE"): 50,
                 row(seed=42, code="IND"): None}
        self.assertAlmostEqual(1.5, scores(panel, 2001, 2001)["imports"])

    def test_regression_in_one_metric_cannot_hide_behind_another(self):
        self.assertEqual(["income"], guard({"imports": 2, "income": 1}, {"imports": .5, "income": 1.04}, .03))
        with self.assertRaises(ValueError):
            guard({"imports": 1}, {"exports": 1}, 0)

    def test_original_global_threshold_rejects_missing_coverage(self):
        self.assertTrue(limits({row(): .01}))

    def test_paired_runs_require_same_observation_reference_and_units(self):
        for other in (row(year=2002), row(code="BOL"), row(reference="99"), row(unit="pp"), row(seed=42)):
            with self.assertRaises(ValueError):
                paired({row(): 2}, {other: 2})
        with self.assertRaises(ValueError):
            paired({row(): None}, {row(): 0})

    def test_frontier_preserves_tradeoffs_and_removes_dominated_or_rejected_trials(self):
        table = [["baseline", 0, 1, "", 1, 1], ["worse", 1, 1.1, "", 1, 1.2],
                 ["mixed", 2, .95, "", .8, 1.1], ["violated", 3, .7, "population", .7, .7]]
        self.assertEqual([0, 2], [r[1] for r in model["frontier"](table)])

    def test_loss_counts_bias_and_tail(self):
        self.assertGreater(losses([10, 10]), losses([-10, 10]))
        self.assertGreater(losses([0, 0, 100]), losses([0, 0, 5]))

    def test_search_is_bounded_reproducible_and_probes_both_directions(self):
        registry = dict(p=dict(minimum=.01, initial=.02, maximum=.12))
        plan = list(model["plan"](registry, ["p"], 20, 42))
        self.assertEqual(plan, list(model["plan"](registry, ["p"], 20, 42)))
        self.assertLess(plan[0][1]["p"], .02)
        self.assertGreater(plan[1][1]["p"], .02)
        self.assertTrue(all(.01 <= item["p"] <= .12 for _, item in plan))

    def test_audit_rejects_missing_or_double_counted_flows(self):
        d = dict(orders=100, financeGap=5, currencyGap=10, supplyGap=11, accessGap=4, delivered=70,
                 current=-2, fdi=2, official=4, tradeCredit=-2, otherPortfolio=3, reserveFlow=5,
                 monthlyOutputSum=.2, monthlyEmploymentSum=.08, monthlyProductivitySum=.12)
        sample = dict(date="2001-01-01", focus=[dict(id="UGA", peers="agrarian", drivers=d)])
        with tempfile.TemporaryDirectory() as out:
            reports = [dict(eventSeed=42, samples=[sample])]
            self.assertEqual(11, diagnostics(reports, Path(out))["supplyGap"])
            for key in ("current", "monthlyOutputSum", "delivered"):
                d[key] += 1
                with self.assertRaises(ValueError):
                    diagnostics(reports, Path(out))
                d[key] -= 1


if __name__ == "__main__":
    unittest.main()
