# Performance baseline

[War workloads, deterministic checks and live view protocol](PERFORMANCE-WAR.md)

[Daily publication latency and the one-day preparation benchmark](PERFORMANCE-DAY.md)

## Current load target

Size World 2000 for **20 simultaneous observers**. This is a performance target. The application does not cap admission at 20. Prioritize a shared world overview and 20 separate country details on a two-core server. Keep larger loads as optional stress tests. Keep the 192 MiB view cache unless measurements at this concurrency justify changing it.

From `web` after a Release build, run each check separately on an available CPU pair.

```bash
export DOTNET_PROCESSOR_COUNT=2
taskset -c 0,1 npm run bench:observers
taskset -c 0,1 npm run bench:observers -- --push
taskset -c 0,1 npm run bench:observers -- --countries
```

The first two runs use the same overview via conditional HTTP and SignalR respectively. The third uses 20 separate selections over HTTP, each with its own view token. The fixture starts a disposable world, advances to February 1, 2000 and connects 20 observers. It checks five daily steps and a monthly close, including unchanged HTTP reads before each command. Every client must receive exactly one update per command. The benchmark checks the number of distinct views, projections and patches and rejects unexpected full downloads. Report the monthly close separately from daily steps. Timings cover local transport and exclude browser rendering.

One local run of each mode on two logical CPUs, .NET 11 Release, Node 24, gzip and the default cache gave the following command-to-delivery timings. Each daily figure is the median of five wave P95s. Monthly figures are single readings, including simulation and persistence.

| 20 observers | Daily P95 | Monthly close P95 |
| --- | ---: | ---: |
| Shared overview, HTTP | 127 ms | 2,564 ms |
| Shared overview, SignalR | 99 ms | 2,978 ms |
| Separate countries, HTTP | 299 ms | 2,625 ms |

For the separate countries, the same test against `f6736ae` gave 355 ms daily and 2,642 ms at the monthly close. The map now filters the naval inventory to submarines and aircraft carriers before regional distribution. A separate comparison of 21 views on seven dates found the same data after excluding run IDs, branch IDs and live clock readings. These local samples do not establish production latency guarantees.

## World 2000 network traffic

The baseline is `b5df211`. The updated client opts into scoped food and transport, marker spans, profile validation and a single-country comparison. Both builds use JSON. We ran three fresh SQLite worlds per version on the same pair of logical CPUs (Linux, .NET 11 Release, Node 24, loopback). The table gives median compressed HTTP response bodies in decimal kB, excluding headers, commands, assets and verification copies. The client requests Brotli. Branch and view identifiers vary between runs.

| Workload | Baseline kB | Updated kB | Reduction |
| --- | ---: | ---: | ---: |
| Open food from Czechia on February 1 | 836.57 | 2.04 | 99.8% |
| Refresh that panel on February 6 after switching views | 1,008.35 | 11.91 | 98.8% |
| February 6 to March 1 with the panel open | 979.92 | 142.62 | 85.4% |
| Five daily zoomed map updates | 132.25 | 33.79 | 74.4% |
| Five global transport updates in the same rotation | 895.80 | 31.26 | 96.5% |
| Comparison for Czechia on February 1 | 119.02 | 1.43 | 98.8% |
| Six daily profile checks for Czechia | 16.44 | 2.44 | 85.1% |
| Mixed workload including first loads | 4,905.31 | 1,142.44 | 76.7% |

The mixed total ranges were 4,905,292–4,905,308 and 1,142,434–1,142,572 bytes. Each trial starts on January 1, 2000 and advances a month, five days and another month. It includes a Czechia → Germany → Czechia switch, atlas data and the first full overview, zoomed and global transport loads. Returning to Czechia on the same day produced HTTP 304 in both versions. Five full zoomed reads independently checked the reconstructed markers in order. Those reads affect cache pressure. All three size targets in the [original plan](OPTIMALIZACE-PRENOSU.md) passed on every run. The profile returned one body and five HTTP 304s. The opening overview stayed near 77 kB.

A separate same-revision check on March 1 fetched the entire layer-8 response for Czechia, including unrelated world fields. Global transport took 467.12 kB, domestic terminals with connected routes took 167.88 kB and the Prague airport view took 183.34 kB. The airport retains its directory for nearest-terminal and scheduled-route queries. Enabling the map overlay still asks for all movements.

Median elapsed time summed across the mixed reads fell from 4.00 s to 3.26 s. Median monthly command times were 4.55 and 2.67 s before, 5.05 and 2.79 s after. The first monthly command precedes any scoped request. Shared-host timings varied and three runs cannot establish a change in simulation speed. Process RSS after sampling stayed below 760 MiB in these runs. This was an end-of-run reading, not a peak or a hard process limit.

A follow-up with the new row weights varied only `LiveViews__CacheMiB`. At 96 MiB one food baseline was missing and the workload reached 1,299,903 bytes. At 128 and 192 MiB all baselines survived (1,142,414 and 1,142,441 bytes). The 192 MiB default leaves more space for concurrent views. The 128 MiB option matched its transfer volume in this single-client run. The old server at 96 MiB also lost two global transport baselines during the rotation.

### Repeating the measurements

Build both versions in Release. In the updated `web` directory, set `BASELINE_DLL` to an absolute path to the original server assembly. Use an available CPU pair in place of 0,1 if needed. Run each command separately without a concurrent test suite.

```bash
export DOTNET_PROCESSOR_COUNT=2
WORLDSIM_TEST_SERVER="$BASELINE_DLL" taskset -c 0,1 node tests/bench-traffic.mjs --legacy
taskset -c 0,1 node tests/bench-traffic.mjs
taskset -c 0,1 node tests/bench-observers.mjs --medium
taskset -c 0,1 node tests/bench-observers.mjs --medium --push
```

The traffic script emits JSON Lines. Each call records label, status or patch, bytes, elapsed milliseconds and the full-view reason when available. `RUNS` defaults to three. The observer commands run once each. Repeat them with `WORLDSIM_TEST_SERVER` for the baseline.

### Wire compatibility

* `localFood=true` filters food routes by either endpoint in the selected territory. `localTransport=true` selects terminal activity, movements, counterpart terminals and maritime ledgers. `site` selects an infrastructure detail. These are part of the view scope.
* `X-Marker-Spans: 1` permits a zoomed HTTP patch to copy runs of equal markers by destination index, source index and count. The client verifies the baseline, coverage and bounds and retries once without a token on failure.
* `X-Journey-Fields: 1` negotiates per-field HTTP updates for movements. The server matches country, formation and order. The optional `order` array maps new positions to old rows, with -1 for a new departure in `items`. After reordering, `fields` applies by destination index. A client without this header continues to receive the full changed list. Shared live patches use version 2. Older subscribers receive invalidations and can still refresh over HTTP.
* `/pulse` returns the selected ranking row and comparison counts from the full edition. The entire table is still available for rankings, thematic maps and observer tools. The profile endpoint validates the serialized content and branch with a weak ETag. The browser separates scenario, branch, selection and archive date.
* `X-View-Full` distinguishes initial loads, missing baselines, incompatible scopes and size fallbacks. Each cache entry is charged for its projected rows. The budget can be set with `LiveViews__CacheMiB` between 16 and 1,024 MiB. It applies to the shared view cache only.

### Shared live overview at two concurrency levels

Each cell is the median of three independent runs. The 100 observers received February 2, the 500 received February 3. Compare versions within each row because the amount of change differs by day. Delivery time starts at the command and ends when 95% of observers have the update. Bytes count gzip bodies or SignalR payloads, excluding framing and headers.

| Observers and method | Before kB | After kB | Before P95 ms (range) | After P95 ms (range) |
| --- | ---: | ---: | ---: | ---: |
| 100 HTTP | 1,627.2 | 1,627.8 | 847 (827–923) | 833 (660–948) |
| 100 SignalR | 1,626.9 | 1,627.1 | 1,032 (875–1,095) | 1,014 (963–1,084) |
| 500 HTTP | 3,043.0 | 3,046.0 | 489 (364–590) | 638 (373–697) |
| 500 SignalR | 3,046.0 | 3,047.0 | 547 (471–582) | 469 (446–554) |

The public overview still uses the same payload. All notifications arrived exactly once and unchanged HTTP reads had empty bodies. The 500-client HTTP median increased by 149 ms. The two slower runs spent 614 and 583 ms in the HTTP response wave itself. Both ranges overlap and the third updated run completed in 373 ms. This setup runs clients and server on the same pair of CPUs. It cannot separate client contention from server latency. The measurements do not support extending push to other views or claiming a general speedup.

### Latency follow-up for 500 observers

The previous comparison had one wave of 500 observers in each run, on February 3. Repeating that wave on the same pair of CPUs gave 565 ms for `b5df211` and 608 ms for `a4343ae`, down from a gap of 149 ms to 43 ms. The HTTP phase alone was 491 and 488 ms respectively. The earlier gap varied with load. Both versions performed the same expensive work before any client could receive the new view.

* The oldest day of the 50 recent reports often includes the entire monthly settlement. The server repeatedly fetched, decoded and sorted that day's reports. It now reuses a single cutoff edition per runner, validated against the branch, date and latest visible event revision. It retains the first 50 groups and all reports that can merge with newer groups. Rendering still uses the scenario at the viewed date.
* The unselected overview now computes regional personnel markers directly. This avoids assembling station, fleet and equipment details that the overview discards. Selected-country and zoomed views retain those details.
* A late concurrent request rechecks the patch cache inside the shared computation. The benchmark checks for exactly one projection and one patch per step.

An independent diagnostic build timed February 3 with local probes around each stage. The journal fell from 216.5 to 21.9 ms and marker preparation from 113.3 to 2.7 ms. Total projection time fell from 372.9 to 57.3 ms. Allocations recorded on the projection thread fell from 52.7 to 5.5 MiB. Patch generation and gzip together took about 2 ms on each build. These single diagnostic samples locate the costs. The repeated tests below used uninstrumented server binaries.

Three fresh runs per build, two logical CPUs shared by server and clients, .NET 11 Release, Node 24, loopback and gzip. Each run advanced to February 1, 2000, used 100 observers on February 2, then kept 500 connected for February 3–7. Each wave also checked for empty HTTP 304 responses. The figures are medians of per-wave P95s in milliseconds. Each phase has its own median. Delivery starts at the command and includes the simulated step, notification and transport. HTTP requests start once all observers have received the notification. Repeated waves in one process share warm caches.

| 500 observers | Before (`a4343ae`) | Updated |
| --- | ---: | ---: |
| February 3 HTTP delivery, three runs | 608 (483–626) | 298 (236–321) |
| February 3 HTTP response wave alone | 488 | 187 |
| February 3–7 HTTP delivery, 15 waves | 462 (240–690) | 228 (130–321) |
| February 3–7 HTTP response wave alone | 410 | 152 |
| February 3–7 SignalR delivery, 15 waves | 325 (127–473) | 158 (65–311) |

A separate equivalence check compared the parsed public views against `a4343ae` on February 1–6 and March 1. All 21 views matched, including journal order and marker anchors. Each date covered the unselected overview, USA overview and zoomed map. Only run and branch IDs, speed measurements and fractional clock progress were excluded.

The median February 3 HTTP payload was 3.046 MB before and 3.044 MB after across 500 observers. The 100-observer HTTP delivery median fell from 880 to 596 ms. Run `taskset -c 0,1 node tests/bench-observers.mjs --repeat-500` in `web` with `DOTNET_PROCESSOR_COUNT=2`, then repeat with `--push`. Set `WORLDSIM_TEST_SERVER` to the baseline DLL for comparison. These timings describe this workload on a shared host. Performance varies with the simulation date and connected views.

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

### Browser startup and country details

A local Chromium sample used SwiftShader at 1,366 × 768 with reduced motion and a fresh browser context for each of six opening visits, alternating Czech and English. The same Release server served both clients. The baseline was the frontend at `f6736ae`. Figures below are medians. Startup ended when the first national badge appeared in the DOM. The overview request count includes cancelled requests.

| Measurement | Before | After |
| --- | ---: | ---: |
| Initial overview requests per visit | 2 | 1 |
| First national badge | 894.5 ms | 800.5 ms |
| First atlas character, Czech | 67.6 ms | 1.2 ms |
| First atlas character, English | 19.3 ms | 1.5 ms |
| Change event to indicator DOM, 24 selections | 73 ms | 51 ms |
| Change event through two subsequent animation frames | 110 ms | 113 ms |

The search measurement dispatched `p` 150 ms after the directory and places were available and ended after Vue's microtask. Typing before the idle callback can still incur indexing work. Each visit selected Czechia, USA, China and Czechia after closing search. The header appears immediately and the body waits for the selected projection. The old panel could show aggregate data first. The first selection through two frames rose from 154 to 165 ms and later selections fell from 107 to 101 ms. Frame timing varied substantially, with outliers over two seconds in both builds. These results do not establish an overall rendering speedup.

### Repeatable browser workload

Build the Release server and production web assets first. Run these commands separately from `web`. Keep the old JSON when rebuilding the client and pass it to the same workload with `--compare`.

```bash
npm run bench:frontend -- --seconds 30 --output /tmp/atlas.json
npm run bench:frontend -- --seconds 180 --war --output /tmp/atlas-war.json
npm run bench:frontend -- --seconds 30 --compare /tmp/atlas.json
npm run bench:frontend -- --seconds 180 --war --compare /tmp/atlas-war.json
npm run bench:frontend -- --seconds 180 --war --advance --output /tmp/atlas-days.json
```

Each run opens a fresh local World 2000, searches for Praha and cycles through Czechia, the USA, China, Uganda and Palau. It warms up once per country, then measures at least 15 switches. The timer starts with the selector change. `sync` includes the first microtask, `dom` ends when the overview indicators are replaced and `frames` waits another two animation frames. These callbacks include scheduling delays and do not measure screen presentation directly. The report also includes time to the first badge, search time, long tasks and two garbage-collected JavaScript heap samples.

The optional war workload replaces the map overlays in full browser responses with 240 moving units and 60 battle sites. By default it exercises the rendering path without issuing game commands. It includes local interception and JSON processing and cannot measure server combat throughput. Compare only runs with the same mode, browser version and comparable hardware. The comparison fails for a slowdown exceeding 30% plus 15 ms in any median or in the 95th percentile of DOM time. The same change in the 95th percentile over two frames produces a warning because software rendering varies considerably.

Version 2 preserves the view token, mirrors the simulated clock in the browser and verifies one replay request per switch. The first journey marker indicates readiness during war, since the national labels may all be displaced. Every full cycle records an uncollected JS heap sample in MiB. The optional `--advance` mode steps the disposable world by one day every five selections and waits for the displayed date to change. Its elapsed time includes the server's simulation steps. The war overlay still represents generated activity.

The `pacing` section measures browser animation callbacks throughout the workload, including pauses between selections. It reports mean callback rate, 95th percentile and maximum interval, and counts of intervals over 50 and 100 ms. Software compositing and browser scheduling affect all of these numbers. Compare like-for-like modes and benchmark versions.

#### Incremental map updates

Each journey segment has a stable key built from the movement, leg and completion state. The map retains unchanged geometry when a unit moves along a leg. Only the two pieces touching its current position change. Power and passenger links use the same path for coordinate and style edits. Food, energy and passenger symbols in the shared traffic source use point updates. When every geometry changes, the client can replace the source in one operation without checking individual tile bounds. Camera labels, military markers and battle groups use a grid in CSS pixels and still check their precise shapes before deciding where to draw.

The browser suite compares partial movement replies with independent full reads and checks the unnegotiated format, movement reordering, parallel links, the date line, removal of stale segments and collisions near grid boundaries.

In a ten-day replay starting just after the first step of the fictional conflict scenario, three updates changed journeys. Re-encoding just those movement fields as JSON with gzip level 1 took 1,007 bytes with full lists and 525 bytes with row edits. All ten compressed JSON patches together went from 16,392 to 16,084 bytes. Both representations reconstructed the same independently fetched view on every date. These are payload estimates for this scenario, excluding HTTP framing.

A 101-second Chromium 159 SwiftShader run with `--war --advance` recorded 59 selections and 11 confirmed simulation days, with exactly 70 view requests. The JS heap after forced garbage collection went from 18.1 to 21.2 MiB. Two endpoints do not establish a leak or long-term stability.

Two paired 40-second runs with `--war` on the same software renderer gave mixed results. The first pair exceeded the median two-frame regression threshold. The repeat passed but the 95th percentile still increased. These runs do not establish a frame-time improvement when all 240 units move at once.

| Measurement | Before 1 | After 1 | Before 2 | After 2 |
| --- | ---: | ---: | ---: | ---: |
| Country switches | 32 | 26 | 26 | 24 |
| Indicator DOM P50 (ms) | 77.3 | 73.0 | 72.6 | 85.3 |
| Through two frames P50 (ms) | 710.8 | 948.1 | 958.0 | 838.6 |
| Through two frames P95 (ms) | 1,791.1 | 2,608.6 | 2,035.0 | 2,299.8 |

#### Earlier country switching sample (version 1)

A local Chromium 159 run at 1,366 × 768 with SwiftShader compared the client from the preceding startup work with the subsequent rendering and loading changes. Both used the same browser and Release server build. The main JavaScript chunk fell from 504.68 to 479.28 kB before compression. The separate MapLibre chunk remained above 1 MB. The sample below used the same time budget per pair and the selector, so the results exclude hover prefetching.

| Measurement | Ordinary before | Ordinary after | War before | War after |
| --- | ---: | ---: | ---: | ---: |
| Budget in seconds | 20 | 20 | 35 | 35 |
| Country switches | 16 | 19 | 28 | 23 |
| Synchronous work P50 (ms) | 8.5 | 4.3 | 8.5 | 3.0 |
| Indicator DOM P50 (ms) | 24.7 | 17.0 | 88.3 | 67.0 |
| Indicator DOM P95 (ms) | 53.2 | 36.9 | 147.6 | 90.6 |
| Through two frames P50 (ms) | 713.9 | 602.7 | 752.1 | 875.4 |
| Through two frames P95 (ms) | 2,201.7 | 1,399.5 | 1,310.1 | 2,611.9 |

The panel updated sooner in both modes. The war run completed fewer switches and triggered the frame-time warning. Short runs have few tail observations. An intermediate build also completed 134 switches in a three-minute war run with 73.1 ms median DOM time and 1,992.2 ms P95 through two frames. Check frame pacing on hardware graphics before drawing conclusions about gameplay on players' devices.

### Comparing the storage formats

Run `dotnet run -c Release --file scripts/benchmark-storage.cs` from the repository root. Add `-- --mixed-first` to reverse the starting order. The script advances one world and saves it to two disposable databases. It alternates which database goes first. Both writers use the same immutable input, page boundaries, checksums and SQLite recovery policy. The script checks the JSON fingerprint of both restored worlds. The default comparison uses the previous two-table writer and the current Zstandard writer. Use `-- --gzip` to test extended MessagePack with gzip, or `-- --json` for a JSON baseline.

The original Linux comparison below predates the Zstandard writer.

| Workload | Compressed JSON | MessagePack for country and region pages |
| --- | ---: | ---: |
| Monthly commit, median of 12 | 861.51 ms | 406.01 ms |
| Daily commit, median of 10 | 14.13 ms | 14.22 ms |
| Speed change, median of eight | 3.71 ms | 3.96 ms |
| Current payload, July 6 | 17.13 MB | 11.52 MB |

The table pools two runs with opposite starting orders. Monthly median times were 763 vs 516 ms and 1,012 vs 364 ms respectively. The pooled monthly median fell by 53% and the current payload shrank by 33%. Warm-up and local disk latency matter. The first monthly write in the first run was slower with mixed encoding (967 vs 740 ms). Daily saves and speed changes showed no consistent advantage from changing the format. The daily sample writes mostly smaller JSON sections in both cases. Current payload includes the manifest and referenced compressed pages. Total disk use also includes recovery data, journals, WAL, SQLite overhead and archives.

### Extended MessagePack and Zstandard

Two paired Windows runs of World 2000 in .NET 11 Release reversed the initial writer order. Each pair saved the same immutable state. Both databases passed the full restored-state check on July 6. The machine was under variable load, so compare columns within this table only.

| Workload | Two tables with MessagePack and gzip | Extended MessagePack and Zstandard |
| --- | ---: | ---: |
| Monthly commit, median of 12 | 1,232.48 ms | 862.96 ms |
| Daily commit, median of 10 | 102.06 ms | 55.42 ms |
| Current payload, July 6 | 11.89 MB | 7.87 MB |

The monthly median fell by 30% and the live payload by 34%. Daily timing varied substantially between runs. In the first pair the cold February commit took 518 ms with the old writer and 1,257 ms with the new one. The benchmark includes SQLite work. It excludes the simulation itself and the size of backups and journals.

The default `Storage__Format=Zstandard` applies to newly written blocks of large worlds. `Packed` uses the same MessagePack sections with gzip. `LargeTables` retains the previous two-table writer. `Storage__PackLargeTables=false` overrides the format and writes JSON. The migration ledger and private security envelope retain JSON with gzip. The manifest, standalone archives, small-world saves and payment records keep their previous formats. Each page carries its own codec, so loading a previous save and changing the clock or one row requires no bulk conversion. Older server builds cannot decode the new blocks. Restore a pre-upgrade backup if rolling back the executable.

### Measuring settlement independently

Run these commands from the repository root with `dotnet-trace` available on the command path. The profile writes CSV to standard output and a SHA-256 fingerprint to standard error. Compare identical scenario data and calibration builds. The process-wide allocation count includes parallel workers. Each phase is part of the corresponding monthly total.

```powershell
dotnet build src/WorldSim.Cli -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll profile data/scenarios/00-world.json 187 > .local/phases.csv
dotnet-trace collect -o .local/settlement.nettrace -- dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll profile data/scenarios/00-world.json 187
dotnet-trace report .local/settlement.nettrace topN -n 25
```

In a paired 187-day replay with a single loaded scenario, the two engine builds produced identical serialized state hashes at opening, at all six monthly boundaries and on July 6. Allocations during those six monthly steps totaled 872 MB before and 844 MB after indexing supplier ranks, reusing port lists and moving repeated survey calculations out of the regional loops. The respective monthly time medians were 936 and 969 ms. The timing sample does not establish a simulation speedup.

### Settlement on two logical processors

The country loops use up to four workers, bounded by `Environment.ProcessorCount`. With two processors available, the trade impact comparison shares the two slots with regional accounts. Each country writes to separate region and country slots. Events and inflation contributions are merged in catalog order so that shared currencies retain the same rounding.

To reproduce the two-processor setting in a fresh PowerShell session, build the Release CLI above, then run the following command block. The environment variable sets the processor count seen by .NET. For timing comparisons, also limit the process to two logical processors with CPU affinity or use a two-vCPU host.

```powershell
$env:DOTNET_PROCESSOR_COUNT = '2'
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll profile data/scenarios/00-world.json 187 > .local/two-cpu.csv
```

Two local Windows runs compared the Release build at `4dc088d` with the revised settlement engine on the same World 2000 inputs. Both used the .NET setting above and process affinity to two logical processors. Each engine advanced from the same immutable input at every step. The runs alternated which engine went first and reversed the starting order. State fingerprints matched at all twelve monthly boundaries through January 1, 2001 in both runs.

| Measurement across two 366-day runs | Before | After |
| --- | ---: | ---: |
| Mean elapsed simulation time per year | 11.21 s | 10.45 s |
| Median regional accounts phase | 90.5 ms | 65.4 ms |
| Median monthly step | 631.5 ms | 549.2 ms |
| Median ordinary day | 3.76 ms | 3.73 ms |
| Total allocations per year, mean | 3.61 GB | 3.56 GB |

The annual elapsed times fell by 4.6% and 8.9% respectively. The monthly medians were more variable, rising from 598 to 620 ms in one run and falling from 655 to 493 ms in the other. Two shorter 187-day comparisons showed a pooled 2.1% reduction in total elapsed time. These measurements cover engine steps only and exclude fingerprinting, SQLite, HTTP and rendering. The local CPU limit approximates a two-vCPU deployment. Measure again on the target host.

### Long runs with two logical processors

The next comparison starts from the revised settlement engine above. Ground deployment now shares failed searches across origins visited during a single search for the same front with the same permissions that day. Successful paths retain the original mobility-dependent travel times and tie-breaking. Changes to trade measures reuse physical networks when the country catalog is unchanged. The power market still reads the updated sanction rules. Migration computes host data once before matching and keeps the original ordinal tie-break.

To repeat the engine workloads, use the Release `profile` command above with 1,096 days for three years or 18,263 days for fifty years. Pass the day count without separators. Both builds started independently from the opening of World 2000 with shocks enabled. The long comparison used the same two logical processors for both builds, with process affinity and `DOTNET_PROCESSOR_COUNT=2`. Timings cover `WorldEngine.Advance`. Each build also saved and reloaded the state on January 1 of 2001, 2010 and 2050 outside the timed intervals. The CLI fingerprints matched across builds and after each reload.

| Engine measurement | Before | After |
| --- | ---: | ---: |
| February 2, 2000, allocated bytes | 92.4 MB | 54.8 MB |
| Ordinary day in 2002, median | 51.3 ms | 5.4 ms |
| First ten years, elapsed | 140.35 s | 76.78 s |
| First ten years, cumulative allocation | 54.8 GB | 33.5 GB |
| Fifty years, elapsed | 428.75 s | 344.33 s |
| Fifty years, cumulative allocation | 186.2 GB | 157.3 GB |
| Monthly close over fifty years, median | 494 ms | 474 ms |

These are single long runs on a local Windows host. A separate run of the revised engine on another pair of processors while the full test suite and other benchmarks were running took 455.02 s, with a monthly median of 564 ms. The same three fingerprints matched. Background load can outweigh the time saved. Allocation is cumulative in decimal units and does not measure peak memory. The largest savings occurred when several formations repeatedly tried to reach inaccessible fronts. Gains vary with the conflicts in play.

In a separate comparison the CLI profiled three years four times on the same pair of logical processors, running the original, revised, revised and original engines in that order. All four final fingerprints matched. The mean time fell from 58.05 to 37.57 s and cumulative allocations per run fell from 17.88 to 10.35 GB. The mean step on February 2, 2000 fell from 710 to 326 ms. The two pairs had different background load, and the gain was concentrated in 2002.

### Daily commits through WorldRunner

Run `dotnet run -c Release --file scripts/benchmark-runner.cs -- 3` from the repository root with the same CPU limit. The optional argument is the number of months, defaulting to three. Each run creates a disposable SQLite database, steps World 2000 one day per command, reopens the store and checks the final serialized run against the in-memory state. The benchmark excludes startup, the final verification, HTTP and the client.

The CSV reports end-to-end command latency in `total_ms`. The two included intervals are `encode_ms` for preparing the snapshot and `write_ms` for the SQLite transaction and publication of the committed state. Remaining time includes the simulation, command lookup and runner bookkeeping. Allocation counts include the whole process during the command. A running clock can commit several days together, so its per-day cost can differ from these single-step commands.

A local two-processor run from January 1 to April 1, 2000 verified the restored state. Across 88 ordinary days the median command took 22.2 ms, with a median of 12.4 ms for encoding and writing combined. The three monthly commands took 3.54, 2.07 and 1.81 s including first-use costs. This small, cold-start sample measures one Windows installation under load. Repeat on the deployment disk before choosing a clock speed.

### Browser and shared world overview

The [Web Workers study](WEB-WORKERS.md) compares local processing with worker round trips for atlas search, regional map data and world updates. It includes a reproducible browser benchmark and Czech and English input timings.

MapLibre has its own content-hashed bundle. The entry and its map dependency measured 126.34 and 285.02 kB with gzip after adding the binary protocol. The previous combined entry measured 404.60 kB. The first visit loads both files. Subsequent application updates can reuse the map library while the same asset is cached. These are bundle sizes, excluding styles, tiles and other requests.

Infrastructure uses a MapLibre symbol layer and one HTML button for the last focused site. Multiple civic events use clustered points and an accessible event picker. The camera updates visible counts without rebuilding those markers. The browser test exercises 101 civic events with zero individual HTML map markers. It checks click selection and keyboard access. Hardware frame times still require a device benchmark.

The live public overview with `layers=16&overview=true` and no selected territory or metric can subscribe through `WatchOverview` on `/live?fields=2`. SignalR MessagePack carries a single gzip-compressed JSON patch for the group. The browser checks the old token before merging. A missing baseline, changed branch or decoding failure falls back to HTTP. Archive views, details, power saving and unsupported browsers use the existing conditional HTTP path. The server coalesces updates while the clock runs and suspends the publisher when its last observer leaves.

The browser sends `X-Country-Fields: 1` on HTTP reads. A patch can update individual fields of a country at the same index and ID. The client shallow-copies that row, applies `set` (including explicit nulls), then deletes keys in `remove`. Changes to country ordering or membership use whole rows. Clients without the capability receive whole rows over HTTP and ordinary SignalR notifications.

In a local World 2000 replay, the first monthly close was followed by 15 daily steps. Both patch formats used the same baseline tokens. Each merged view matched a full read. These totals use the JSON bodies re-encoded with gzip level 1, excluding headers.

| View | Whole rows | Changed fields | Reduction |
| --- | ---: | ---: | ---: |
| Public overview | 114,961 B | 69,995 B | 39.1% |
| Czech Republic selected | 732,333 B | 77,778 B | 89.4% |

The national summary accumulates regional totals in scenario order. Regional objects, indicator series and optional map layers are built on demand for each immutable revision. The map initially reads `/atlas` for hover values and the publication date. Panels requiring history, the search directory or full rankings share `/rankings`. The client build also produces Brotli variants for larger scripts and styles.

A separate Release comparison alternated two simulation engines on the same scenario for 187 days. The serialized world hashes matched at opening, at all six monthly boundaries and on 6 July 2000. Across the 181 ordinary days, the local median fell from 38.3 to 12.3 ms and cumulative allocations from 1,178 to 490 MB (decimal). The six monthly closes are excluded from those figures. Timings depend on machine load.

In `web`, compare `npm run bench:observers -- --small` with `npm run bench:observers -- --small --push` for 50 subscribers. Use `--large` for waves of 100, 500 and 1,000. The push run verifies the merged result against a full HTTP view and checks that no per-observer HTTP patches were requested. The command-to-P95 interval includes the server command, update scheduling and message delivery. The earlier HTTP measurements below used a different projection.

### Storage and diagnostics

* Before upgrading, make a consistent backup of the entire SQLite database. Schema 8 reads earlier standalone and schema 7 daily snapshots. Earlier executables reject schema 8. The live manifest references checksummed blocks shared with the last recovery point. Unchanged rows reuse their pages. A clock change replaces only the manifest. Annual archives remain standalone. A paid change, its recovery point and the debit share one transaction.
* The administrator can open **Account → Server performance** to see connections, memory, full and partial responses, failed ticks and phase durations. The dashboard polls `/api/v1/admin/performance` while open and visible. Counts cover process lifetime. Median and P95 use the latest 128 samples per operation. Step timings include persistence, so the timings overlap.
* After building the server in Release and the web client, run `npm run bench:observers -- --large` in `web` to reproduce the earlier stress test. It starts a disposable test world on loopback and signs in a test administrator. Waves of 100, 500 and 1,000 SignalR clients subscribe to the same scenario. Each wave checks unchanged requests, receipt of a single update and compressed HTTP patches. Reported latencies cover the request burst after notification. This measures a shared view on one machine and excludes rendering, WAN latency and simulation time. In the 1,000-client sample all clients received exactly one notification. The 95th percentile was 280 ms for unchanged views and 1,197 ms for patches. The patch wave transferred 44.01 MB of compressed bodies in total.
* The disposable `scenario-cache` beside the database is invalidated by input and assembly changes. The first launch rebuilds it. A missing, damaged or unwritable cache falls back to the scenario loader.
* A listener on the `WorldSim.Simulation` meter can record the `worldsim.month.phase` histogram in milliseconds. Use the `phase` tag to separate opening work, services and food, tourism, trade and power, regional accounts, development, markets, society and politics.
* Unparameterized world requests keep the original response. The client opts into a layer mask and one regional metric. `X-View` identifies the public response. A matching `since` gets HTTP 304. With `since`, changes are relative to a cached response in the same branch, archive date, territory, layers, metric and overview mode. A panel switch can use `fromView` instead to change the projection within the same branch and archive scope. The browser revalidates up to five recent lightweight views. An evicted or unrelated token gets a complete view. The clock uses `X-Clock` independently. The configurable server cache (192 MiB by default) keeps a valid baseline for the duration of a request and retries admission once under pressure. Account information and receipts stay outside the cache.

### Reproducing the map checks

The current map draws passenger traffic, dense trade and ordinary terminals in WebGL. Joint terminals retain their menus and small energy-route selections stay individually focusable. The keyboard marker list creates its options only when opened. Disabled symbol layers have no tile work. The animation loop skips distant routes, pauses during camera movement and respects reduced motion and power saving.

An earlier World 2000 benchmark used the former territory flags layer, civil terminals and passenger links at the initial zoom after one monthly close. At 1,366 × 768 with reduced motion in Edge using SwiftShader, the number of HTML map markers fell from 1,480 to 22. During a 110 px drag in ten steps, a MutationObserver counted 245 marker style changes compared with 16,284 before. The same drag on the default map produced 235. These counts measure DOM work. Frame rates also depend on graphics hardware and map content.

From `web`, run `npm run build` then `node verify-tiles.mjs`. The check verifies the 356 individual flag files against their source symbols and compares 10,047 vector tile layers, covering every tile at zoom 0–5 plus samples at zoom 6–13. Each comparison includes feature order, geometry, winding, labels in feature properties and buffered edges.

Development and production use the same [regional display geometry](../web/region-geometry.mjs). The historical audit and calibration still use the full survey outlines in `web/public/maps`. The display pass finds runs of at least 16 consecutive edges shorter than 1 km. It simplifies shared internal borders of affected regions by removing triangles smaller than 4 km², preserving junctions, edges longer than 3 km, national outlines and survey reference points. The opening atlas has eight affected regions. The longest run elsewhere is ten edges. The fictional map uses its own GeoJSON.

The production atlas simplifies country and regional outlines together at zoom 0–3. The check measures a maximum permitted deviation of 0.25 CSS pixels from the display geometry at the nominal tile zoom before quantization. It checks every ring, including islands and holes, and requires identical decisions on shared vertices. From zoom 4 onward the full display geometry is used. Prebuilt land tiles use a 16 px margin at zoom 0–5. The detail worker and rivers retain their original 128 px margin.

On the paused opening map at 1,366 × 768 in Edge with SwiftShader, two horizontal pans of 180 px at the initial zoom submitted about 844,000 vertex indices per frame, down from 3.1 million. These counts sum the WebGL draw calls. In the previous implementation, with civil terminals enabled at longitude 14°, latitude 50° and zoom 5.25, the same browser mounted 45 terminal markers out of 701. The map keeps a 64 px margin for panning. Below zoom 4 it prioritizes the selected territory, restrictions and passenger capacity where markers overlap.

Indicator colors use MapLibre feature state keyed by territory ID. Changing the indicator keeps the chosen basemap and updates only changed colors. The browser check in `zz-performance.spec.mjs` watches worker messages to detect border tile reloads and checks that a political map stays free of relief requests.

At zoom 5–13, countries, regions, rivers, lakes, regional lakes and neutral land share one vector tile per coordinate. MapLibre reuses the clipping mask across the named layers. Zoom 5 is built in advance. At higher zooms a worker keeps the four most recently used parent cells and skips cancelled tile encodings. Empty route layers are hidden. The browser test selects Prague and drags the detailed map with labels disabled to check that only one geometry source requests new tiles.

On the paused opening map in Edge with SwiftShader at 1,366 × 768 and pixel ratio 1, a settled frame at zoom 13 over Prague (14.43° E, 50.08° N) used 66 WebGL `drawElements` calls, down from 534. The table shows mean intervals between MapLibre `move` events during a linear 870 px eastward pan over 1.6 seconds and the immediate return after loading. These are single runs with software rendering. Actual frame delivery depends on the device.

| Zoom | Outward before | Outward after | Return before | Return after |
| --- | ---: | ---: | ---: | ---: |
| 7 | 286 ms | 124 ms | 227 ms | 142 ms |
| 10 | 223 ms | 96 ms | 236 ms | 94 ms |
| 13 | 253 ms | 99 ms | 326 ms | 96 ms |

A separate comparison rendered all 356 symbols at 80 × 60 in Chromium with the original sprites and individual files. All three groups matched pixel for pixel.

The original tiling comparison, before overview simplification, used the same Chromium software renderer, 1,056 × 672 viewport and fixed cameras. Wait for map idle including label placement and hide the controls and DOM markers. Compare decoded RGB pixels. All eight settled views matched exactly in that comparison. This does not measure transient frames during navigation, hardware variability or frame rate.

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

### SIMD comparison for World 2000

Run from the repository root in Release on an idle machine with hardware acceleration. The CLI writes CSV to standard output and reports the vector width, input sizes and SHA-256 checks to standard error. The public engine selects hardware acceleration automatically. Set `WORLDSIM_SCALAR=1` before startup for the scalar path. See [CPU and war benchmarks](PERFORMANCE-SIMD.md) for reproduction and results. A machine without hardware acceleration can run the game and the fallback tests, but the benchmark refuses to compare two scalar runs.

```powershell
dotnet build src/WorldSim.Cli -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll benchmark-simd data/scenarios/00-world.json 367
dotnet test --project tests/WorldSim.Tests -c Release --filter FullyQualifiedName~SimdTests
```

The two engines share the scenario and advance independently with shocks enabled. Warm-up covers up to 367 days per engine. Six timed pairs start from a fresh world and alternate the first implementation. Only advancing time is measured. Scenario loading, initial state creation, serialization, SQLite and the browser are excluded. The command stops on any mismatch between the two final world fingerprints in a pair.

The shared numeric kernels use one lane per country in a synthetic array and 2,048 iterations per sample. Two additional measurements use the warm-up world's settled data. The delivery benchmark splits shipment volumes by shipping mode and repeatedly adds them to a route buffer. The polling benchmark repeatedly normalizes each region's published party shares. These workloads reproduce the array sizes and arithmetic of the inner loops. They omit the surrounding market and survey calculations. The two market and polling samples reset their buffers outside the timed interval. After 12 warm-up pairs the command records 12 alternating pairs, reporting milliseconds per pass averaged over 1,024 delivery passes or 128 polling passes.

The delivery calculation adds the two sources before updating the route. Polls retain the original sum order and multiply each weight by 100 before division. Both loops finish remaining elements with scalar arithmetic. Tests compare IEEE 754 bit patterns for short and incomplete vectors, rounding-sensitive values, missing sea deliveries and zero totals.

[Local measurements](calibration/simd-world-2000.csv) on Windows, AMD Ryzen 9 3900X, .NET 11.0.0 Release, four doubles per vector. Medians are calculated separately for the two columns. Of the 3,470 regional lists, 2,520 fit at least one full vector.

| Workload | Scalar median | SIMD median | Pairs faster with SIMD |
|---|---:|---:|---:|
| Add deliveries on 32,222 routes | 32.72 µs | 13.52 µs | 12 / 12 |
| Normalize 3,470 regional lists once | 34.50 µs | 25.84 µs | 12 / 12 |
| Advance 367 days | 5.416 s | 5.450 s | 3 / 6 |

The final world on 2 January 2001 matched in all six pairs and the warm-up (SHA-256 `7B2D309FBE34DD0B5DA580887F025B4F59FAED511FF65F15A01FFDA52DCD6A79`). The small loops consistently took less time. The full run ranged from 5.8% faster to 6.0% slower with SIMD. This historical comparison covered only polling and deliveries. It did not establish an overall speedup.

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

## Political reports for a full world

A Release run advanced World 2000 with seed 2000 to 1 March 2000. Both versions
of `PoliticalReport.Describe` read the same 198 states with 1,056 parties and
3,470 regions. The separate JSON comparison matched all 5,459,556 bytes. The
timed loop excluded serialization, HTTP and the simulation step. It alternated
the order of the two implementations, warmed up for five pairs, then measured
24 pairs of four world passes each in the same .NET 11 process.

| Work per pass over all countries | Before label reuse (`0a4b140`) | With reuse |
| --- | ---: | ---: |
| Managed bytes allocated by the calling thread | 2,645,992 | 1,815,512 |
| Median elapsed ms on the shared runner | 75.80 | 45.57 |
| Median process CPU ms | 43.91 | 30.21 |

Each pair saved 830,480 bytes (31.4%). The new implementation took less elapsed
time in 20 of 24 pairs. Shared CPU load makes the timing less repeatable than
the allocation count.

## Monthly regime review

The comparison used the simulation assemblies from `465ebb2` and `15fcbb2`
on .NET 11 in Release. Each engine advanced World 2000 to 1 February 2000.
The fixture then evaluated all 198 countries for 1 March with default
`PoliticalSignals` and the scenario seed. The SHA-256 digests of the serialized
classifications, country states and three events matched in both processes.
The comparison covers 3,470 regions and excludes serialization time.

| Managed bytes per pass over all countries, median | Before | After |
| --- | ---: | ---: |
| `RegimeCalendar.Classify` alone | 98,800 | 0 |
| `RegimeCalendar.Review`, including classification | 1,181,912 | 1,083,656 |

A stable classification can reuse the existing record when there is no
pending change to clear. The first process warmed up for six pairs and
measured 16 pairs of four reviews each. A second process reversed the
starting order, warmed up for 12 pairs and measured 32 pairs of 12 reviews
each. Both alternated execution order within pairs of successive rounds
and ran 64 passes per classification batch. Each allocation count uses
`GC.GetAllocatedBytesForCurrentThread` on the calling thread.

Every pair of monthly reviews saved memory. The median saving was 98,256
bytes (8.3%). The revised review took less elapsed time in 26 of 48 pairs
on the shared runner. That timing result is inconclusive. The fixture
exercises a stable opening month. Contested votes, changes of authority
and new constitutions can require additional records.
