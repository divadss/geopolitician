import { expect } from '@playwright/test'

// The inspector remembers expanded sections when moving between territories.
export async function expandSection(details) {
  await expect(details).toBeVisible()
  if (await details.getAttribute('open') === null) await details.locator(':scope > summary').click()
  await expect(details).toHaveJSProperty('open', true)
}

export async function chooseAdditionalSection(scope, name) {
  if (name === 'Profile') name = 'Land and population'
  if (name === 'Tax') name = 'Public finances and taxes'
  if (name === 'Services') name = 'Education and healthcare'
  const navigation = scope.getByRole('group', { name: 'Territory view' })
  const section = navigation.getByRole('button', { name, exact: true })
  // Both controls update the same document. Verify the selected tab even
  // when its menu closes while the map is drawing the new country.
  await expect(navigation).toBeVisible()
  if (!await section.isVisible()) await navigation.getByLabel('More sections').click({ noWaitAfter: true })
  await section.click({ noWaitAfter: true })
  await expect(navigation.locator('button[aria-pressed="true"] > span')).toHaveText(name)
}

export async function selectCountryOverview(page, country) {
  // The picker changes before the server confirms which territory the
  // indicators belong to. A previous panel may still be visible in between.
  const [detail] = await Promise.all([
    page.waitForResponse(response => {
      const url = new URL(response.url())
      return url.pathname === '/api/v1/worlds/world-2000' && url.searchParams.get('territory') === country
    }),
    page.locator('.country-picker').selectOption(country),
  ])
  expect(detail.ok()).toBe(true)
  await detail.finished()
  await expect(page.locator('.inspector .overview-indicators')).toBeVisible()
}
