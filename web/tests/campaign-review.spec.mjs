import { test, expect } from '@playwright/test'
import { groupCampaigns } from '../src/campaignReview.ts'
import { RouteSource, supplyRoutes } from '../src/map-routes.ts'

test('independent declarations against a common state keep their own reports', () => {
  const episodes = [
    { id: 'one', sideA: 'B', sideB: 'A', initiator: 'A' },
    { id: 'two', sideA: 'C', sideB: 'B', initiator: 'C' },
    { id: 'three', sideA: 'B', sideB: 'C', initiator: 'B' },
  ]
  expect(groupCampaigns(episodes)).toEqual([
    { key: 'B', rows: episodes.slice(0, 2) },
    { key: 'C', rows: episodes.slice(2) },
  ])
})

test('the supply layer shares hubs, splits sea links at the date line and clears on close', () => {
  const routes = new RouteSource()
  const regions = { a: 175, b: -176, c: -160 }
  const lookup = id => ({ id, latitude: 10, longitude: regions[id] })
  supplyRoutes(routes, [
    { country: 'A', mode: 'port', regions: ['a', 'b'] },
    { country: 'C', mode: 'land', regions: ['b', 'c'] },
  ], lookup)
  const batches = []
  const source = { updateData: d => batches.push(d) }
  routes.publish(source)
  expect(batches[0].add.filter(f => f.geometry.type === 'Point')).toHaveLength(3)
  expect(batches[0].add.find(f => f.geometry.type === 'MultiLineString').geometry.coordinates).toHaveLength(2)
  supplyRoutes(routes, [], lookup)
  routes.publish(source)
  expect(batches[1].remove).toHaveLength(5)
})
