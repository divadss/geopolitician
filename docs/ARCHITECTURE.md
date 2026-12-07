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

SQLite commits a new current run state, monthly or manual checkpoints, events and command results in one transaction. Duplicate command IDs return the original result, and reuse with different content returns a conflict. The browser reads current or saved snapshots through the same projection. It uses SignalR to invalidate live reads and periodic HTTP synchronization on a dropped connection. It estimates the fractional progress of the day locally. Calendar dates appear after a host commit.

The event table stores scoped, dated records and cross-references independently of the last saved snapshot. Checkpoint reads validate a SHA-256 digest. Corruption produces a diagnostic and fails the read. Automated recovery from a previous snapshot and replay of an event log are future work. The local deployment exposes observer controls on loopback and has no hosted identity module.

## Economic model

Energy is conserved for each region. Production and imports supply priority household demand, industrial demand and the remaining stock. Actual deliveries are calculated once for each contracted link and saved with the monthly results. Industry output scales with available energy. Employment and satisfaction respond gradually. Price levels, purchasing power, technology, seasonal food stocks, tourism production, taxes, fiscal balance and a simple monetary response are calculated at the monthly close.

Countries sum the corresponding region values. Germany and Norway use national aggregate records in the demo. Czechia derives its total from 14 ADM1 regions. Two fictional countries share a single currency record and regional price changes are weighted by population for the shared monetary decision.

Industry and private services each carry jobs, available hours, hours worked, payroll and value added. Industry production is constrained by planned orders, productive capital, labor and energy. Unused industrial energy returns to stocks. Private services settle at the amount delivered during the month. Opening household cash and income fund purchases, while retail and investment orders determine how much production is sold, invested or carried in inventory.

Production GDP sums sector value added, public services at cost and collected product taxes. Expenditure GDP sums actual household and public consumption, fixed investment, inventory changes and net exports. Inventory changes use the month's prices for both quantities, so revaluation leaves GDP unchanged. One shared energy price in USD values both ends of each flow. Domestic accounting converts those flows at the opening exchange rate. Real GDP uses scenario base-year prices and reference exchange rates for energy. The GDP per capita map uses annualized real GDP with the scenario's fixed 2000 USD conversion.

Income tax applies the collection rate and updates the relative tax base toward its long-run response. Regional payroll tax, sales tax, public-service purchases and transfers sum to the national budget. Treasury cash covers a deficit before the model borrows. A surplus repays outstanding debt and any excess stays available as cash. Capital rises with delivered capital goods and falls with depreciation. The tax panel decomposes modeled receipts into a direct rate effect and a base effect.

The new monthly accounts are optional fields in stored snapshots. Earlier snapshots retain their published economic indicators. Their detailed accounts become available from the next completed month. To continue from an older save, the model initializes missing goods stocks, productive capital and household cash from scenario defaults.

### Staple-food market

The fictional laboratory defines opening stocks, monthly domestic demand and one annual harvest per participating region. At the close, physical stocks and that month's harvest meet domestic requirements first. The market offers the surplus to regions with a deficit through direct routes. Simultaneous rounds split capacity among competing routes. Each settlement is limited by the origin's surplus, the destination's unmet demand and the route's remaining capacity.

Unfilled physical demand raises the shared market price by up to 60% over the reference price. Both ends of a shipment use the same USD price and convert at their opening exchange rates. Harvest, household purchases and stock changes use that same local commodity price in the participating regions. Household purchases are limited by the remaining budget after energy. Stocks carry over in physical units. Freight, tariffs, spoilage and onward shipment are outside this first market.

The world saves the settled route identifiers, capacities, deliveries and price with the monthly snapshot. Archived months keep their saved stocks and ship volumes. On resumption of a pre-market save, configured regions enter the market with their existing food stocks. The harvest comparison replays a fresh scenario with identical initial conditions and switches off only the harvest shortfall in the baseline. During the shortfall month, downstream event links are emitted for regions with unfilled demand whose imports were reduced by the lost harvest.

### Tourism and passenger connections

The laboratory has separate regional destinations and air, road and sea links. Annual demand is distributed over each destination's twelve season weights. Relative local costs, exchange rates and the origin's prior disposable income affect bookings. Current wage income and savings fund visits after protecting energy and staple consumption. The booking algorithm allocates passenger seats, shared bed-nights, visitor service capacity and origin budgets in that order. Unfilled trips are cancelled for the month. Day visits use seats and services and leave accommodation capacity available.

One USD amount per settled route is converted into both parties' local currencies at their opening exchange rates. Traveler spending is household consumption and a purchased service in the origin. At the destination, visitor services and their sales tax appear once in production GDP. The same gross receipt appears as a sale to another region in expenditure GDP. Domestic interregional transfers remain separate from cross-border tourism receipts. Visitors do not change destination population. Passenger fares, travel intermediaries and itemized destination purchases remain future work.

Passenger routes and realized volumes are part of the monthly snapshot. The route restriction example compares the reduced seats with normal capacity and records causal dispatches when destination arrivals fall. The map shows passenger connections separately from energy shipments. Tourism indicators show overnight stays, bed occupancy, international receipts and the direct share of gross value added.

### Education and healthcare

The laboratory has an annual September intake and a monthly healthcare settlement. Each service takes the minimum of funded units, physical units and staffing capacity. Staffing capacity converts full-time equivalents to seats or treatments. The annual school report remains available until the next intake.

Providers serve local patients first. Competing referrals share remaining provider capacity within direct connections and their monthly limits. The same allocation routine settles food routes and provider capacity. Healthcare uses whole treatments and leaves any capacity left by rounding available in the provider's report. A referral updates residence coverage and provider activity once each. The two totals reconcile without moving population or counting the service twice.

Schooling and healthcare are assigned shares of the provider region's existing public-service appropriation. A referral carries no second budget charge at residence. Funded limits and staffing are illustrative inputs. The first model holds funded units fixed in real terms and uses the existing nominal budget index. Training, graduates, the billing contract and effects on health outcomes remain future work.

Snapshots save the school intake, care statistics and the referral ledger. Separate replays disable the school staffing loss or the healthcare connection restriction while holding the other conditions fixed. A referral dispatch links to the connection only when fewer residents receive care after allowing for the usual route capacity and competing referrals.

### Civil terminals

A dedicated test fixture configures civil ports and airports on the laboratory's regional routes. Each terminal belongs to an ADM1 region and constrains handling at both ends of a route. Passenger trips, energy and staple-food cargo each have a capacity in their existing units. Incoming and outgoing volumes share capacity within each category.

The engine calculates eligible volumes before terminal handling. Routes share capacity proportionally at both endpoints. Subsequent allocation rounds offer unused capacity to compatible routes with remaining demand. Passenger volumes are rounded to whole trips. Unshipped cargo stays in the origin's stock and travellers whose trips are cancelled spend nothing on those trips. Service and lodge capacity is planned before terminal handling. This first version leaves released bookings unfilled for the month.

Snapshot entries record a terminal's available capacity, handled volumes and the resulting route movements. A paired run disables the terminal disruption. An affected route also links to the applicable terminal dispatch through its stored cause ID. The client supports markers and aggregate freight and passenger symbols for scenarios with configured terminal routes. Animation runs during live playback and respects the operating system's reduced-motion preference.

### Historical atlas

The Earth scenario serves its 2000 transport catalog at `/api/v1/worlds/world-2000/infrastructure`. The server validates and loads it once at startup. The browser requests it when the layer is enabled and reuses it across live updates and archived dates. The catalog can cover territory outside the simulated economy. Historical points have independent IDs and do not participate in flow settlement. The global atlas loads country outlines and a compact directory at startup. The client requests subdivision polygons on entering the regional view. Both polygon layers share simplified arcs generated from the same partition. The national layer supplies the political fill at every zoom.

## Verification boundaries

The supplied JSON scenarios are read in tests as data. Each calculation uses the `inputs` object and assertions use `expected`. The battle, policing, statistics and assembly calculations are isolated reference rules. The live world currently applies a subset of the economic and political rules and does not schedule those fixture-only episodes.

## Election calendar

Country definitions can supply an initial electoral law with an observed first polling date and a regular term. Each country snapshot carries the active term and the last polling date. The daily engine checks scheduled legislation and elections independently of monthly economic settlement. Commands that advance several days still store the election dispatch on the polling date. Legacy snapshots derive a schedule for their date while preserving their stored cabinet term and support.
