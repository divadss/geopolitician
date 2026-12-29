"""Audit the atlas against the downloaded city catalogues. Requires openpyxl."""
import argparse
import csv
import hashlib
from pathlib import Path
from zipfile import ZipFile

import openpyxl

ATLAS = Path(__file__).resolve().parents[1] / 'data/inputs/settlements.tsv'
LIMIT = 500_000


def geonames(path):
    # PPLX normally denotes a section of a populated place. Two incorporated
    # cities in this snapshot carry the section code despite separate councils.
    with ZipFile(path) as archive, archive.open('cities500.txt') as data:
        for record in data:
            row = record.decode().split('\t')
            if row[7] != 'PPLX' or row[0] in ('6619347', '8504423'):
                yield row[0], row[1], (int(row[14]),)


def simplemaps(path):
    with ZipFile(path) as archive, archive.open('worldcities.csv') as data:
        for row in csv.DictReader(line.decode('utf-8-sig') for line in data):
            yield row['id'], row['city'], (round(float(row['population'] or 0)),)


def wup(path):
    book = openpyxl.load_workbook(path, read_only=True, data_only=True)
    try:
        for row in book['Data'].values:
            if isinstance(row[0], int):
                yield str(row[6]), row[7], tuple(round((row[i] or 0) * 1000) for i in (36, 61))
    finally:
        book.close()


def check(rows, source, path):
    with path.open('rb') as file:
        print(path.name, hashlib.file_digest(file, 'sha256').hexdigest())
    column = source.__name__
    indexed = {}
    for row in rows:
        if row[column] == '-':
            continue
        for record in row[column].split('|'):
            code, *values = record.split(':')
            if code in indexed:
                raise ValueError(f'Duplicate {column} ID {code}')
            indexed[code] = tuple(map(int, values))
    missing = []
    count = 0
    for code, name, population in source(path):
        actual = indexed.pop(code, None)
        if max(population) > LIMIT:
            count += 1
        elif actual is None:
            continue
        if actual != population:
            missing.append(f'{code} {name} {population} (atlas {actual})')
    if missing or indexed:
        raise ValueError(f'{column} changed or missing {missing}, unknown IDs {list(indexed)}')
    print(f'{column} covered all {count} qualifying records')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    folder = parser.parse_args().directory
    with ATLAS.open(encoding='utf-8', newline='') as file:
        atlas = list(csv.DictReader(file, delimiter='\t'))
    check(atlas, geonames, folder / 'cities500.zip')
    check(atlas, simplemaps, folder / 'simplemaps.zip')
    check(atlas, wup, folder / 'WUP2025-F21-DEGURBA-Cities_Pop.xlsx')
