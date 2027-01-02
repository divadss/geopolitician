"""Small deterministic tests for the economic panel. No CLI run needed."""
import json
import gzip
import runpy
import tempfile
import unittest
from pathlib import Path

panel = runpy.run_path(str(Path(__file__).with_name("economic-panel.py")))


class Panel(unittest.TestCase):
    def test_calendar_and_settlement(self):
        with tempfile.TemporaryDirectory() as d:
            folder = Path(d)
            row = dict(seed=42, mode="free", month=1, Date="2000-02-01", imports=4, exports=4, output=1, rows=[dict(Id="ARG", Months=1)])
            with gzip.open(folder / "42-free.gz", "wt") as f:
                print(json.dumps(row), file=f)
            self.assertEqual(len(panel["load"](folder, "free", 42, 1)), 1)
            for bad in (dict(exports=5), dict(output=float("inf")), dict(rows=[]), dict(month=3), dict(seed=11), dict(Date="2000-04-01")):
                with gzip.open(folder / "42-free.gz","wt") as f:
                    print(json.dumps(row | bad),file=f)
                with self.assertRaises(ValueError):
                    panel["load"](folder,"free",42,1)

    def test_case_requires_common_prefix_and_observed_response(self):
        def run(series):
            return {i: (dict(output=10,imports=3,exports=3,wars=0),dict(ARG=dict(Real=5,access=a)))
                    for i,a in enumerate(series,1)}
        control = run([1,1,1])
        for series in ([0,1,1],[1,1,1]):
            with self.assertRaises(ValueError):
                list(panel["compare"]("ARG",42,control,run(series)))
        self.assertEqual(len(list(panel["compare"]("ARG",42,control,run([1,1,.25])))),3)

    def test_existing_distress_and_debt_tail_are_not_new_episodes(self):
        def row(code, ratio, months=12):
            return dict(Id=code, DebtRatio=ratio, Months=months, Default=5, Bank=0, Fx=0,
                        Population=1200, Output=12, Sales=4)
        countries = dict(A=row("A", 2), B=row("B", 3), C=row("C", 6, 8))
        data = {n: ({}, countries) for n in range(1,25)}
        records = list(panel["stress"](data, 42))
        self.assertEqual(len(records), 2)
        for record in records:
            self.assertEqual(record[6:10], [2,0,0,1])
            self.assertEqual(record[-2:], [300,"B"])

    def test_duration_and_persistent_crisis(self):
        def row(output, bank):
            return dict(Output=output,Prices=12,Population=1200,Months=12,Bank=bank,
                        Fx=0,Default=0,DebtRatio=.4,ReservesUsd=20,Purchases=120)
        data = {n: ({},{"AAA":row(100-n,n>=24)}) for n in range(1,37)}
        records = [r for r in panel["diagnostics"](data,42,{}) if r[3]=="all"]
        self.assertEqual([r[9:11] for r in records], [[1,1],[2,0]])
        self.assertEqual(records[0][-3:], [0,None,None])

        reference = {("AAA", 2001): dict(imports=240, reserves=60)}
        result = next(panel["diagnostics"](data,42,reference))
        self.assertEqual(result[-3:], [1,-1,1])

        data[36][1]["AAA"]["Months"] = 4
        data.update({n: ({}, {"AAA": row(100-n, True)}) for n in range(37,61)})
        records = [r for r in panel["diagnostics"](data,42,{}) if r[3]=="all"]
        self.assertEqual([(r[2],r[9]) for r in records], [(2001,1),(2004,1)])


if __name__=="__main__":
    unittest.main()
