"""Generate regional shore access from the game atlas and GMT SRTM15 v2.7.
Usage: python3 scripts/prepare-landing-coasts.py earth_relief_10m_g.grd
Requires numpy and libnetcdf. See docs/calibration/landing-coasts.md.
"""
import ctypes as ct
import ctypes.util
from collections import defaultdict
import hashlib
import json
import math
from pathlib import Path
import sys

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
GRID_SHA256 = "4b64b4dd46d26d07c8542a46edec205c08a7b248ac8ab53610407ae4ebf2af57"


def relief(path):
    if hashlib.sha256(path.read_bytes()).hexdigest() != GRID_SHA256:
        raise ValueError("Unexpected grid version or registration")
    lib = ct.CDLL(ct.util.find_library("netcdf"))
    nc, var, scale = ct.c_int(), ct.c_int(), ct.c_double()

    def check(code):
        if code:
            raise ValueError(f"NetCDF error {code}")

    check(lib.nc_open(bytes(path), 0, ct.byref(nc)))
    try:
        check(lib.nc_inq_varid(nc, b"z", ct.byref(var)))
        check(lib.nc_get_att_double(nc, var, b"scale_factor", ct.byref(scale)))
        z = np.empty((1081, 2161), np.float64)
        check(lib.nc_get_var_double(nc, var, z.ctypes.data_as(ct.c_void_p)))
        return z * scale.value
    finally:
        lib.nc_close(nc)


def shoreline():
    # Orient all polygon edges with land to the left. Shared borders cancel.
    edges = {}
    for name in ("regions", "neutral"):
        atlas = json.loads((ROOT / f"web/public/maps/{name}.geojson").read_text())
        for feature in atlas["features"]:
            region = feature["properties"]["id"] if name == "regions" else None
            geo = feature["geometry"]
            for poly in [geo["coordinates"]] if geo["type"] == "Polygon" else geo["coordinates"]:
                for i, ring in enumerate(poly):
                    line = list(map(tuple, ring))
                    area = sum(x*v-y*u for (x,y),(u,v) in zip(line,line[1:]))
                    if (area < 0) != (i > 0):
                        line.reverse()
                    for a,b in zip(line,line[1:]):
                        if a == b:
                            continue
                        key = tuple(sorted((a,b)))
                        if key in edges:
                            del edges[key]
                        else:
                            edges[key] = (a,b,region)
    # A closed inland lake has the opposite winding from an island.
    nodes = defaultdict(list)
    for key in edges:
        for point in key:
            nodes[point].append(key)
    while edges:
        queue = [next(iter(edges))]
        part = []
        while queue:
            edge = queue.pop()
            if edge not in edges:
                continue
            part.append(edges.pop(edge))
            for point in edge:
                queue.extend(nodes.pop(point, []))
        if sum(x*v-y*u for (x,y),(u,v),_ in part) > 0:
            yield from part


def profiles(z):
    totals = defaultdict(lambda: np.zeros(4))
    for (x,y),(u,v),region in shoreline():
        if region is None or abs(x-u) > 180 or abs(x) == abs(u) == 180:
            continue
        lon, lat = (x+u)/2, (y+v)/2
        # Islands within the Caspian are exterior rings too, but do not
        # connect to the sea. The box excludes the Black Sea and Persian Gulf.
        if 46 < lon < 55.8 and 35.5 < lat < 48:
            continue
        scale = max(.1, math.cos(math.radians(lat)))
        dx, dy = (u-x)*scale, v-y
        length = math.hypot(dx, dy)
        if length == 0:
            continue

        def sample(offset):
            col = round((lon+180+offset*dy/length/scale)*6) % 2160
            row = max(0, min(1080, round((lat+90-offset*dx/length)*6)))
            return z[row, col]

        # A regional slope and shelf proxy, not a local survey of a beach.
        inland = max(0, sample(-.12), sample(-.24))
        water = min(sample(.12), sample(.24), sample(.36))
        steep = min(1, inland/500)
        shoal = max(0, min(1, (water+40)/40))
        exposed = min(1, max(0, -water/800))
        totals[region] += length*111.2*np.array([1, steep, shoal, exposed])
    return {r: dict(km=round(max(.1, t[0]), 1), steep=round(t[1]/t[0],3),
                    shoal=round(t[2]/t[0],3), exposure=round(t[3]/t[0],3))
            for r,t in sorted(totals.items())}


if __name__ == "__main__":
    data = profiles(relief(Path(sys.argv[1])))
    out = ROOT / "data/catalogs/landing-coasts-2000.json"
    out.write_text("{\n" + ",\n".join(f'  "{k}": {json.dumps(v, separators=(",",":"))}'
                                     for k,v in data.items()) + "\n}\n")
    print(len(data), "coastal regions")
