# World 2000

World 2000 is a browser-based observer simulation. It opens on 1 January 2000 with a full-screen political atlas and live economies for 198 governments across 3,470 model regions.

## Run locally

Install [.NET SDK 11.0.101](global.json) or a later 11.0.1xx patch and [Node.js 26.15.1 LTS](.node-version). CI uses [npm 12.2.3](web/package.json). To match it locally, run `npm install --global npm@12.2.3` in your Node.js environment. The calibration scripts use [Python 3.15.3](.python-version).

From the repository root, run the following command.

```powershell
powershell -ExecutionPolicy Bypass -File scripts/dev.ps1
```

On systems with PowerShell 7 (tested with 7.7.1), run `pwsh -File scripts/dev.ps1`. Open **http://127.0.0.1:5066**. Use `-Port 5070` for another local port or `-SkipRestore` after the dependencies have been installed. The server persists compatible saves in `.local/worlds.db`. The client and map load from local files, and the running application requires no hosted service.

The local world is available to observe immediately. For [local Google sign-in](docs/ACCOUNTS.md#google-pro-místní-hru), register `http://127.0.0.1:5066/signin-google` as a redirect URI, download the web client JSON, run `./scripts/configure-google.ps1` in PowerShell, then restart the server. [Administrator access and other providers](docs/ACCOUNTS.md) are configured separately.

The archive retains every annual checkpoint by default. Set `Archive__RetainedCheckpoints` to a positive integer before starting the server to retain just that many annual checkpoints per branch.

Signed-in players can spend accumulated daily credits on live country and regional statistics in World 2000. See the [Czech guide to prices, effects and administration](docs/INTERVENTIONS.md).

Open **Account → My state** in World 2000 to compare regions, design a flag and choose a path to independence. The government you establish determines your office and its powers. See the [Czech guide to founding and governing a state](docs/PLAYER-STATES.md).

## Explore the atlas

Press **Ctrl+K** or **⌘K** to find a place, indicator or report. Try a country code or part of a name. On a phone, tap the magnifying glass. When reading a country report, use **Contents** to jump to a chapter or the nearby search button to look up an indicator.

Press **?** or open **Preferences → Keyboard shortcuts** to jump between the map, the country picker, an open detail and the bottom bar. The guide also lets you disable single-key shortcuts. Hold **H** to hide markers temporarily or press **V** to restore the previous layer configuration. Save your own configurations under **Map layers**.

Use **Watchlist** to select two to five countries for comparison. In **Rankings**, filter the indicators and export your selection as CSV. [Observer guide in Czech](docs/OBSERVER.md)

Only an administrator can pause the shared clock. In a live view an administrator can also opt into **Preferences → Pause on new reports**. This option is off by default and only applies while that live tab receives updates. Opening an archived date never pauses the simulation.

## Read the world journal

Open **Journal** next to **Events** in World 2000. The newspaper groups confirmed reports into daily, weekly or 31-day editions. Change the end date to browse earlier reports, filter by country or section, sort by date or importance, or open a headline to inspect its location and cause.

Use **Compare & trends** to follow up to five countries. Enlarge the chart and move the date slider to read exact monthly values and changes from the start of the period. For one country, overlay a second indicator to compare both series relative to their starting values when both are positive. The journal loads up to 600 published months by default. Choose **All history** to retrieve older published months as well. The profile below the chart shows the latest cabinet decision, age estimates, diplomatic priority, industrial supplies and technology milestones for the selected snapshot. In an existing save the graph starts with the first monthly close after the upgrade. [Model assumptions](docs/M5.md#vývoj-zemí-a-deník)

## Follow an event

1. Choose **Czechia** in the country picker at the top of the atlas. Select **Central Bohemia** in the region menu or on the map.
2. Use a view with at least two completed months. For a fresh local game, an administrator can press **Next month** twice while paused to reach **1 March 2000** and view February’s accounts.
3. Where available, open **Why did these indicators change?** and choose **Trace the cause** to follow an earlier event. Return to Czechia to check government support and related reports.
4. Open **Energy** to see coverage, stocks and deliveries under regional contracts. After the first monthly close, **Energy trade and routes** lets you select a fuel, electricity or network utilisation to show schematic routes for the country. Choose **List only** to hide them.
5. Use **Saved snapshot** to inspect the state recorded on 1 January of an archived year. Return to the live view for current figures. **Public finances and taxes** shows rates and collections.

The simulation evaluates 500 seeded event types at the monthly close. Confirmed events and their effects appear in **Events**. [Event rules](docs/M5.md#pseudonáhodné-události)

The world starts from year-2000 national statistics and uses estimates for gaps in coverage. **Overview → Population change** groups births, ordinary deaths, migration and displacement. Monthly totals appear after the first settlement. **Economy** shows regional jobs, hours, two measures of GDP and currency information. At country level it also shows public-service purchases, transfers, interest, debt financing and treasury cash.

In **World 2000**, turn on **Infrastructure** under **Map layers** to inspect historical ports, airports, rail infrastructure and canals. Choose a map marker or use **Find a site**. The Port of Hamburg and Port of Singapore also show their recorded container vessel calls for 2000.

Open an active battle marker to inspect the parties, the daily balance and the regional impact report. The country’s Diplomacy panel includes conflicts, ceasefires and closed battles. Country panels include **Diplomacy** for voting, agreements and aid and **Military** for personnel and defense expenditure. [Defense and diplomacy documentation](docs/M4.md)

In **Diplomacy → Trade dispute settlement**, WTO membership determines access to consultations. The fictional laboratory lets you try each step with the West Bay case under Vesper and Arvenia. Confirm a settlement from both governments or request a panel after the applicable deadline.

In the **Fictional conflict laboratory**, advance a month and open Vesper or West Bay to inspect permanent arrivals, departures and confirmed route totals. The **Net migration per 1,000 residents** map indicator shows the settled monthly balance.

At world scale, flags with personnel totals open national military profiles. Zoom in or select a country for regional markers. Click a regional marker to inspect the formations and equipment in that region. Click a fleet badge with an anchor and a flag to see that country's naval personnel, vessels and formations in the selected area. Open the country's **Military** view for its total force and inventory. In World 2000, [Production and deliveries](docs/ARMAMENTS.md) tracks factory workloads, imports, licensed production and equipment entering service.

In **World 2000**, turn on **Sea regions** under **Map layers** to see the maritime grid. Governments decide all formation and fleet journeys automatically. Click a colored arrow to follow a journey. Solid lines show the route covered and dashes show the remaining itinerary. The army panel reports progress and delays.

In **World 2000 → Map layers**, turn on **Nuclear situation** or **Ammunition losses**. The map legend opens reports for the whole world. Underlined country codes indicate a public no-first-use pledge. A dashed underline marks a pledge under review. Open **Diplomacy** for government decisions or **Military** to compare five ammunition stocks, consumption and losses.

Select a country marker and expand **Regional stocks** to zoom to a region. Each storage marker shows the number of warheads remaining in that region. Select it to see available, secured and destroyed warheads and the last recorded damage. **Military → Nuclear warheads** also tracks national use and dismantlement. See [opening estimates](docs/calibration/warhead-estimates.md) and [policy and accounting assumptions](docs/calibration/nuclear-policy.md).

Select **Fictional conflict laboratory** in the scenario picker to follow an occupation and a peace settlement. At the opening, the Highlands marker shows two nuclear warheads. Advance to 1 February 2000 to inspect the incident dispatches, remaining reserve and occupied Industrial Valley. Use **Diplomacy** during the occupation to propose returning or ceding Industrial Valley. Open the other government's diplomacy view to accept or decline. After peace, a cession appears on the map when it takes effect at the monthly boundary.

The political atlas gives each sovereign country its own color. Overseas and autonomous territories appear under their sovereign country. Select Denmark and then Greenland to open Greenland’s regional profile. The map wraps continuously as you drag east or west. Country and region names appear directly on their territories and grow as space becomes available. Zoom in to see first-level regions or choose **Regions** from the map menu. Slovenia and Latvia each have six game regions. Small countries with dense local subdivisions use larger regional groups. Choose **Show on map** in a territory profile to center that location. On compact screens the profile closes to reveal the map. Open **Dispatches** for event history, search by text or territory and use **Clear filters** to see all available reports. Press Escape to dismiss the active panel. Country and regional panels always show the selected simulation date. The map uses modern reference boundaries.

The [calibration guide](docs/calibration/README.md) links to the latest World 2000 runs and archived comparisons. The [indicator audit](docs/calibration/world-domains.md) covers country-level history, accounting checks, rare events and offline parameter experiments.

Documented parliamentary rules drive the election calendar where configured. A scenario can schedule amendments by effective date. Data sources and calibration assumptions are recorded in the repository documentation.

Choose **Physical** or **Combined** to see landscape names and switch between relief, land cover and climate zones. In **Map layers**, toggle rivers, lakes, names and borders. Turn on **Settlements** and select a city label to open its region.

Historická data k dohledání a postup rešerše bez buildu jsou v [zadání pro rešerši](data/research/README.md).

## Verification

```powershell
pwsh -File scripts/dev.ps1 -Mode Check
```

The check runs xUnit v3 through Microsoft.Testing.Platform. To select a test class, use `dotnet test --project tests/WorldSim.Tests -c Release --filter-class WorldSim.Tests.SimdTests`.

The web check runs TypeScript 7.1.2 (`@typescript/native`) on the Vite configuration and client modules that do not import Vue components directly. The full client, including Vue templates, is checked by `vue-tsc` with TypeScript 6.0.3. Both `vue-tsc` and ESLint still need the JavaScript compiler API. Version 3.4.4 is the last `vue-tsc` release with a stable Volar dependency chain. Version 3.4.5 pins Volar 2.5.0-alpha.3.

For the browser check, run `npx playwright install chromium` from `web`, then use `pwsh -File scripts/dev.ps1 -Mode Check -Browser` from the repository root. Set `WORLDSIM_BROWSER_CHANNEL=msedge` in the environment to use a compatible local Edge installation.

```text
dotnet run -c Release --project src/WorldSim.Cli -- run data/scenarios/00-world.json 160
dotnet run -c Release --project src/WorldSim.Cli -- audit data/scenarios/00-world.json 3653
dotnet run -c Release --project src/WorldSim.Cli -- benchmark data/scenarios/00-world.json 36524
```

The [simulation audit](docs/AUDIT.md) checks each monthly close in an isolated run and reports discrepancies as JSON. It exits with code 1 if any check fails.

See the [original specification and implementation notes](docs/SPECIFICATION.md#implementation-notes), [implementation status](docs/STATUS.md), [Architecture](docs/ARCHITECTURE.md), [Data sources and coverage](docs/DATA.md), and [Performance](docs/PERFORMANCE.md).
