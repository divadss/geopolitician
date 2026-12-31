"""Aggregate CEPII BACI HS96 V202601 (year 2000) into World 2000 commercial profiles.
Usage: python3 scripts/trade-opening.py BACI_HS96_Y2000_V202601.csv country_codes_V202601.csv
Values are thousands of USD. Rest-of-world observations inform national profiles only.
"""
import csv
import json
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / 'data/catalogs'
PRODUCTS = ('Chemicals Medicines Polymers Paper Textiles Steel Metals Parts Machinery '
            'Electronics Chips Vehicles TransportEquipment Instruments Consumer').split()
COLUMNS = PRODUCTS + 'Food Fuel Ores HS84 HS85 HS72 HS87'.split()


def classify(k):
    ch = k // 10000
    group = k // 100
    if ch <= 24: return 15
    if ch == 27: return 16
    if ch in (25, 26, 71): return 17
    if ch == 30: return 1
    if 28 <= ch <= 38: return 0
    if ch in (39, 40): return 2
    if 44 <= ch <= 49: return 3
    if 50 <= ch <= 67: return 4
    if ch == 72: return 5
    if 73 <= ch <= 83: return 6
    if group in (8409, 8431, 8466, 8473, 8482, 8483, 8503, 8529, 8532, 8533, 8536, 8538, 8708): return 7
    if ch == 84: return 8
    if group in (8541, 8542): return 10
    if ch == 85: return 9
    if ch == 87: return 11
    if ch in (86, 88, 89): return 12
    if ch in (90, 91): return 13
    return 14


def main():
    states = set(json.loads((ROOT / 'commerce-2000.json').read_text()))
    # 490 is the BACI proxy for Taiwan. SCG is recorded under the opening union.
    ids = {'PSE': 'PSX', 'SCG': 'SRB', 'S19': 'TWN', 'ESH': 'SAH'}
    with open(sys.argv[2], encoding='utf-8-sig') as source:
        codes = {int(r['country_code']): ids.get(r['country_iso3'], r['country_iso3'])
                 for r in csv.DictReader(source)}
    rows = defaultdict(lambda: [0.] * len(COLUMNS))
    chapters = {84: 18, 85: 19, 72: 20, 87: 21}
    with open(sys.argv[1], encoding='utf-8-sig') as source:
        records = csv.reader(source)
        assert next(records) == ['t', 'i', 'j', 'k', 'v', 'q']
        for year, seller, buyer, hs, value, _ in records:
            if year != '2000': raise ValueError(year)
            a, b = codes[int(seller)], codes[int(buyer)]
            key = (a if a in states else '*', b if b in states else '*')
            code = int(hs)
            chapter = code // 10000
            if key[0] == key[1] or chapter == 93 or chapter > 97: continue
            amount = float(value)
            row = rows[key]
            row[classify(code)] += amount
            if chapter in chapters: row[chapters[chapter]] += amount
    with (ROOT / 'merchandise-2000.tsv').open('w', newline='') as out:
        writer = csv.writer(out, delimiter='\t', lineterminator='\n')
        writer.writerow(['Seller', 'Buyer', *COLUMNS])
        for (a, b), values in sorted(rows.items()):
            writer.writerow([a, b, *(round(x) for x in values)])
    print(len(rows), 'rows. No observation:', sorted(states - {c for pair in rows for c in pair}))


if __name__ == '__main__':
    main()
