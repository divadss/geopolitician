# Implementation status and roadmap

| Milestone | Implemented | Remaining |
| --- | --- | --- |
| M0 · Time and map | Wrapping atlas with 3,470 regions, political, physical and combined views, thematic shading, zoom-dependent landscape names, detailed lakes, rivers and clickable settlements. Toggleable borders, names and flags. Six speeds, pause and stepping, configurable annual archives, snapshot checksum recovery, CI and a small-world performance baseline. | Complete |
| M1 · Live economy | Sector labor and production, independent GDP accounts, fixed-price comparisons, capital and stocks, fiscal financing, energy and staple trade, tourism, passenger capacity and fares, civil terminal capacity allocation, public-service availability, currency union and causal reports | Calibrate workforce, wages, fares, service and terminal capacities |
| M2 · Politics | Political profiles and twelve map axes for all live governments. Regional preferences and modeled ballots, national and district seat rules, coalition formation, confidence and supply, confidence loss and caretaker succession. Exceptional early elections, reruns, chamber transitions, presidential runoffs and dynastic succession. Reforms affect ownership, service financing and operating authority. The isolated fixture tests both stateless arrangements and state restoration. Public safety reports, police and court queues, civic timelines and map indicators. The CLI runs the supplied reference cases. | See [M2 implementation and model scope](M2.md). |
| M3 · Historical world | 198 live governments, 3,470 regions, 170 offline thematic tiles and 1,596 period transport sites. Census and JRC estimates calibrate the opening regions. The scenario records 180 historical exchange arrangements, 197 documented opening monetary authority situations, 17 organizations and 187 NPT party records. The atlas reconstructs Czech boundary transfers and Philippine administration of Lawak. Territory details include 35 evidence-backed regional flags. Published transport measures cover 169 airports, 98 ports with cargo tonnage and 28 ports with container counts. The offline audit verifies packaged assets and the first global accounting month. | Complete opening boundary and flag evidence, comparable transport capacity and further opening legal and monetary evidence. See [M3 acceptance and data gaps](M3.md). |
| M4 · Defense and diplomacy | Regional contests, coalitions, ceasefires, daily replay, striped military occupation, bilateral territorial proposals and ratified transfers. Dated mediation channels affect willingness to negotiate. WTO admissions determine access to trade consultations and panel requests. Branch accounts, reserve service, dated memberships, votes, deterrence, aid and sanctions. Civilian losses, displacement, capital damage and reconstruction. The fictional laboratory exercises abstract bombardment, nuclear reserves, nuclear use, formation orders, foreign stationing and service losses. Dated branch staffing, monthly births and deaths, staple sanctions and earmarked reconstruction grants settle in their respective accounts. | Broader historical coverage of treaties, military facilities and local demographic rates. See [M4 implementation and remaining scope](M4.md). |
| M5 · Long-run dynamics | Financed research with delayed results, bilateral trade diffusion, regional adoption, crop seasonality, tourism output and catalog validation | Technology calibration, live event evaluation across the catalog, demography, services, production inputs, banking, disasters and related reporting |
| M6 · Release | Read-only screen for annual snapshots, comparison for the energy scenario and a browser test | Persistent alternative branches, broader calibration, accessibility and performance testing, full data provenance and recovery tests |
| M7–M8 · Accounts and interventions | Durable local commands with stable run, branch and command IDs. Original proposed catalog preserved | Hosted worlds, identity, authorization, credits and settlement |

Otevřené historické údaje a postup předávání rešeršních dávek jsou v [datovém pořadníku](../data/research/BACKLOG.md).

## Next implementation step

M3 defines the opening state used by the game. Dated boundary and flag verification and regional statistical calibration remain open in [M3](M3.md). Treaty additions require a rule that affects economic accounts, diplomatic options or another simulated outcome. M4 covers live treaty and alliance decisions.

Subsequent economic work covers calibration of workforce, wages, fares, service and terminal capacities and further settlement checks.

## Open work from M1–M3

| Milestone | Follow-up and evidence of completion |
| --- | --- |
| M1 | Calibrate workforce, wages, fares, civil services and terminals against period evidence and verify that both sides of each affected market reconcile. |
| M2 | Preserve uncertainty for estimated regional preferences, ballots and initial public-safety inputs. M3 advances their historical calibration, and M5 expands civic events and their links to economic outcomes. |
| M3 | Verify dated national and regional boundaries, national flag evidence, regional socioeconomic data, issuer details and comparable transport capacity. Regional flag research is deferred. Verify each new input through the opening audit and couple treaty additions to a simulated outcome. |

## Verification

Published population shares calibrate all 16 German Länder, Japan's 47 prefectures and the 50 U.S. states plus the District of Columbia. These shares set opening regional populations and affect regional workforce, output and energy demand. The audit checks 114 regional allocations, their published reference totals and the first monthly settlement. [Population sources and calibration](M3.md#rebuild)

The territory inspector uses 40% of the desktop viewport and a full-screen layout on phones. Browser checks cover region selection, switching views, resizing with the panel open and restoring focus when the mobile panel closes.

Country flags appear next to the name in territory details. The optional flags layer shows opening national flags and selected regional flags at closer zoom, with spacing between markers. Military flags are part of the defense overlay.

The map suppresses labels during zoom-out transitions across tile levels until placement completes at the current scale. A browser regression delays coarser label tiles and checks that labels disappear during the transition and return afterward.

The M0 browser checks load detailed lakes at regional zoom and open Prague through its settlement marker with the atlas set to country level. The historical opening checks verify Ukrainian ownership of Crimea and Sevastopol in both polygon levels, the territory browser and the currency profile.

The Release suite covers electoral amendments, separate presidential and legislative schedules, term limits and a runoff, seat conservation, no-confidence votes, constitutional vetoes, cabinet handovers, chamber suspension and replacement, and an annulled poll. The institutional fixture checks legal effect, practical implementation, both stateless arrangements and restored tax collection. The suite also covers archives, financial reconciliation, shipment capacities and public safety accounting. Browser flows cover the global atlas, political profiles and the dated Czech reform, historical infrastructure, civic reports and shared browser state.

## Current simplifications

The public world uses fixed scenario inputs and deterministic rules. The isolated laboratory fixture verifies additional uncalibrated mechanics. Scheduled disruptions use paired comparisons with identical starting conditions. The coupled model can carry unused industrial energy into later months. The isolated test applies the supplied stock table with full industrial uptake. The household, wage and investment parameters remain illustrative. The staple market connects three fictional regions. Visitor spending is an aggregate local service. Fare accounting uses illustrative prices in its control scenario. School admissions and healthcare access use illustrative budgets and staffing in two Lydia regions. The historical atlas combines documented transport anchors with period atlases and georeferenced records. Terminal capacity allocation is exercised by eight fictional nodes in a dedicated test fixture. The Earth atlas holds the 2000 reference layer across simulated and archived dates. Population changes reflect configured displacement, civilian losses, births and baseline deaths. In World 2000, regional birth and death estimates use country and area rates from the UN for 2000. General-purpose migration and finer subnational rates remain open. The same economic, fiscal and energy mechanisms run for every mapped territory. Opening national data use historical observations where available. Regional distributions, missing national values and several model parameters use documented estimates. Election schedules use verified dates and applicable rules where available, with shared estimates for gaps.
