# World 2000

World 2000 is a browser-based observer simulation. It opens on 1 January 2000 with a full-screen political atlas, year-2000 country profiles and live economic examples in Czechia, Germany and Norway.

## Run locally

Install .NET SDK 11.0.100 or a compatible 11.0 patch and Node.js 24 LTS. From the repository root, run one command.

```powershell
powershell -ExecutionPolicy Bypass -File scripts/dev.ps1
```

On systems with PowerShell 7, run `pwsh -File scripts/dev.ps1`. Open **http://127.0.0.1:5066**. Use `-Port 5070` for another local port or `-SkipRestore` after the dependencies have been installed. The server persists the simulation in `.local/worlds.db`. The client and map load from local files, and the running application requires no hosted service.

## Follow an event

1. In **Find a country**, choose **Czechia**. Select **Central Bohemia** in the region menu or on the map.
2. While paused, advance to **1 March 2000** with two **Next month** steps. The March snapshot contains the settlement for February.
3. Open **Why did these indicators change?** and **Trace the cause** to follow the shortage back to Norway. Return to Czechia to see government support and the related government dispatch.
4. Open **Energy** to compare industrial coverage and real industry and service output under normal and disrupted deliveries. Turn on **Energy links** to see aggregate shipment relationships on the map.
5. Choose an earlier **Saved snapshot** to view the map, indicators and dispatches at that date. Return to the live view to control time again. The **Tax** panel estimates direct rate effects and delayed changes to the tax base without changing the live simulation.

The **Economy** panel shows regional jobs, hours, two measures of GDP and the difference between them. The national view shows public-service purchases, transfers, interest, debt financing and treasury cash.

In **World 2000**, turn on **2000 infrastructure** to inspect historical ports, airports, rail infrastructure and canals. Choose a map marker or use **Find a site**. Each site links to historical evidence. The Port of Hamburg and Port of Singapore also show their recorded container vessel calls for 2000.

The political atlas gives each country or territory its own color. Zoom in to see first-level regions or choose **Regions** from the map menu. Open **Dispatches** for event history. Country profiles use year-2000 World Bank data where available. The map uses modern reference boundaries.

The three live countries use documented parliamentary term lengths and first election dates. Later dates are projected under the active law. A scenario can schedule amendments by effective date.

## Verification

```powershell
pwsh -File scripts/dev.ps1 -Mode Check
```

For the browser check, run `npx playwright install chromium` from `web`, then use `pwsh -File scripts/dev.ps1 -Mode Check -Browser` from the repository root. Set `WORLDSIM_BROWSER_CHANNEL=msedge` in the environment to use a compatible local Edge installation.

```text
dotnet run -c Release --project src/WorldSim.Cli -- run data/scenarios/00-world.json 160
dotnet run -c Release --project src/WorldSim.Cli -- benchmark data/scenarios/00-world.json 36524
```

See the [original specification and implementation notes](docs/SPECIFICATION.md#implementation-notes), [implementation status](docs/STATUS.md), [Architecture](docs/ARCHITECTURE.md), [Data sources and coverage](docs/DATA.md), and [Performance](docs/PERFORMANCE.md).
