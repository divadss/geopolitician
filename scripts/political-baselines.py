"""Compile dated party estimates and turnout from local research. Run from repository root."""
import json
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

lines = [f'  "{key}": ' + json.dumps(value, sort_keys=True, separators=(",", ":"))
         for key, value in sorted(profiles.items())]
(catalogs / "political-baselines.json").write_text("{\n" + ",\n".join(lines) + "\n}\n")
print(len(profiles), "countries,", sum(len(p["parties"]) for p in profiles.values()), "parties")
