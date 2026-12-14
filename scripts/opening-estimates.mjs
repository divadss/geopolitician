// UNSD National Accounts Main Aggregates, area 408, year 2000, current prices.
// Use the conversion implicit in the two national accounts series, not a retail rate.
export const accounts = {
  PRK: { gdp: 10_607_906_976.744186, exchange: 2.15, purchasingPower: 14, satisfaction: 36 },
  COK: { gdp: 99_983_700.4837249 }, // UNSD 184
  KOS: { gdp: 1_699_721_134.3518734 }, // UNSD 412
}

// World 2000 accounting units per USD. HistoricalWorldLoader converts both
// regional output and the outstanding debt from the base scenario units.
// Details and sources in docs/calibration/audit-zemi-2000.md.
export const openingExchange = {
  AZE: .89483075 * 5000, // WDI in AZN, opening currency AZM
  ECU: 25_000, // 2000 conversion into USD, not a 1 January spot quotation
  GBR: .660930833333333,
  KOS: 1.082705081 * 1.95583, // DEM per EUR
  SLV: 8.755,
  SOM: 9571.5, // implied by the two national accounts series
  SRB: 63.1659,
  SUR: 1.32249051547874 * 1000, // WDI in SRD, opening currency SRG
}
// Only fill gaps left after loading published indicator series.
export const indicatorFallbacks = {
  PRK: { consumptionShare: .72, investmentShare: .18, grossSavingShare: .11,
    preOpeningGrowth: .005, privateCreditShare: .015 },
}
export const accountSource = {
  name: 'UNSD National Accounts Main Aggregates, GDP at current prices',
  url: 'https://unstats.un.org/unsd/amaapi/api/file/2', year: 2000,
}

// Missing from the imported regime series. These are scenario classifications
// based on the opening assembly and election catalogues, not V-Dem observations.
export const regimeFallbacks = {
  ...Object.fromEntries('AND ATG BHS BLZ DMA GRD KIR KNA LCA LIE MHL NRU PLW SMR TUV VCT WSM'
    .split(' ').map(id => [id, 'Electoral democracy'])),
  BRN: 'Closed autocracy',
  VAT: 'Closed autocracy',
}
