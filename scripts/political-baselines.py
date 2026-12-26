"""Compile dated party estimates and turnout from local research. Run from repository root."""
import csv
import hashlib
import json
import re
from pathlib import Path

catalogs = Path("data/catalogs")
research = Path("data/research/inbox")
assemblies = json.loads((catalogs / "assemblies-2000.json").read_text())
assemblies.update(json.loads((catalogs / "assemblies-2000-supplement.json").read_text()))
profiles = {}
axes = {"economic-freedom": "market", "social-progress": "progress", "civil-liberties": "liberties",
        "redistribution": "welfare", "decentralization": "devolution", "secularity": "secularism",
        "international-openness": "openness"}


def records(topic, batch):
    path, = (research / topic).glob(batch + "*/packet.json")
    return json.loads(path.read_text())["records"]


def profile(country):
    return profiles.setdefault(country, {"parties": {}})


def party(country, key):
    return profile(country)["parties"].setdefault(key, {})


# Specific studies override broad estimates on the axes they actually document.
for batch in ["world-2000-remaining", "five-european", "four-global", "europe-ches-opening",
              "cze-svk", "cze-ods", "deu-1998", "gbr-1997"]:
    for r in records("m2-party-platforms", batch):
        subject = r["subject"]["id"]
        if not subject or "/" not in subject or r.get("value") is None or r["period"]["start"] > "2000-01-01":
            continue
        country, key = subject.split("/", 1)
        if key not in assemblies.get(country, {}).get("opening", {}).get("seats", {}):
            continue
        axis = axes.get(r["metric"].removeprefix("politics.party.axis."))
        if r["metric"] == "politics.party.election.vote-share":
            axis = "votes"
        if axis:
            assert 0 <= r["value"] <= 100
            party(country, key)[axis] = r["value"]

german = {"spd": "DE2", "cdu-csu": "DE36", "grune": "DE58", "f-d-p": "DE38", "pds": "DE3"}
for r in records("m2-party-platforms", "deu-1998"):
    key = german.get(r["id"].removeprefix("deu-1998-bund-").removesuffix("-second-vote-share"))
    if key and r["metric"].endswith("second-vote-share"):
        party("DEU", key)["votes"] = r["value"]
for batch in ["ipu-turnout", "sle-parliament"]:
    for r in records("m2-elections", batch):
        if r["period"]["start"] >= "2000-01-01":
            continue
        if r["metric"] == "election.turnout":
            profile(r["subject"]["id"])["turnout"] = r["value"]
        key = r["id"].removeprefix("sle-parliament-1996-").removesuffix("-share")
        if key in assemblies["SLE"]["opening"]["seats"] and r["metric"] == "election.party-vote-share":
            party("SLE", key)["votes"] = r["value"]

with (research.parent / "ipu-opening-turnout.csv").open(encoding="utf-8") as file:
    for row in csv.DictReader(file):
        k = row["country"]
        assert row["date"] < "2000-01-01" and row["date"] == assemblies[k]["opening"]["date"]
        assert 0 < float(row["turnout"]) <= 100
        profile(k).setdefault("turnout", float(row["turnout"]))

# Exact matches to sitting groups, using pre-start parliamentary results only.
# Keep the more precise local series. Entries for the same parliamentary group add up.
shares = {}
with (research.parent / "parlgov-opening.csv").open(encoding="utf-8") as file:
    for row in csv.DictReader(file):
        k, key = row["country"], row["party_id"]
        opening = assemblies[k]["opening"]
        assert row["date"] < "2000-01-01" and row["date"][:4] == opening["date"][:4] and key in opening["seats"]
        shares[k, key] = shares.get((k, key), 0) + float(row["vote_share"])
        profile(k).setdefault("turnout", round(100 * int(row["cast"]) / int(row["electorate"]), 3))
for (k, key), value in shares.items():
    if not assemblies[k]["parties"][key].get("unaffiliated"):
        party(k, key).setdefault("votes", round(value, 3))

# Refine generic, repeated country templates only. Never change a sourced axis.
# Name clues are weak priors. Small residual variation models unknown differences.
specific = set()
for batch in ["five-european", "four-global", "europe-ches-opening", "cze-svk", "cze-ods", "deu-1998", "gbr-1997"]:
    for r in records("m2-party-platforms", batch):
        if r["period"]["start"] <= "2000-01-01" and r["metric"].startswith("politics.party.axis."):
            specific.add(r["subject"]["id"])
for k, country in profiles.items():
    groups = {}
    for key, row in country["parties"].items():
        groups.setdefault(tuple(row.get(x) for x in axes.values()), []).append(key)
    for group in groups.values():
        for key in group:
            code = k + "/" + key
            if len(group) < 2 or code in specific:
                continue
            row = party(k, key)
            name = assemblies[k]["parties"][key]["name"].lower()
            market, social, local = 0, 0, 0
            if re.search("communis|marxist|workers|socialist|labour|social democr", name):
                market, social = (-19 if "communis" in name else -10), 5
            elif re.search("christian|religio|islam|conservati|traditional", name):
                market, social = 4, -12
            elif re.search("liberal|free market|entrepreneur", name):
                market, social = 9, 6
            elif re.search("green|ecolog", name):
                market, social = -4, 14
            elif re.search("nationalist|patriot", name):
                social = -8
            if re.search("regional|federal|autonom|provinc|indigen", name):
                local = 19
            adjustments = dict(market=market, welfare=-market, progress=social, liberties=social / 2,
                               devolution=local, secularism=social / 2, openness=(social + market) / 3)
            for axis, delta in adjustments.items():
                if axis in row:
                    jitter = hashlib.sha256((code + axis).encode()).digest()[0] % 11 - 5
                    row[axis] = min(100, max(0, round(row[axis] + delta + jitter)))
            row["inferred"] = True

# Preserve country studies of pre-start splits, territorial bases and alliances.
# A party study can refine selected axes without erasing measured vote shares.
adjustments = json.loads((research.parent / "party-adjustments-2000.json").read_text(encoding="utf-8"))
for k, study in adjustments.items():
    update = study.get("politics", {})
    for key, fields in update.get("parties", {}).items():
        assert key in assemblies[k]["parties"]
        party(k, key).update(fields)
    if "landscape" in update:
        profile(k)["landscape"] = update["landscape"]

# These lists were on the ballot but won no mandate. They enter once, without
# creating seats, and can subsequently split, merge or dissolve in the game.
with (research.parent / "parlgov-challengers-2000.csv").open(encoding="utf-8") as file:
    for row in csv.DictReader(file):
        k, key = row["country"], row["party_id"]
        opening = assemblies[k]["opening"]
        assert row["date"] < "2000-01-01" and row["date"][:4] == opening["date"][:4]
        assert key in assemblies[k]["parties"] and key not in opening["seats"]
        campaign = profile(k).setdefault("landscape", {}).setdefault("campaign", {"support": {}})
        share = float(row["vote_share"])
        assert key not in campaign["support"] and not campaign.get("replace")
        assert 0 < share < 100 - sum(campaign["support"].values())
        campaign["support"][key] = share

lines = [f'  "{key}": ' + json.dumps(value, sort_keys=True, separators=(",", ":"))
         for key, value in sorted(profiles.items())]
(catalogs / "political-baselines.json").write_text("{\n" + ",\n".join(lines) + "\n}\n")
print(len(profiles), "countries,", sum(len(p["parties"]) for p in profiles.values()), "parties")
