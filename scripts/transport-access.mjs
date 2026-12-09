function position(longitude, latitude) {
  const longitudeRad = longitude * Math.PI / 180
  const latitudeRad = latitude * Math.PI / 180
  return [Math.cos(latitudeRad) * Math.cos(longitudeRad), Math.cos(latitudeRad) * Math.sin(longitudeRad), Math.sin(latitudeRad)]
}

export function createTransportAccess(sites) {
  const positions = sites.map(site => position(site.longitude, site.latitude))
  return (longitude, latitude) => {
    const [a, b, c] = position(longitude, latitude)
    let distance = 4
    for (const [u, v, w] of positions) {
      const squared = (a - u) ** 2 + (b - v) ** 2 + (c - w) ** 2
      if (squared < distance) distance = squared
    }
    const kilometres = 12_742 * Math.asin(Math.sqrt(distance) / 2)
    return Math.round(Math.exp(-kilometres / 180) * 1000) / 1000
  }
}
