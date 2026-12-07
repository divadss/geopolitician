# Implementation status and roadmap

| Milestone | Implemented | Remaining |
| --- | --- | --- |
| M0 · Time and map | Full-viewport atlas with 258 country profiles, 4,596 subdivisions, unique political colors and shared national borders, physical and combined map views, density, first flags, six speeds, pause and stepping, saved snapshots, CI and a small-world performance baseline | Complete landscape labels and overlays, configurable archive retention and recovery from a corrupt current snapshot |
| M1 · Live economy | Sector labor and production, independent GDP accounts, fixed-price comparisons, capital and stocks, fiscal financing, energy and staple trade, tourism, passenger capacity, civil terminal capacity allocation, public-service availability, currency union and causal reports | Calibrate workforce, wages, service and terminal capacities. Add passenger fares |
| M2 · Politics | Historical parliamentary terms and first polling dates for Czechia, Germany and Norway, with scheduled term amendments and daily events. Government support and tax decisions. Civilian accounting rules verified in isolated fixtures | Autonomous governance profiles, succession, enacted reforms, civic incidents and police and court queues connected to the live world |
| M3 · Historical world | Global reference geography and national statistics for 2000 where available, three live economies and 22 sourced transport sites | Year-2000 registry and boundaries, historical ADM1 data, currencies, flags, institutions, leaders and full scenario import and historically calibrated transport routes |
| M4 · Defense and diplomacy | Two-region score replay verified against the supplied abstract fixture | Live diplomacy, institutions, treaties, ceasefires, governance changes and crisis response |
| M5 · Long-run dynamics | Simplified technology growth, crop seasonality, tourism output and catalog validation | Live event evaluation across the catalog, demography, services, production inputs, banking, disasters and related reporting |
| M6 · Release | Read-only screen for saved dates, comparison for the energy scenario and a browser test | Persistent alternative branches, broader calibration, accessibility and performance testing, full data provenance and recovery tests |
| M7–M8 · Accounts and interventions | Durable local commands with stable run, branch and command IDs. Original proposed catalog preserved | Hosted worlds, identity, authorization, credits and settlement |

## Next implementation step

Extend the historical registry with sourced parliamentary and executive election rules and observed 2000 starting data. Distinguish the applicable law, observed dates and projected simulation outcomes for each new jurisdiction. Expand live country coverage as that calibration becomes available.

Subsequent economic work should add passenger fares, calibrate workforce, wages and service and terminal capacities, and preserve the existing financial reconciliation checks.

## Verification

The 54 .NET checks cover the historical election calendar, effective-date amendments, archives, financial reconciliation, shipment capacities and civil services. Four browser flows cover the global atlas, Czech regional accounts, shared browser state and historical transport infrastructure.

## Current simplifications

The public world uses fixed scenario inputs and deterministic rules. The isolated laboratory fixture verifies additional uncalibrated mechanics. Scheduled disruptions use paired comparisons with identical starting conditions. The coupled model can carry unused industrial energy into later months. The isolated test applies the supplied stock table with full industrial uptake. The household, wage and investment parameters remain illustrative. The staple market connects three fictional regions. Visitor spending is an aggregate local service and fares remain unmodeled. School admissions and healthcare access use illustrative budgets and staffing in two Lydia regions. The historical atlas uses documented 2000 transport sites. Terminal capacity allocation is exercised by eight fictional nodes in a dedicated test fixture. The Earth atlas holds the 2000 reference layer across simulated and archived dates. Population is fixed in the three live economies. The global atlas can display published national observations independently of the live model.
