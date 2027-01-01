"""Intersect historical settlement and language areas with the game's own districts.

Offline only. Requires pyshp 3 and shapely 2. See docs/COMMUNITIES.md for sources.
The scores are geographic evidence, never percentages of speakers or ethnicities.
"""

import csv
import json
import sys
from collections import defaultdict
from pathlib import Path

import shapefile
from shapely import STRtree, get_parts, make_valid
from shapely.geometry import shape, Point


def polygons(g):
    if g.geom_type == 'Polygon':
        if g.area:
            yield g
    elif g.geom_type in ('MultiPolygon', 'GeometryCollection'):
        for part in get_parts(g):
            yield from polygons(part)


def load_atlas(folder):
    for filename, tag in [('geo.zip', 'E'), ('greg.zip', 'G')]:
        with shapefile.Reader(str(folder / filename), encoding='latin-1') as source:
            for entry in source.iterShapeRecords():
                r = entry.record.as_dict()
                if not entry.shape.shapeType:
                    continue
                if tag == 'E':
                    if not r['from'] <= 2000 <= r['to']:
                        continue
                    names = [r['group']]
                else:
                    names = [r[f'G{i}SHORTNAM'] for i in range(1, 4)]
                yield tag, [s.strip() for s in names if s], entry.shape.__geo_interface__
    with (folder / 'languages.csv').open(encoding='utf-8-sig') as file:
        labels = {row['ID']: row['Name'] for row in csv.DictReader(file)}
    for entry in json.loads((folder / 'features.geojson').read_bytes())['features']:
        record = entry['properties']
        label = labels.get(record.get('cldf:languageReference'), record['name'])
        yield 'L', [label], entry['geometry']


def overlay(folder):
    world = json.loads(Path('data/scenarios/00-world.json').read_bytes())
    centers = {
        r['id']: Point(r['longitude'], r['latitude']) for c in world['countries'] for r in c['regions']
    }
    regions = json.loads(Path('web/public/maps/regions.geojson').read_bytes())['features']
    keys = [r['properties']['id'] for r in regions]
    assert set(keys) == set(centers) and len(set(keys)) == len(keys)
    shapes = [make_valid(shape(r['geometry'])) for r in regions]
    index = STRtree(shapes)
    scores = defaultdict(float)
    focus = [centers[k] if g.covers(centers[k]) else g.representative_point() for k, g in zip(keys, shapes)]
    for tag, labels, geometry in load_atlas(folder):
        if not geometry or not labels:
            continue
        for g in polygons(make_valid(shape(geometry))):
            for i in index.query(g, predicate='intersects'):
                district = shapes[i]
                overlap = g.intersection(district).area / district.area
                if overlap <= 0:
                    continue
                weight = 0.7 * overlap + 0.3 * g.covers(focus[i])
                for name in labels:
                    scores[keys[i], tag, name] += weight
    writer = csv.writer(sys.stdout, delimiter='\t', lineterminator='\n')
    for key, value in sorted(scores.items()):
        if value >= 0.005:
            writer.writerow([*key, round(min(value, 1), 4)])


if __name__ == '__main__':
    overlay(Path(sys.argv[1]))
