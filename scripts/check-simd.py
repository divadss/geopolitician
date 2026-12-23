"""Replay world profiles under different CPU settings, checking full state equality."""
import argparse
import csv
import json
import os
from pathlib import Path
import subprocess
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--cases", nargs="+", default=["control:125", "world:125", "global:31"])
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--cli", default="src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll")
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--tolerance", type=float, default=.20)
    parser.add_argument("--full-scalar", action="store_true", help="Also disable all .NET hardware intrinsics")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=False)
    profiles = {
        "auto": {},
        "scalar": {"WORLDSIM_SCALAR": "1", "DOTNET_PROCESSOR_COUNT": "1"},
        "narrow": {"DOTNET_EnableAVX": "0"},
    }
    if args.full_scalar:
        profiles["no-intrinsics"] = {"DOTNET_EnableHWIntrinsic": "0"}
    expected = {}
    failures = []
    for mode, flags in profiles.items():
        dest = args.output / mode
        cmd = [sys.executable, str(Path(__file__).with_name("check-performance.py")),
               str(dest), "--cli", args.cli, "--seed", str(args.seed), "--cases", *args.cases]
        if mode == "auto" and args.baseline:
            cmd.extend(["--baseline", str(args.baseline / mode), "--tolerance", str(args.tolerance)])
        print(mode, flush=True)
        env = os.environ.copy()
        for key in ("WORLDSIM_SCALAR", "DOTNET_EnableHWIntrinsic", "DOTNET_EnableAVX"):
            env.pop(key, None)
        subprocess.run(cmd, check=True, env=env | flags)
        for case in args.cases:
            name, days = case.split(":")
            key = f"{name}-{args.seed}-{days}"
            data = json.loads((dest / (key + ".json")).read_text())
            with (dest / (key + ".csv")).open() as stream:
                steps = [(r["date"], r["operation"]) for r in csv.DictReader(stream)
                         if r["operation"] in ("day", "month")]
            signature = data["sha256"], steps
            if signature != expected.setdefault(key, signature):
                failures.append(f"{mode} diverged in {key}")
    if failures:
        raise SystemExit("\n".join(failures))


if __name__ == "__main__":
    main()
