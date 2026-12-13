# Performance baseline

## World 2000 measurements

This comparison uses commit `89398aa` as the baseline, the historical scenario (198 countries, 3,470 regions), Linux, .NET 11 Release, three .NET logical processors and a temporary SQLite database. It measures the same calendar dates on each build. Wall times are indicative on a shared machine. Byte counts are more repeatable.

| Workload | Baseline | Optimized |
| --- | ---: | ---: |
| Scenario load | 3.75 s | 3.99 s cold, 0.48 s warm |
| Daily commit, median of July 2–6 | 1,043 ms | 14.22 ms |
| Current SQLite payload on July 6 | 16.62 MB | 11.52 MB |
| World JSON on February 1, default layers | 9.07 MB | 1.74 MB |
| World JSON with regional GDP per capita | 25.06 MB | 1.84 MB |
| Complete world downloads in a paused tab over 12.5 seconds | 5 | 1 |
| Total transferred to that tab, including map assets | 6.54 MB | 1.99 MB |

The browser sample used a new Chromium context at 1,366 × 768 with the world paused on February 3. The web client requested the default layers. The first conditional request for an unchanged view returned HTTP 304 with no body. Advancing February 1 to 2 and February 2 to 3 produced updates of 284 kB and 107 kB respectively before transport compression. Costs vary with the number of changed rows.

The engine run advances six months and five days with shocks enabled. The restored World 2000 state on July 6, 2000 (revision 187) matched the original simulation across all 198 countries, 3,470 regions and the remaining world fields. Storage timings cover preparing the snapshot and committing it to SQLite. They exclude advancing time, sending notifications and fetching a view.

### Frontend follow-up

These measurements start from the optimized server and vector map in the previous table. The comparison used the same local Chromium viewport (1,366 × 768), an empty browser cache and World 2000 after one monthly advance and one day. The network counts sum Resource Timing `transferSize` for resources, including headers. They measure traffic, not elapsed loading time.

| Browser workload | Before | After |
| --- | ---: | ---: |
| First visit, resources transferred | 1,996,445 B | 888,985 B |
| Resource requests on that visit | 23 | 31 |
| Reload in the same context | 298,495 B | 237,779 B |
| Next ordinary day | 14,601 B | 7,708 B |
| Select Czechia, USA, Czechia, clear selection | 880,961 B | 163,553 B |
| DOM elements with rankings open | 4,498 | 1,044 |
| Attribute writes over three seconds of live countdown | 10,038 | 80 |

A repeat recorded 888,983 B for the first visit and 163,556 B for the same country switches. Countdown totals varied from 80 to 306 attribute writes in the two runs because the moving markers also update their positions. The countdown stops when the layout hides it or the browser tab goes into the background.

The national and regional flags and alternate emblems load as separate SVG files. Showing many at once makes more requests. The first opening of rankings in this run followed a change of date and fetched fresh figures, code and flags (189,066 B versus 121,552 B). Opening the same confirmed edition reuses the atlas response. The scroll window limits rendered rows, while filtering, comparison and CSV export still work on the complete edition. **Show all rows** exposes the whole table at once.

A second run counted MapLibre calls to `setFilter`, `setPaintProperty`, `setLayoutProperty` and `queryRenderedFeatures` during changes to the national indicator. Turning on GDP went from 104 calls to 9. Switching from GDP to unemployment went from 104 to 1. During three seconds with no new world revision the country selector went from 5,940 option writes to zero. Reopening the ranking table for the same edition went from 121,535 B to zero.

At world scale the client opts into `overview=true` to obtain totals for distant badges. The selected country keeps its detail. Zooming in, opening an individual detail or using sea regions restores the full layer. Regional metrics follow the regional map level. Power saving starts enabled on devices reporting at most two logical processors, at most 2 GB of memory, a 2G connection or data saver. The saved user choice takes precedence.

### Comparing the storage formats

Run `dotnet run -c Release --file scripts/benchmark-storage.cs` from the repository root. Add `-- --mixed-first` to reverse the starting order. The script advances one world and saves it to two disposable databases. It alternates which database goes first. Both writers use the same immutable input, page boundaries, gzip compression, checksums and SQLite recovery policy. The script checks the JSON fingerprint of both restored worlds.

| Workload | Compressed JSON | MessagePack for country and region pages |
| --- | ---: | ---: |
| Monthly commit, median of 12 | 861.51 ms | 406.01 ms |
| Daily commit, median of 10 | 14.13 ms | 14.22 ms |
| Speed change, median of eight | 3.71 ms | 3.96 ms |
| Current payload, July 6 | 17.13 MB | 11.52 MB |

The table pools two runs with opposite starting orders. Monthly median times were 763 vs 516 ms and 1,012 vs 364 ms respectively. The pooled monthly median fell by 53% and the current payload shrank by 33%. Warm-up and local disk latency matter. The first monthly write in the first run was slower with mixed encoding (967 vs 740 ms). Daily saves and speed changes showed no consistent advantage from changing the format. The daily sample writes mostly smaller JSON sections in both cases. Current payload includes the manifest and referenced compressed pages. Total disk use also includes recovery data, journals, WAL, SQLite overhead and archives.

An exploratory run changed every page to MessagePack. Its median daily commit fell from 10.29 to 7.89 ms and its monthly median from 492 to 274 ms. These are separate runs with different scheduling and warm-up. The production writer limits MessagePack to the two large monthly tables. The API, manifest, archive, journal, payments and smaller blocks use JSON. Set `Storage__PackLargeTables=false` to use JSON for all newly written pages. Existing pages remain readable in both modes.

### Storage and diagnostics

* Before upgrading, make a consistent backup of the entire SQLite database. Schema 8 reads earlier standalone and schema 7 daily snapshots. Earlier executables reject schema 8. The live manifest references checksummed blocks shared with the last recovery point. Unchanged rows reuse their pages. A clock change replaces only the manifest. Annual archives remain standalone. A paid change, its recovery point and the debit share one transaction.
* The administrator can open **Account → Server performance** to see connections, memory, full and partial responses, failed ticks and phase durations. The dashboard polls `/api/v1/admin/performance` while open and visible. Counts cover process lifetime. Median and P95 use the latest 128 samples per operation. Step timings include persistence, so the timings overlap.
* After building the server in Release and the web client, run `npm run bench:observers` in `web`. It starts a disposable test world on loopback and signs in a test administrator. Waves of 100, 500 and 1,000 SignalR clients subscribe to the same scenario. Each wave checks unchanged requests, receipt of a single update and compressed HTTP patches. Reported latencies cover the request burst after notification. This measures a shared view on one machine and excludes rendering, WAN latency and simulation time. In the 1,000-client sample all clients received exactly one notification. The 95th percentile was 280 ms for unchanged views and 1,197 ms for patches. The patch wave transferred 44.01 MB of compressed bodies in total.
* The disposable `scenario-cache` beside the database is invalidated by input and assembly changes. The first launch rebuilds it. A missing, damaged or unwritable cache falls back to the scenario loader.
* A listener on the `WorldSim.Simulation` meter can record the `worldsim.month.phase` histogram in milliseconds. Use the `phase` tag to separate opening work, services and food, tourism, trade and power, regional accounts, development, markets, society and politics.
* Unparameterized world requests keep the original response. The client opts into a layer mask and one regional metric. `X-View` identifies the public response. A matching `since` gets HTTP 304. With `since`, changes are relative to a cached response in the same branch, archive date, territory, layers, metric and overview mode. A panel switch can use `fromView` instead to change the projection within the same branch and archive scope. The browser revalidates up to five recent lightweight views. An evicted or unrelated token gets a complete view. The clock uses `X-Clock` independently. The 96 MiB server cache keeps a valid baseline for the duration of a request and retries admission once under pressure. Account information and receipts stay outside the cache.

### Reproducing the map checks

From `web`, run `npm run build` then `node verify-tiles.mjs`. The check verifies the 356 individual flag files against their source symbols. CI compares 5,439 original and generated tile encodings, covering every tile at zoom 0–5 plus samples at zoom 6–13. Each comparison includes feature order, geometry, winding, labels in feature properties and buffered edges. The large-scale worker uses original coordinates. The build adds about 59 MiB of local tile assets. Development and fictional maps retain their GeoJSON sources.

A separate comparison rendered all 356 symbols at 80 × 60 in Chromium with the original sprites and individual files. All three groups matched pixel for pixel.

The visual check used the same Chromium software renderer, 1,056 × 672 viewport and fixed cameras. Wait for map idle including label placement and hide the controls and DOM markers. Compare decoded RGB pixels. All eight settled views matched exactly. This does not measure transient frames during navigation, hardware variability or frame rate.

| View | Longitude | Latitude | Zoom |
| --- | ---: | ---: | ---: |
| World | 0 | 17 | 1 |
| Baltic coast | 16.65 | 58.4 | 5 |
| Prague | 14.43 | 50.08 | 7 |
| Fiji | 179 | −17.5 | 6 |
| Alps | 12 | 47 | 5 |
| Japan | 138 | 36 | 5 |
| Czech regional boundaries | 14.25 | 50 | 11 |
| Equator | 0 | 0 | 3 |

The Playwright performance tests compare all 13 regional metrics with the full regional API for all 3,470 regions and reconstruct a complete response from a daily update. They run against the test server's temporary database.

## Earlier small-world reference

The CLI warms the engine, times five runs in Release and reports thread-allocated bytes per simulated day. The command includes calendar transitions and monthly closing and excludes SQLite, transport and rendering.

```text
dotnet run -c Release --project src/WorldSim.Cli -- benchmark data/scenarios/00-world.json 36524
```

Reference machine: Windows 10 build 19045, Intel Core i7-7500U at 2.70 GHz, four logical processors, .NET SDK 11.0.100. Fixture: 36,524 simulated days, three countries, 16 aggregate regional records and two energy links. Use the same command and machine to compare future changes.

| Five-sample metric | Result |
| --- | ---: |
| Median throughput | 3,234,073 days/s |
| Throughput range | 2,043,358–3,270,738 days/s |
| Managed allocations | 267.3 bytes/day |

Moving monthly work after the ordinary-day return eliminated empty event builders on ordinary days. The earlier implementation that held trade flow state allocated 569.0 bytes per simulated day on the same fixture. The small-world benchmark does not establish a performance target for a fully simulated historical world.

Browser rendering loads vector and raster geometry separately from simulation data. Layer changes preserve camera and selection. Changes to thematic paints depend on the modeled indicators. Energy route geometry and markers depend on route volumes. The server limits catch-up batch size and broadcasts once per batch.

The browser tests ran in headless Microsoft Edge with a software WebGL renderer. Browser FPS, end-to-end throughput, multiple-resolution geometry and long-run on-disk database growth remain unmeasured.

## M1 monthly accounts comparison

The same machine and 36,524-day fixture completed five Release runs of each engine back to back.

| Engine | Median days/s | Range, days/s | Bytes/day |
| --- | ---: | ---: | ---: |
| Previous monthly close | 3,045,519 | 2,047,103–3,284,562 | 267.3 |
| Sector and expenditure accounts | 1,502,384 | 1,190,207–1,527,210 | 515.8 |

The expanded close records two sector accounts, prices, stocks, capital, fiscal balances and the GDP reconciliation for each month. The added cost belongs to monthly settlement. Ordinary days still share the same economic records until the next close.

## M1 staple-market comparison

The same reference machine ran both engine versions back to back with the six-region laboratory fixture for 36,524 simulated days, five warm Release samples per version.

| Engine | Median days/s | Range, days/s | Bytes/day |
| --- | ---: | ---: | ---: |
| Previous monthly close | 3,885,408 | 2,639,513–4,222,916 | 192.3 |
| Monthly close with staple trade | 1,887,623 | 1,230,693–1,970,064 | 358.0 |

This comparison includes monthly trade allocation, commodity pricing and food accounts. It excludes the web client and SQLite. The global historical scenario and larger trade networks remain unmeasured.

## M1 tourism and passenger capacity comparison

Both engines were rebuilt in Release from their respective source trees. Five warm runs used the six-region laboratory and 36,524 simulated days on the same reference machine.

| Engine | Median days/s | Range, days/s | Bytes/day |
| --- | ---: | ---: | ---: |
| Staple-market close | 1,685,689 | 1,367,971–1,782,006 | 358.0 |
| Close with tourism and passenger routes | 975,328 | 805,666–1,249,765 | 448.5 |

The expanded close assesses visitor budgets and service capacity, settles route flows and records monthly tourism accounts. This benchmark measures the engine without SQLite or browser rendering. Large passenger networks remain unmeasured.

## M1 education and healthcare comparison

Both engines were rebuilt in Release from their respective source trees. Five warm runs used the six-region laboratory and 36,524 simulated days on the same reference machine.

| Engine | Median days/s | Range, days/s | Bytes/day |
| --- | ---: | ---: | ---: |
| Close with tourism and passenger routes | 1,323,357 | 1,049,607–1,343,589 | 448.5 |
| Close with education and healthcare | 1,104,108 | 905,981–1,141,443 | 522.3 |

The expanded close records service capacity and provides a referral ledger in addition to the prior economic accounts. The measurements cover engine work and exclude database and browser costs.

## M1 civil terminal comparison

Both engines were rebuilt in Release from their respective source trees. Five warm runs used the laboratory fixture and 36,524 simulated days on the same reference machine.

| Engine | Median days/s | Range, days/s | Bytes/day |
| --- | ---: | ---: | ---: |
| Close with public services | 1,121,872 | 898,734–1,139,267 | 522.3 |
| Close with civil terminal handling | 874,424 | 812,748–933,874 | 619.1 |

The new monthly work applies capacity at both terminals, posts handled volumes and stores movement evidence. The allocation loop is skipped when every proposed movement fits both endpoints. These samples exclude database and browser costs.

## Global atlas and election calendar

The uncompressed country outline layer is 2.93 MB and the lookup directory is 0.38 MB. The 8.06 MB subdivision layer is fetched on entering the regional view. The server compresses map JSON when the client supports it. The generator preserves shared exterior arcs while simplifying both views.

The daily election check allocates event storage on a scheduled polling or law effective date. It leaves the monthly economic settlement cadence in place.

## M2 institutions and political calendars

The preceding source and the M2 engine were rebuilt locally in Release and run back to back with five measured samples after warm-up. The laboratory uses the same three-country fixture and 36,524 simulated days for both builds. The Earth runs use 200 governments, 3,470 regions and 366 simulated days. This is a headless engine measurement with monthly settlement. The Earth comparisons also include the scenario's transport accounts and public safety. The political API, SQLite storage and map rendering are outside this timing.

| Fixture and engine | Median days/s | Range, days/s | Allocated bytes/day |
| --- | ---: | ---: | ---: |
| Laboratory, preceding engine | 513,210 | 371,545–699,278 | 690.0 |
| Laboratory, M2 | 427,532 | 330,351–603,447 | 563.4 |
| Earth, preceding engine | 2,219 | 1,578–2,916 | 116,157.8 |
| Earth, M2 | 2,302 | 1,912–2,506 | 113,412.9 |

The laboratory median fell and Earth throughput was within the overlapping sample ranges. Allocations fell in both cases after replacing date predicates on ordinary days with direct calendar checks. District ballots allocate on election days. Institutional practice settles on monthly boundaries while an active transition is in progress.
