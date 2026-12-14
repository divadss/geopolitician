"""Rebuild the regional ground-motion sample, optionally from the original ETH archive."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import zipfile


BATCH = "gshap-1999-peak-ground-acceleration"
PACKET = Path("data/research/inbox/m5-seismic-exposure") / BATCH / "packet.json"
OUTPUT = Path("data/catalogs/seismic-hazard-1999.json")
DIGEST = "0c4b100db50a339dd79cfd0c75591d855e4f77f7752f3dcf68ac78932a2a0f47"
GRID = "https://static.seismo.ethz.ch/GSHAP/gshpub.zip"
PERIOD = {"kind": "calendar-year", "start": "1999-01-01", "end": "1999-12-31", "precision": "year"}


def require(condition, label):
    if not condition:
        raise ValueError(label)


def point(region):
    # The published ASCII grid starts at 167 W, continuing east to 193 E.
    x = math.floor(region["longitude"] * 10 + .5)
    y = math.floor(region["latitude"] * 10 + .5)
    if x < -1670:
        x += 3600
    require(-1670 <= x <= 1930 and -620 <= y <= 870, region["id"])
    return (870 - y) * 3601 + x + 1670, x / 10, y / 10


def sample(path, regions):
    require(hashlib.sha256(path.read_bytes()).hexdigest() == DIGEST, "Unexpected GSHAP edition")
    points = {point(region) for region in regions}
    selected = {i: (x, y) for i, x, y in points}
    values = {}
    with zipfile.ZipFile(path) as archive, archive.open("GSHPUB.DAT") as source:
        for index, line in enumerate(source):
            if index not in selected:
                continue
            x, y, value = map(float, line.split())
            require((x, y) == selected[index], f"Grid mismatch at row {index + 1}")
            values[index] = None if math.isnan(value) else value
        require(index + 1 == 3601 * 1491 and values.keys() == selected.keys(), "Incomplete GSHAP grid")
    return values


def record(region, value):
    index, x, y = point(region)
    key = re.sub("[^a-z0-9]+", "-", region["id"].lower()).strip("-")
    label = f"GSHAP {x:.1f}, {y:.1f}"
    return {
        "id": "gshap-1999-" + key,
        "record_set": "gshap-1999",
        "subject": {"kind": "region", "id": region["id"], "source_label": label, "mapping": "source-narrower"},
        "metric": "hazard.seismic.peak-ground-acceleration-10pct-50yr",
        "period": PERIOD,
        "status": "published-estimate" if value is not None else "unresolved",
        "value": value,
        "unit": "m_per_s2",
        "citations": [{"source_id": "eth-grid", "locator": f"GSHPUB.DAT | row {index + 1} | {label}"}],
        **({"notes": "V nejbližším uzlu je NaN. Chybějící údaj zůstává oddělený od číselné nuly."} if value is None else {})
    }


def extract(path, regions):
    values = sample(path, regions)

    def source(key, publisher, title, url):
        return {"id": key, "publisher": publisher, "title": title, "url": url, "accessed_on": "2026-12-14"}

    return {
        "schema_version": 1,
        "task_id": "m5-seismic-exposure",
        "batch_id": BATCH,
        "state": "ready",
        "summary": "GSHAP 1999. Odhad špičkového zrychlení podloží pro 10% pravděpodobnost překročení během 50 let. Rok označuje vydání mapy. Přiřazení nejbližšího bodu souřadnicím regionu a výběr prahu jsou herní odhady.",
        "sources": [
            {**source("eth-grid", "ETH Zürich, Swiss Seismological Service", "GSHAP global numerical grid, GSHPUB.DAT", GRID),
             "edition": "GSHAP 1999, SHA-256 " + DIGEST},
            source("giardini", "Giardini, Grünthal, Shedlock and Zhang (1999)", "The GSHAP Global Seismic Hazard Map",
                   "https://static.seismo.ethz.ch/GSHAP/global/global.html"),
            source("gfz", "GFZ Helmholtz Centre for Geosciences", "Global Seismic Hazard Assessment Program",
                   "https://www.gfz.de/en/gshap"),
            source("uba", "Umweltbundesamt (2022)", "GSHAP legend and peak ground acceleration scale, figure 3-5, page 41",
                   "https://www.umweltbundesamt.de/system/files/medien/479/publikationen/texte_146-2022_evaluation_of_the_environmental_hazard_potentials_involved_in_the_extraction_of_abiotic_primary_raw_materials_-_a_method_for_a_site-related_approach.pdf#page=41")
        ],
        "records": [record(region, values[point(region)[0]]) for region in regions],
        "open_questions": [
            "Ověřit hustotu osídlení a polohu sídel vůči jednotlivým uzlům, místní podloží a zranitelnost staveb.",
            "Dohledat dobové pokrytí oblastí s prázdným uzlem. Přesná nula ve zdroji sama o sobě nedokazuje bezpečnost."
        ]
    }


def build(packet, regions):
    require(packet["task_id"] == "m5-seismic-exposure" and packet["batch_id"] == BATCH and packet["state"] == "ready", BATCH)
    require(any(s["id"] == "eth-grid" and s["url"] == GRID and DIGEST in s["edition"] for s in packet["sources"]), GRID)
    by_id = {r["id"]: r for r in regions}
    rows = packet["records"]
    require(len({r["id"] for r in rows}) == len(rows) == len(by_id), "Duplicate or missing samples")
    require({r["subject"]["id"] for r in rows} == by_id.keys(), "Region mismatch")
    output = {}
    for row in rows:
        key = row["subject"]["id"]
        value = row["value"]
        require(row == record(by_id[key], value), key)
        if value is not None:
            require(type(value) in (float, int) and 0 <= value <= 9.78, key)
            output[key] = value
    require(len(output) == 3429 and output["JP-13"] == 4.03565 and output["CZ-10"] == .26, "Reference samples")
    return dict(sorted(output.items()))


def save(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes((json.dumps(data, ensure_ascii=False, allow_nan=False, indent=2) + "\n").encode("utf-8"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--grid", type=Path, help="Re-extract the packet from gshpub.zip")
    parser.add_argument("--output", type=Path, default=OUTPUT)
    args = parser.parse_args()
    world = json.loads(Path("data/scenarios/00-world.json").read_text(encoding="utf-8-sig"))
    regions = sorted((r for country in world["countries"] for r in country["regions"]), key=lambda r: r["id"])
    data = extract(args.grid, regions) if args.grid else json.loads(PACKET.read_text(encoding="utf-8-sig"))
    catalog = build(data, regions)
    if args.grid:
        save(PACKET, data)
    save(args.output, catalog)
    print(f"{len(catalog)} samples, {len(regions) - len(catalog)} absent, {sum(v > 2.4 for v in catalog.values())} high")
