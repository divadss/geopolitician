export const physicalLayers = {
  climate: {
    label: 'Climate zones',
    colors: {
      Tropical: '#4e9e9d', Arid: '#d9ac69', Temperate: '#7fa55f', Continental: '#807fb0', Polar: '#d8e5ee',
    },
  },
  'land-cover': {
    label: 'Land cover',
    colors: {
      Forest: '#3e734f', Cropland: '#b8af62', 'Shrubland and grassland': '#739453',
      'Wetland vegetation': '#4d8e85', 'Bare ground': '#c5a77f', Water: '#365e79',
      'Snow and ice': '#e5ecee', 'Built-up land': '#ad7769',
    },
  },
} as const

export type PhysicalLayer = keyof typeof physicalLayers

export const waterColors = { rivers: '#5b9ab2', lakes: '#284755' } as const
