# Society and country comparisons in World 2000

The world advances autonomously. The new monthly close follows economic settlement and precedes the political review. The first reports are published on 1 February 2000. Earlier saves without these optional fields initialise them at their next close.

## Twelve changes

| # | Mechanism | What the simulation records |
| --- | --- | --- |
| 1 | Causes and decisions | A change of priority creates a dated dispatch with an explanation. The journal follows recorded causes through the event archive, up to 32 entries. An incomplete chain is marked. |
| 2 | Living standards | The bottom fifth, middle three fifths and top fifth of households retain distinct essential expenses, reserves, opportunity and approval. Their responses feed voter-group ratings. |
| 3 | Administration | Initial capacity, executive checks, education, healthcare, corruption and funding stress determine a target. Each month 3.5% of the gap closes. Administrative capacity affects implementation of legislation and local service delivery. |
| 4 | Interests and memory | Trust influences the choice of a strategic trading partner. Each government remembers up to 16 contacts, fulfilled agreements and breaches. Outcomes affect bilateral relations. |
| 5 | Expectations | Household sentiment incorporates wages, inflation and consumption pressure. Firm confidence responds to business entry and exit, growth and financing. Their lagged values influence purchases and investment. |
| 6 | Cities and specialization | Urban shares change with employment, education and rent. Each region develops a specialization and cluster strength from local accounts. Attractiveness affects migration along existing routes. |
| 7 | Newspaper | Each edition highlights a leading story and count for each topic. Significance and publication date determine story order. Editions can be filtered by country and time. |
| 8 | Historical reference | The chronicle indexes major events by calendar year, country and subject, with monthly highlights. Country profiles include technology milestones. Charts support a date slider, an index and published data tables. |
| 9 | Local government | Decentralization delegates a fraction of settled public services. Council authority and prior delivery influence implementation. Local priorities include water, housing, education, health and the local economy. Spending is counted once. |
| 10 | Climate and resources | A bounded rainfall process, latitude, surface water and demand update local water reserves. Stress affects productivity and, after the opening year, harvests. The opening harvest keeps its historical adjustments. Industry and extraction affect pollution and remaining resources. Food stays a single aggregate. |
| 11 | Generations | The entering cohort gradually changes social preferences according to education and urbanization. Its size is estimated from the population under 15. This is a cohort approximation. |
| 12 | Cooperation | Interest-based forums form, update membership annually and can dissolve. Trust, cohesion, available funding and administrative capacity affect proposals and counteroffers. Talks can fail or agreements can be suspended. Active cooperation supports investment. |

The forums are simulated organizations. Their memberships and mandates are separate from the historical organizations in country profiles. Agreements are counted by initiating government. A forum reports the count at its last review.

## Observer tools

Open **Rankings** beside **Journal**. The list includes all 198 governments. Select a metric or click a column heading to sort. Search by name or country code and filter by government. Filters retain global ranks. Equal values share a rank and missing data remain unranked. Click a country to inspect it on the map. Select two to five for a side-by-side table, or exactly two for **Compare trends**. CSV export includes all 33 indicators for the filtered list.

GDP is in millions of current USD at the last monthly rate multiplied by twelve. The separate twelve-month total requires twelve settled observations. Real GDP uses opening prices and conversion rates. Growth compares the same month one year earlier. The population denominator includes residents present in the territory. At opening, the table uses the starting accounts. Short trend lines use up to 13 published observations. Each line has its own vertical scale.

**Journal → Society** shows household groups, public services, diplomatic memory and forums. Open the decision or negotiation history to follow its recorded causes. **Journal → Chronicle** covers major events. **Compare & trends** shows up to 600 monthly observations. Open a region's overview for **Local government and environment**. The same tools respect saved snapshot dates. Monthly observations, events and charts stop at the date of the selected world.

## Data and assumptions

The [archived World Bank packet](../data/research/inbox/m5-demography-migration/wdi-urban-and-world-population-2000-2025/packet.json) contains 195 territorial observations of SP.URB.TOTL.IN.ZS in 2000. The [opening catalog](../data/catalogs/urban-2000.json) stores fractions. The world starts with 198 governments. Montenegro and South Sudan belong to larger jurisdictions at opening, so SRB and SDN serve as proxies for their combined territories. The loader uses 193 national anchors. COK, NIU, SAH, TWN and VAT use a population-density estimate. Regional allocations follow a log-density gradient shifted to preserve the national population-weighted share.

The estimated urban transition applies to the remaining rural share. The demographic transition tapers fertility with education and offsets part of the age-related increase in mortality with health gains. The effects level off after a bounded transition period. Dated vital rates still take precedence where available. Social scores, mobility, weather, the warming trend, resource stocks, budget delegation and willingness to cooperate are model assumptions. They do not represent measured country time series.

## Reproducing the calibration

Build the Release CLI and run the ensemble from the repository root.

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/world-calibration.py --csv world.csv
python3 scripts/world-calibration.py --first 2024 --count 4 --csv validation.csv
```

The default ensemble uses seeds 2000–2019 and four workers. Each run advances 9,132 daily steps from 1 January 2000 to 1 January 2025. The 300 monthly closes cover calendar years 2000–2024. Use `--reports DIRECTORY` to recheck existing CLI audit reports named by seed.

The script checks population conservation, reporting coverage, economic accounting and the existing [economic audit](../scripts/economy-audit.py) bands. It compares each year's average of opening and closing population to the WDI midyear estimate. Rates per thousand use annual births and all deaths divided by that average. Urban shares use the same endpoint convention, starting with the first published monthly close. The CSV population column is the closing population on 1 January 2025. Gap columns compare calendar 2024 and the MAE columns cover all 25 years.

Regression tolerances for the mean absolute errors are 2% for population, 3 percentage points for urbanization and 1.5 per thousand for each vital rate. These are engineering thresholds. They do not establish national accuracy or reproduce historical crises. Only the opening urban shares enter the runtime from the new packet. Later WDI values are offline benchmarks.

## Results and limitations

These three batches predate the [tariff changes](ECONOMY.md#cla-a-obchodní-spory) and use disjoint seeds. Re-running the commands above applies the current model to the requested seeds. The earlier CSV files preserve the diagnostics from the corresponding stages of development.

1. The [calibration ensemble](calibration/calibration.csv) uses seeds 2000–2019 with the new mechanisms, before the urban and demographic corrections. All 20 passed economic and accounting checks. All 20 exceeded the demographic error bands. The 2024 median urban share was 73.96%, the population gap was −3.24% and deaths exceeded WDI by 3.24 per thousand. These diagnostics motivated the corrections.
2. The [demographic adjustment](calibration/demographic-adjustment.csv) uses seeds 2020–2023. It replaces the density-only baseline, weakens the exaggerated aging effect, adds bounded health gains and adjusts the fertility transition. All four passed the economic and demographic checks.
3. The [final validation](calibration/validation.csv) uses seeds 2024–2027 after also protecting the opening harvest from an additional local yield modifier. All four passed the audit, including population accounting. No player controls or calendar overrides were used.

The following figures are medians across the four final validation runs.

| Metric | Simulation, 2024 | WDI, 2024 | Difference |
| --- | ---: | ---: | ---: |
| Midyear population | 8.044 billion | 8.141 billion | −1.20% |
| Urban population | 57.09% | 57.57% | −0.47 percentage points |
| Births per thousand | 17.03 | 16.27 | +0.76 |
| Deaths per thousand | 8.56 | 7.55 | +1.01 |
| Real GDP relative to 2000 | 2.0102× | 1.9944× | +0.79% |

Differences are calculated before rounding. The closing population on 1 January 2025 ranged from 8.070 to 8.081 billion. Across 25 years the median mean absolute population error was 0.68%. The corresponding urban share error was 0.44 percentage points. The higher birth and death rates partly cancel in total population. The limited set of validation seeds tests variability under the same historical conditions. It does not validate every national path, climate estimate, government score or negotiated outcome.
