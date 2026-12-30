"""Build the Web Mercator depth layer from Natural Earth's public-domain 1:10m contours.
python bathymetry.py /path/to/ne_10m_bathymetry_all.zip
https://naturalearth.s3.amazonaws.com/10m_physical/ne_10m_bathymetry_all.zip
"""
import sys
import struct
import zipfile
import numpy as np
from scipy.ndimage import gaussian_filter
from PIL import Image, ImageDraw

size = 2048
grid = np.zeros((size, size), dtype=np.float32)
with zipfile.ZipFile(sys.argv[1]) as archive:
    for name in sorted(archive.namelist(), reverse=True):
        if not name.endswith('.shp'):
            continue
        data = archive.read(name)
        depth = int(name[:-4].split('_')[-1])
        offset = 100
        level = Image.new("L", (size, size))
        draw = ImageDraw.Draw(level)
        while offset < len(data):
            length = struct.unpack_from('>i', data, offset+4)[0] * 2
            start = offset + 8
            offset = start + length
            if struct.unpack_from('<i', data, start)[0] != 5:
                continue
            count, n = struct.unpack_from('<ii', data, start+36)
            starts = np.frombuffer(data, dtype='<i4', offset=start+44, count=count)
            points = np.frombuffer(data, dtype='<f8', offset=start+44+4*count, count=2*n).reshape(n,2)
            x = size * (points[:,0]+180)/360
            y = size * (1-np.arcsinh(np.tan(np.radians(points[:,1].clip(-85.05113,85.05113))))/np.pi)/2
            for i, j in zip(starts, list(starts[1:])+[n]):
                if j-i < 3:
                    continue
                sign = (x[i:j-1]*y[i+1:j]-y[i:j-1]*x[i+1:j]).sum()
                draw.polygon(list(zip(x[i:j],y[i:j])), fill=int(sign>0))
        grid[np.asarray(level)>0] = depth
# Preserve the shelf break while softening individual deep contours.
value = np.interp(grid,[0,200,1000,3000,5000,10000],[0,6,12,22,28,31])
smooth = gaussian_filter(value, 2.4)
raster = Image.fromarray(np.rint(smooth).astype('uint8'),mode='P')
raster.putpalette([int(np.interp(i,[0,6,16,31],row)) for i in range(32)
                   for row in ([177,146,101,63],[213,195,160,119],[211,204,182,154])])
raster.save('public/maps/bathymetry.png',bits=8,optimize=True)
