# Performance baseline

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
