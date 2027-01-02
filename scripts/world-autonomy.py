"""Reject new geographic runtime branches and review geographic date gates. Opening data, references and tests have separate roles."""
import argparse
import json
from pathlib import Path
import re
import subprocess
from functools import lru_cache

ISO = re.compile(r'["\'](?:[A-Z]{3}|[A-Z]{2,3}-[\w-]+)["\']')
CSV_CODE = re.compile(r'(?:^|[,;])\s*(?:[A-Z]{3}|[A-Z]{2,3}-[\w-]+)\s*(?=[,;]|$)')
FUTURE = re.compile(r'\b(?:20(?:0[1-9]|[1-9]\d)|21\d\d)(?:\d{2})?\b|'
                    r'\b2000(?!-01-01|,\s*0?1,\s*0?1\b)(?:-\d\d-\d\d|,\s*\d+,\s*\d+)(?!\d)')
EFFECT = re.compile(r'(?i)\b(?:if|when|return|case|effect|bonus|start|end|availableOn|effectiveOn|'
                    r'probability|loss|lostShare|trigger|multiplier|voteOn|from|until|on|year|month)\b|=>|\?')


@lru_cache(maxsize=1)
def geography():
    # The scenario lists countries and regions separately from currencies,
    # organisations and statistical units that also use three letters.
    source = Path(__file__).resolve().parents[1] / "data/scenarios/00-world.json"
    countries = json.loads(source.read_text(encoding="utf-8-sig"))["countries"]
    return {c["id"] for c in countries} | {r["id"] for c in countries for r in c["regions"]}


def branches(path, lines, changed):
    if not path.startswith(("src/WorldSim.Simulation/", "src/WorldSim.Core/")) or not path.endswith(".cs"):
        return
    nearby = {i + delta for i in changed for delta in (-1, 0, 1)}
    for i in sorted(nearby):
        if not 0 <= i < len(lines):
            continue
        line = lines[i].split("//", 1)[0]
        for match in ISO.finditer(line):
            if match[0][1:-1] not in geography():
                continue
            left, right = line[:match.start()].rstrip(), line[match.end():].lstrip()
            if i not in changed and not (not left and i - 1 in changed or not right and i + 1 in changed):
                continue
            if not left and i:
                left = lines[i - 1].split("//", 1)[0].rstrip()
            if not right and i + 1 < len(lines):
                right = lines[i + 1].strip()
            if (re.search(r'(?:==|!=|\b(?:is|or|case|is not)|\bEquals\(\s*)$', left)
                    or re.match(r'(?:==|!=|=>|\.Equals\()', right)
                    or re.search(r'\bswitch\s*\(', left)
                    or re.match(r'\)\s*=>', right) and '(' in left
                    or re.search(r'\b(?:Equals|Contains)\([^()]*,\s*$', left)):
                yield i + 1
                break


def role(path):
    if path.startswith(("tests/", "data/research/", "data/scenarios/experiments/")):
        return "experiment"
    if path.startswith("data/scenarios/") and path != "data/scenarios/00-world.json":
        return "experiment"
    if path.startswith("data/catalogs/") and "opening" in path:
        return "opening"
    return "runtime"


def review(path, lines, changed):
    if role(path) == "experiment":
        return
    # A CSV header supplies the meaning of the values on each independent row.
    if path.endswith(".csv") and lines:
        if EFFECT.search(lines[0]):
            for i in sorted(changed):
                if 0 < i < len(lines) and (CSV_CODE.search(lines[i]) or ISO.search(lines[i])) and FUTURE.search(lines[i]):
                    yield i + 1
        return
    for i in sorted(changed):
        if i >= len(lines) or lines[i].lstrip().startswith(("//", "#")):
            continue
        if not (ISO.search(lines[i]) or FUTURE.search(lines[i]) or EFFECT.search(lines[i])):
            continue
        context = " ".join(line for line in lines[max(0, i - 3):i + 4]
                           if not line.lstrip().startswith("//"))
        if ISO.search(context) and FUTURE.search(context) and EFFECT.search(context):
            if role(path) == "opening" and not re.search(
                    r'(?i)"(effect|bonus|lostShare|probability|effectiveOn|trigger|voteOn|availableOn)"', context):
                continue
            yield i + 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", default="HEAD")
    args = parser.parse_args()
    base = args.base
    if not base.strip("0"):
        base = subprocess.check_output(["git", "hash-object", "-t", "tree", "/dev/null"], text=True).strip()
    changes = subprocess.check_output(["git", "diff", "-U0", "--diff-filter=AMR", base, "--",
                                       "src/**/*.cs", "data/**/*.json", "data/**/*.csv",
                                       ":(exclude)data/research/**"], text=True)
    by_path = {}
    for line in changes.splitlines():
        if line.startswith("+++ b/"):
            path = line[6:]
            by_path[path] = set()
        elif line.startswith("@@ "):
            hit = re.search(r"\+(\d+)(?:,(\d+))?", line)
            start, length = int(hit[1]) - 1, int(hit[2] or 1)
            by_path[path].update(range(start, start + length))
    blocked = False
    for path, changed in by_path.items():
        lines = Path(path).read_text(encoding="utf-8-sig").splitlines()
        for line in branches(path, lines, changed):
            print(f"::error file={path},line={line}::Country-specific runtime branch. "
                  "Use a capability, opening record, geography or an agreement instead.")
            blocked = True
        last = -10
        for line in review(path, lines, changed):
            if line - last > 3:
                print(f"::warning file={path},line={line}::Review country-specific timing ({role(path)}). "
                      "Check opening law, eligibility, repeal and transfer to other states.")
            last = line
    if blocked:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
