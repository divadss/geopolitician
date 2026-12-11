# Architecture

The local deployment is one ASP.NET Core process with a static Vue 3 client, a SignalR notification hub and SQLite. All application projects target .NET 11 and C# 15. The native SQLite library is brought in through Microsoft.Data.Sqlite.

| Project | Responsibility |
| --- | --- |
| Core | Immutable scenario data, run state, regional and national aggregates, commands and events |
| Simulation | Date-only daily steps, monthly closing, sparse energy flows and isolated calculation rules |
| Application | Monotonic time, command ordering, checkpoint lifecycle and storage interfaces |
| Data | Scenario and event catalog validation, SQLite schema, transactions and checkpoint checksums |
| Server | Local host, revisioned HTTP projections, static files and notifications after a commit |
| CLI | Batch replay and reference performance measurements through the same simulation engine |
| web | Vue controls, thematic MapLibre rendering, historical and live views |
| Tests | Reference fixture verification, storage, calendar, accounting, architecture and browser flows |

## Time, consistency and storage

One actor per world serializes time and commands inside the server process. A process lease prevents competing owners of the same SQLite file. Time uses `TimeProvider.GetTimestamp`, integer accumulation and a bounded catch-up batch. Offline time does not accumulate. Calendar actions advance each intervening day. A close for month M is visible at the first instant of month M+1.

SQLite commits the current run state, events and command results in one transaction. Each 1 January adds an archive checkpoint to that transaction. The database version 2 migration clears the previous archive once and preserves the current runs, events and command records. Duplicate command IDs return the original result, and reuse with different content returns a conflict. The browser reads current or saved snapshots through the same projection. It uses SignalR to invalidate live reads and periodic HTTP synchronization on a dropped connection. It estimates the fractional progress of the day locally. Calendar dates appear after a host commit.

Schema 3 adds daily contest history in the same commit as the world revision. Archive readers constrain history to the selected branch and date. The daily journal stays outside annual snapshot payloads.

Schema 4 keeps the previous committed run and its checksum separately from the current payload. If the current payload fails validation, the store checks the recovery copy, restores it in a paused state and removes the rolled-back command and entries after the restored date in the same transaction. The world publishes a recovery notice at the restored date. This covers snapshot corruption inside a readable database. File-level disaster recovery still requires a separate SQLite backup.

An incompatible save is replaced by a paused run at the scenario start. Increase the scenario’s saveGeneration for breaking changes that leave the territory layout intact. The store checks the save generation before reading the simulation body, and the engine checks the ordered country, region and currency IDs plus the energy route count. The replacement and removal of the obsolete branch history happen in the same transaction. Production restarts begin on 1 January 2000.

The event table stores scoped, dated records and cross-references independently of the last saved snapshot. Checkpoint reads validate a SHA-256 digest. Set `Archive__RetainedCheckpoints` to a positive integer to keep only the newest annual checkpoints for each branch. The default retains every annual checkpoint. Public observations are available over HTTP and SignalR. World commands require an administrator session and antiforgery validation. [Account setup](ACCOUNTS.md)

External sign-in binds a provider's stable subject to an internal account ID and issues an ASP.NET Core authentication cookie. The configured administrator is checked at the API boundary. Accounts and daily grant records share the simulation database and live outside game snapshots. A unique account and local date key makes credit grants safe under concurrent requests. The grant and an account's first sign-in commit in a single transaction.

## Economic model

Energy is conserved for each region. Production and imports supply priority household demand, industrial demand and the remaining stock. Actual deliveries are calculated once for each contracted link and saved with the monthly results. Industry output scales with available energy. Each country supplies its opening employment, workforce share, purchasing power and satisfaction to its regions. Hiring and satisfaction respond gradually around those opening values. Purchasing power applies the current real household income ratio to the country’s opening index. Price levels, purchasing power, technology, seasonal food stocks, tourism production, taxes, fiscal balance and a simple monetary response are calculated at the monthly close.

World 2000 distributes household energy demand over twelve months. Latitude weights illustrative heating and cooling profiles, with a six-month shift in the southern hemisphere. The twelve coefficients average one. The same monthly demand sets household priority and the surplus available for deferred exports. The region and country energy panels report settled demand and supply.

Export restrictions apply at the origin after scheduled trade measures and before terminal handling. A government can retain energy for its region's household demand and part of industrial demand. When available production and stocks fall short of that reserve, foreign contracts from the region share the reduction proportionally. Reductions are recorded against the relevant bilateral deliveries and contribute to the importer's diplomatic pressure.

Technology tracks industry and services separately. Financed research sets a target that can mature in a later annual close. Diffusion uses the previous national knowledge levels and settled energy trade. Regional adoption takes place each month and responds to investment, education and infrastructure. Production uses technology already adopted when its accounting period opens.

Countries sum the corresponding region values. The Earth scenario runs the economy for 200 governments and 3,470 regions. The atlas and simulation share the same territorial assignments and regional crosswalk. Regional consolidation sums population, production and stocks, weights industry shares by output and remaps energy links to the resulting region IDs. A dependent region retains its local opening employment, workforce share, purchasing power and satisfaction while the parent supplies its laws and currency. National employment is weighted by regional labor force. Czechia derives its total from 14 ADM1 regions. Two fictional countries share a single currency record and regional price changes are weighted by population for the shared monetary decision.

Industry and private services each carry jobs, available hours, hours worked, payroll and value added. Industry production is constrained by planned orders, productive capital, labor and energy. Unused industrial energy returns to stocks. Private services settle at the amount delivered during the month. Opening household cash and income fund purchases, while retail and investment orders determine how much production is sold, invested or carried in inventory.

Production GDP sums sector value added, public services at cost and collected product taxes. Expenditure GDP sums actual household and public consumption, fixed investment, inventory changes and net exports. Inventory changes use the month's prices for both quantities, so revaluation leaves GDP unchanged. One shared energy price in USD values both ends of each flow. Domestic accounting converts those flows at the opening exchange rate. Real GDP uses scenario base-year prices and reference exchange rates for energy. The GDP per capita map uses annualized real GDP with the scenario’s fixed 2000 USD conversion. The interface displays the short label **GDP per capita**. Displayed local-currency amounts include a USD equivalent at the exchange rate in the selected world revision. Fixed-price real GDP and productive capital use the scenario reference exchange rate.

Income tax applies the collection rate and updates the relative tax base toward its long-run response. In World 2000, separate payroll contributions supplement income and sales taxes and reduce disposable household income. Opening civil spending uses a calibrated share of output. Fiscal pressure reduces ordinary purchases and adjusts contributions, with the cabinet programme influencing the extent of the response.

The budget records accruals and cash financing separately. The price and quantity of new sovereign credit depend on outstanding debt and arrears relative to output and the revenue base. The market closes beyond a calibrated debt threshold. Existing debt retains its weighted coupon, and only newly issued debt carries the current rate. Cash covers bills first. Amounts that cannot be financed are carried as arrears. When funding becomes available, the treasury clears arrears before repaying principal. The budget panel reports settled interest, the average coupon, new financing and overdue payments. Capital rises with delivered capital goods and falls with depreciation.

### Old-age pensions

The Czech pilot starts with 1999 civil-sector old-age pension spending of CZK 123.7 billion and 1,879,883 recipients, including proportional old-age pensions. The opening allocation divides the annual amount by twelve. The model distributes payments among regions by resident population and holds the opening beneficiary share and nominal payment per beneficiary fixed. Monthly payments replace the corresponding portion of ordinary household transfers before adding targeted relief and veterans' benefits. The Treasury and households record the same transfer. The prior period's pension payments reduce the revenue available when the cabinet sets the construction and maintenance envelope. [Ministry of Labour and Social Affairs, tables 12–13](https://data.mpsv.cz/documents/20142/372765/zprava_2004.pdf/fcd580db-692a-3d3e-5c84-29ff1233dbab#page=30)

The new monthly accounts are optional fields in stored snapshots. Earlier snapshots retain their published economic indicators. Their detailed accounts become available from the next completed month. To continue from an older save, the model initializes missing goods stocks, productive capital and household cash from scenario defaults.

### Aggregate food market

World 2000 uses this market in every region. The original directed route from Central Bohemia to Prague can deliver up to 29.412 food units per month. [Aggregate food calibration](../data/research/inbox/m5-food-balances/czsk-one-unit-food-balance-and-prague-market-pilot-2000/packet.json)

Food is one aggregate good. The same abstract food unit is used for production, consumption, stocks, trade, terminal handling and aid. The fictional laboratory defines opening stocks, monthly domestic demand and one annual production settlement per participating region. Stocks and new production meet domestic requirements first. The market offers the surplus to regions with a deficit through direct routes. Simultaneous rounds split capacity among competing routes. Each settlement is limited by the origin's surplus, the destination's unmet demand and the route's remaining capacity.

Unfilled physical demand after shipments raises the shared settlement price by up to 60% over the reference price. Both ends of a shipment use this USD price and convert at their opening exchange rates. Harvest and stock changes use the same settlement price. World 2000 adds a regional retail margin based on low stocks, import dependence and unmet local demand. Purchases book the realized margin as food distribution value added. Household purchases are limited by the remaining budget after energy. Stocks carry over in physical units.

The world saves settled route identifiers, capacities, deliveries and prices in the current state and in annual checkpoints. On resumption of a pre-market save, configured regions enter the market with their existing food stocks. The harvest comparison replays a fresh scenario with identical initial conditions and switches off only the harvest shortfall in the baseline. During the shortfall month, downstream event links are emitted for regions with unfilled demand whose imports were reduced by the lost harvest.

### Tourism and passenger connections

World 2000 connects Central Bohemia to Prague through a domestic road tourism pilot. Prague uses a documented opening stock of 68,379 beds. Route demand, operating capacity, fares and visitor spending use qualified estimates. [Prague tourism calibration](../data/research/inbox/m5-real-economy/central-bohemia-prague-domestic-tourism-pilot-2000/packet.json)

The laboratory has separate regional destinations and air, road and sea links. Annual demand is distributed over each destination's twelve season weights. Relative local costs, exchange rates and the origin's prior disposable income affect bookings. Current wage income and savings fund visits after protecting energy and staple consumption. The booking algorithm allocates passenger seats, shared bed-nights, visitor service capacity and origin budgets in that order. Unfilled trips are cancelled for the month. Day visits use seats and services and leave accommodation capacity available.

One USD amount per settled route is converted into both parties' local currencies at their opening exchange rates. Traveler spending is household consumption and a purchased service in the origin. At the destination, visitor services and their sales tax appear once in production GDP. The same gross receipt appears as a sale to another region in expenditure GDP. Domestic interregional transfers remain separate from cross-border tourism receipts. Visitors do not change destination population. Configured fares settle between the origin household and the actual operator, including third-country operators. Fare revenue uses the operator's production capacity and remains separate from visitor spending. Travel intermediaries and itemized destination purchases remain future work.

Passenger routes and realized volumes are stored with the current state and annual checkpoints. The route restriction example compares the reduced seats with normal capacity and records causal dispatches when destination arrivals fall. The map shows passenger connections separately from energy shipments. Tourism indicators show overnight stays, bed occupancy, international receipts and the direct share of gross value added.

An optional fare is charged per completed trip and settled at a shared USD amount. The passenger pays from the origin household's travel budget, and the configured operator receives it in its own local currency. Each route records its operator and whether the fare crosses an economic border. Operator production draws on existing service capacity. Destination visitor spending remains a separate flow.

### Public construction

Configured governments consider construction after published intake, treatment or terminal accounts show unmet demand. They rank service and transport proposals using the current cabinet's economic programme. Coalition partners are weighted by their seats. The programme also sets the share of past tax revenue available for construction within the scenario limit. Public debt can stop new spending. Caretaker cabinets can continue paid projects and defer new starts.

A government orders from a domestic region with a supply of industrial goods. Households have priority for retail goods, then construction receives its order and private capital purchases use the remainder. The budget and fixed investment record only the inputs delivered to construction. Private investment builds private productive capital and funds industrial research. Payments carry over and capacity enters service when construction is fully paid, with a monthly installment limit enforcing the minimum construction time. Previously completed buildings keep their physical capacity. The government pays running costs for additional staff and funded places, and schools use their new capacity at the next intake.

Prague and Bratislava schools, Bratislava healthcare and the Kushiro and Korsakov energy terminals have maintenance budgets. The current cabinet ranks service and transport upkeep and pays it from the envelope before new construction. Existing facilities enter the scenario at full condition with an opening routine appropriation. A missed routine payment lowers the available share of physical capacity by up to three percentage points per month, with a floor of 50%. Payments above routine upkeep restore up to four points per month. Healthcare and terminals use the settled capacity in the same accounting month. Schools apply it at intake. Upkeep and repairs enter public consumption at cost. The amounts and rates are gameplay estimates.

World 2000 has pilots for school places in Prague, hospital treatments in Bratislava and energy handling at Kushiro. The Prague regional school counts and Bratislava hospital inventory provide scale. Demand, funded places, project costs, lead times and terminal handling volumes are scenario estimates. The port positions follow the historical atlas. The inspector shows actual payments and commissioned capacity. [Czech school figures](../data/research/inbox/m1-work-services/cze-school-network-and-central-europe-service-financing-1999-2001/packet.json) · [Slovak hospital inventory](../data/research/inbox/m1-work-services/svk-original-health-capacity-workforce-and-inpatient-activity-1999-2001/packet.json) · [World 2000 pilots](../data/scenarios/00-world.json)

Bratislava also has a primary school intake profile. The research estimates 5,560 first-year entrants from the 2003 school census and the change in the school-age population. Applying that cohort's share of enrolment to 59,443 places and 3,798 teachers gives 5,852 annual physical places and approximately 374 teaching full-time equivalents for the intake. The model uses the estimated entrants for demand and funded places. The funded budget share uses the national primary and lower secondary public spending estimate of 1.64% of GDP relative to the game's public service allocation of 20%. [Slovak school research packet](https://github.com/divadss/geopolitician/blob/8ec158034567556c63df46a46059aac318661cba/data/research/inbox/m1-work-services/svk-regional-school-census-backcast-and-education-spending-2000-2003/packet.json)

### Education and healthcare

World 2000 includes a Czech inpatient referral pilot. Central Bohemian residents can use available capacity in Prague after Prague serves its own residents. The route estimate allows 3,850 hospitalizations per month with a reference journey of 45 minutes. The estimate reconciles published regional totals. [Czech referral calibration](../data/research/inbox/m1-work-services/cze-prague-central-bohemia-inpatient-referral-pilot-2000-2001/packet.json)

The laboratory has an annual September intake and a monthly healthcare settlement. Each service takes the minimum of funded units, physical units and staffing capacity. Staffing capacity converts full-time equivalents to seats or treatments. The annual school report remains available until the next intake.

Providers serve local patients first. Competing referrals share remaining provider capacity within direct connections and their monthly limits. The same allocation routine settles food routes and provider capacity. Healthcare uses whole treatments and leaves any capacity left by rounding available in the provider's report. A referral updates residence coverage and provider activity once each. The two totals reconcile without moving population or counting the service twice.

Schooling and healthcare are assigned shares of the provider region's existing public-service appropriation. A referral carries no second budget charge at residence. Funded limits and staffing are illustrative inputs. The first model holds funded units fixed in real terms and uses the existing nominal budget index. Training, graduates, the billing contract and effects on health outcomes remain future work.

Snapshots save the school intake, care statistics and the referral ledger. Separate replays disable the school staffing loss or the healthcare connection restriction while holding the other conditions fixed. A referral dispatch links to the connection only when fewer residents receive care after allowing for the usual route capacity and competing referrals.

### Civil terminals

A dedicated test fixture configures civil ports and airports on the laboratory's regional routes. Each terminal belongs to an ADM1 region and constrains handling at both ends of a route. Passenger trips, energy and staple-food cargo each have a capacity in their existing units. Incoming and outgoing volumes share capacity within each category.

The engine calculates eligible volumes before terminal handling. Routes share capacity proportionally at both endpoints. Subsequent allocation rounds offer unused capacity to compatible routes with remaining demand. Passenger volumes are rounded to whole trips. Unshipped cargo stays in the origin's stock and travellers whose trips are cancelled spend nothing on those trips. Service and lodge capacity is planned before terminal handling. This first version leaves released bookings unfilled for the month.

Snapshot entries record a terminal's available capacity, handled volumes and the resulting route movements. A paired run disables the terminal disruption. An affected route also links to the applicable terminal dispatch through its stored cause ID. The client supports markers and aggregate freight and passenger symbols for scenarios with configured terminal routes. Animation runs during live playback and respects the operating system's reduced-motion preference.

### Historical atlas

The Earth scenario serves its 2000 transport catalog at `/api/v1/worlds/world-2000/infrastructure`. The server validates and loads it once at startup. The browser requests it from the Map layers disclosure and reuses it across live updates and archived dates. Shared source groups keep provenance compact. At zoom five and above, the map renders viewport-visible buttons in screen-space cells and keeps existing markers across camera movements. The searchable site picker can focus any site. The catalog can cover territory outside the simulated economy. Historical points have independent IDs and do not participate in flow settlement. The global atlas loads country outlines and a compact directory at startup. The client requests subdivision polygons on entering the regional view. Both polygon layers share simplified arcs generated from the same partition. The national layer supplies the political fill at every zoom. The neutral land layer shares its boundary geometry with the political partition and carries no country ID. National labels use the original country footprints to keep overseas territories from shifting label placement.

## Verification boundaries

The supplied JSON scenarios are read in tests as data. Each calculation uses the `inputs` object and assertions use `expected`. The battle, policing, statistics and assembly calculations are isolated reference rules. The live world currently applies a subset of the economic and political rules and does not schedule those fixture-only episodes.

## Election calendar

Country definitions can supply separate legislative and presidential rules, anchored to first recorded polling dates. A legislative cycle stores the active term and last poll. A presidential cycle stores the officeholder, the active term duration and start, the past and next poll, and any pending handover. Presidential systems update the lower-house cycle and executive office through their respective elections. The same weekday projection handles polling windows such as the first Tuesday on or after 2 November.

Daily and month-close advancement run both calendars. Presidential polling records a simulated outcome and queues a handover for the inauguration. Dated presidential amendments are scenario inputs and can take effect for a later contest. They can change the next term duration, eligibility, or the inauguration date. A duration change applies to the next term by default. A law can explicitly recalculate the sitting term and trigger an overdue poll on the effective date. The result, handover date and new term length are fixed at polling and restored together. Inauguration dispatches link back to the poll. The view returns dates and officeholder information while source records stay in the data catalog and documentation.

Legacy snapshots seed missing schedules and retain their stored cabinet support, cabinet terms and dispatches. When a legacy snapshot postdates a presidential poll, calendar restoration uses the snapshot’s support score to reconstruct missing executive transitions. Existing officeholders and pending results are retained. For schedules with new amendments, legacy snapshots recover applicable term lengths and reproject future polls as of the saved date. The same save generation and run IDs apply.

### Shared rules and ballots

The Earth scenario names its electoral catalog and loads it once with the world definition. Similar lower-house systems reference shared immutable schedules. A country stores its own electoral anchors, chamber and country-level ballot roster. Party identities are defined once per country in the compact catalog and reused across years. Ballots are decoded into read-only year lookups for election processing.

The model keeps the current parliamentary result and any pending presidential winner in the world state. Earlier presidential terms are recorded only for offices that use a lifetime limit. Saved snapshots carry political state, and the static catalog remains a scenario asset. The API includes upcoming ballots only for the selected country. The simulation uses party support and deterministic weighted selection to resolve the ballot, with the old cabinet or executive rules as a fallback for missing years.

### Chamber composition and cabinet formation

The static assembly catalog stores party identities once per country alongside the opening chamber and contest reference results. A snapshot holds current seat counts, governing party IDs and a pending appointment when applicable. It keeps the outgoing cabinet during formation. The election dispatch records the seat plurality. The appointment dispatch links to the election and updates the government term and officeholder. Only the inspected country receives a seat table in the world view.

Existing saves recover the opening chamber or derive the latest seat distribution from the election date and saved winner where present. Recorded officeholders, government terms and election dispatches remain intact. Newly stored pending appointments resume from the saved cabinet selection and date.

The supplemental assembly catalog uses the same schema and transitions as the original catalog. An optional convening date activates a chamber with its initial seat composition. Daily advancement publishes a legislature dispatch on that date. A saved world past that date can reconstruct the chamber and its regular election cycle, and an earlier archive continues to show the scheduled convening date. Only the inspected country receives the full chamber projection. Appointed, indirect and transitional chambers can have a seat table without a regular election cycle.

### National leadership

Earth country definitions include an opening leader and a country-specific pool of fictional names. The dedicated presidency and parliamentary profiles supply their own opening offices. Generic cabinet-forming profiles store the current leader when the modeled office is part of the cabinet. Other profiles expose the opening authority. Iran exposes its Supreme Leader alongside the elected presidency. When a result has no verified nominee, the simulation picks a stable name using the accession date and office title and stores that name with the incoming officeholder. Restored snapshots retain existing names and fill missing officeholders through the electoral replay.

Public office and ballot view models carry affiliation labels. Historical and live events use the same event projection, which takes the winning affiliation from the structured result and rewrites older election copy where it contains a person. Candidate identities in the simulation preserve eligibility rules and replay.

### Parliamentary officeholders

Opening profiles carry the two offices and the governing parties. Parliamentary snapshots store each current officeholder and the date their tenure or term began. The cabinet decision updates the head of government when the incoming nominee takes office. The view displays verified governing parties while those cabinets govern. In republics with fixed head-of-state terms the daily calendar starts a successor term independently of lower-house elections. Head-of-state changes have their own dispatch.

For legacy runs and archives, the runner looks up cabinet decisions by branch and election dispatch ID when reconstructing missing offices. When a replayed election has no dispatch, the reconstruction starts from the saved government support score. The restored offices carry forward into subsequent snapshots.

## Global observer projections

The public safety state is part of each enabled country snapshot. Monthly settlement maintains four mutually exclusive incidence and reporting series, oldest-first police intake cohorts, a court backlog and referrals waiting for the next month. It stores the latest twelve published reports and folds older police work into a single backlog. A deterministic seed for each territory, month and category keeps incidence independent of how many reports a recording policy produces. Courts, police and public confidence use separate balances. The national map reads only the coverage length, rate and number of open issues.

Civic issues hold a regional timeline, a review date, status and a commitment within the modeled safety allocation of public consumption. The daily engine processes due reviews and scenario inputs. The monthly ledger supplies funding and publishes counts. Recorded episode types include petitions, assemblies, strikes, verified disorder, negotiations and commitments. Peaceful participation creates no offence or interruption. A verified disorder input requires a distinct cause. Strike hours account for documented overlaps. The issue and its dispatches persist together through the existing run store. The inspection endpoints read the selected checkpoint or the live run.

The default world response contains the country summaries, clock, recent events and active routes. A selection requests its country’s region rows and the selected financial detail. Regional thematic indicators can request global region metrics without global detailed accounts. The browser throttles background refreshes during playback and reloads a selection when it changes.

Large run and checkpoint payloads are compressed in SQLite before their checksums are recorded. The store can read both the compressed payload and the earlier JSON encoding. The worldwide model has a new save generation because the region and currency layouts changed.
