// UNSD National Accounts Main Aggregates, area 408, year 2000, current prices.
// Use the conversion implicit in the two national accounts series, not a retail rate.
export const accounts = {
  PRK: { gdp: 10_607_906_976.744186, exchange: 2.15, purchasingPower: 14, satisfaction: 36 },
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
