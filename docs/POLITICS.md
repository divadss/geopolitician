# Political simulation in World 2000

The election calendar runs daily. A monthly review follows the closing of population, labour, household, market and fiscal accounts. Its first report is dated 1 February 2000. Government decisions take effect through subsequent budgets. Players can change party support through the credit system. The game immediately recalculates regional preferences and ballot weights, preserving completed elections and the current distribution of seats.

The starting snapshot, old saves without a report and isolated calendar fixtures use the existing roster and assembly logic until a monthly report exists. Recorded polls can still determine the calendar, the size of the house, reserved seats and specified constitutional events. In an active party contest the engine counts current regional preferences. Historical results do not set the winner. The model describes a possible history from the starting date.

## Coverage of the thirty changes

| # | Mechanism | What changes during a run |
|---|---|---|
| 1 | Voters | Seven mutually exclusive groups use the age distribution, local density, education, employment, industry and poverty. People aged 15–17 are approximated as 6% of the working-age band. The model uses secularism and measured differences in local preferences. Religious affiliation does not prescribe a vote. |
| 2 | Programmes | Twelve positions cover markets, taxes, welfare, social change, migration, openness, international integration, environment, decentralization, civil liberties, secularism and defence spending. |
| 3 | Support | Each regional group weighs programme distance, loyalty, credibility, candidate appeal and perceived performance. Turnout and population weight national support. |
| 4 | Elections | D’Hondt, Sainte-Laguë, plurality, transfers, two rounds, mixed compensatory and parallel rules have separate allocation paths. Preferential systems give extra weight to candidate appeal. The model also covers partial renewal, a second chamber in ten countries, regional and municipal contests, and referendums on some reforms. |
| 5 | Party life | Annual reviews can create or split a party, merge or dissolve a weak extra-parliamentary group and revise programmes. A split affects future support without reassigning elected seats. |
| 6 | Leaders | Leaders age and accumulate experience. Health, ambition, appeal, internal unity and congresses affect succession. Historical names and generated names can coexist. Personal attributes are simulation estimates. |
| 7 | Coalitions | Compatible parties negotiate in order of programme distance, adjusted for trust and previous cooperation. Conflicts over liberties can exclude a partner. The calendar handles formal support, minority government, caretaker appointments and early elections. |
| 8 | Ministers | Cabinet parties divide five portfolios. Ministerial ability and integrity, administrative reach and finance affect implementation speed. |
| 9 | Legislation | A proposal is followed by a vote, rejection or adoption, then incremental implementation. A modeled upper house can block a proposal. A permanent council can decide bills in a system without a legislature. A suspended chamber or a provisional or annulled result puts ordinary proposals and votes on hold. Implementation of previously adopted laws continues. The next budget uses enacted service, payroll and transfer adjustments. |
| 10 | Memory | The monthly performance estimate retains 91% of the previous score. Inflation, wage changes, growth, approval and social stress enter the update. |
| 11 | Campaigns and polls | Campaigns start within 120 days of a scheduled national poll. Surveys add sampling noise and media bias. The observer sees current estimates and recorded results separately. |
| 12 | Interests | Labour pressure and economic concentration affect the agenda. A procurement inquiry affects confidence and measured corruption. |
| 13 | Crises | Falling stability, loss of confidence or low elite support can start a crisis. Established constitutional procedures remain in effect. |
| 14 | Political panel | Open Politics after one month to inspect seat distribution, party and leader profiles, the electorate, cabinet, votes and recent changes. |
| 15 | Historical calibration | See the dated catalog and limitations below. |
| 16 | Regimes | The model distinguishes dynastic, one-party, clerical, military, personalist, electoral, hybrid and transitional institutions alongside democracies. |
| 17 | Power blocs | Six blocs share 100 points of influence. Each tracks an ally, loyalty, cohesion and ambition. |
| 18 | Legitimacy | Public approval, civil rights, corruption, unrest, regional authority and elite support affect legitimacy and stability over time. |
| 19 | Factions | Reform wings respond to electoral performance and pressure for reform. Internal disagreement weakens cohesion and changes the odds of a split. |
| 20 | Succession | Internal succession uses health, age, regime and challenges from competing blocs. Scheduled transfers and separately elected offices use their own calendars. |
| 21 | Opinion | Private approval and public declarations diverge under restricted competition. |
| 22 | Restricted contests | Eligibility and media influence change which parties can appear on the ballot and how votes are counted. Appointed and nonpartisan seats remain separate. |
| 23 | Patronage | Concentrated markets and weak oversight increase dependence on patronage. Its benefits and costs differ across blocs. |
| 24 | Information | Media control affects survey bias, campaigns and the likelihood that an inquiry reaches public attention. |
| 25 | Regional authority | Local approval, administrative ties, social stress and past local contests influence the ability to implement national measures. |
| 26 | Leadership crises | A prolonged crisis can trigger a cabinet reshuffle or a leadership change in an internally appointed office. |
| 27 | Institutional drift | Electoral safeguards and expanded executive powers gradually change political competition, checks and liberties. Constitutional changes wait for a year of institutional continuity and pause during an existing transition. |
| 28 | Country profiles | The country-specific starting profiles include China, North Korea, Saudi Arabia, Iran, Cuba, Russia, Myanmar, Libya, Belarus and Vietnam. |
| 29 | Power panel | Power and influence shows the leading institution, incumbent, interests, ties between blocs, loyalty and pressure for reform. |
| 30 | Audit | Every monthly review checks the conservation and bounds described below. Annual samples include regime counts, participation estimates, crises and stability. |

## Evidence and approximations

Run `python3 scripts/political-baselines.py` from the repository root to regenerate [political-baselines.json](../data/catalogs/political-baselines.json). The script joins the dated [party research](../data/research/inbox/m2-party-platforms) to opening mandates by country and party ID. It uses 917 party records in 163 countries. A specific study overrides a broad estimate only on axes with a value. Estimates from expert judgements are still estimates. The script excludes post-opening evidence. The two assembly catalogs, leadership, ballots, competitive calendars and 1999 institutional evidence provide the rest of the starting context.

The [IPU pilot](../data/research/inbox/m2-elections/ipu-turnout-1996-1998/packet.json) anchors turnout in Australia, Czechia, Germany, Japan and the United Kingdom. [Sierra Leone](../data/research/inbox/m2-elections/sle-parliament-and-presidency-1996-2002/packet.json) uses the 1996 IPU estimate. A 68% weight on the last pre-start turnout is a modeling assumption. It leaves room for local conditions and changing legitimacy. These records count registered electors, while the simulation estimates the eligible population. Opening vote shares are normalized over represented groups. Where unavailable, seat shares supply the starting weight. Missing programme dimensions use family, institutional profiles and deterministic variation.

Electoral rules approximate national practice around the starting date. Administrative regions stand in for districts, and generated subdistricts introduce variation in plurality contests. Ireland and Malta use a party-level approximation of the transferable vote. A list can win another seat with each additional Droop quota in its district. The remaining votes of an eliminated list transfer to the closest remaining programme. The mixed model holds total seats fixed. Upper chambers start with estimated shares and renew on a three-year cycle. Municipal results summarize the leading affiliation per region. These rules omit individual ranked ballots, district boundaries, all legal exceptions and complete municipal councils. A civic forum outside an elected party system is a modeled opinion group. Power blocs are institutional aggregates. The model does not reconstruct private biographies or personal patronage networks.

The observer receives the latest completed monthly report only for the selected territory. Results from the legislative ballot are shown only after a non-provisional count. Internal weights, undecided votes and estimates of future turnout are excluded from that report. A historical snapshot keeps its own data. Retention is bounded to ten bills and 24 recent political records per government, alongside the existing dispatch archive.

## Reproduction

Build Release and run the following from the repository root.

```sh
dotnet test tests/WorldSim.Tests -c Release --no-build --filter FullyQualifiedName~PoliticsTests
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit data/scenarios/00-world.json 7305 2000
```

Monthly checks reconcile party support, polls, ballot weights, electorate shares, regional totals, influence, turnout, upper-house seats and bill implementation. The tests exercise allocation rules, a counterfactual election, a succession, a party split, memory, legal change, opening records and save serialization. The observer tests check selection, disclosure and historical snapshots. A balanced simulation is evidence of internal consistency. Historical calibration remains partial.

### Calibration run with seed 2000

The 7,305-day Release run through 1 January 2020 covered 198 governments and 3,470 regions. The audit recorded zero consistency failures in 240 monthly closes. The food, debt and output checks in `scripts/economy-audit.py` also passed on this report.

| Observation | Parties and opinion blocs | Active leadership crises | Mean turnout estimate | Mean stability | Liberal democracies |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 Feb 2000 | 1,004 | 0 | 66.1% | 60.3 | 38 |
| 1 Jan 2010 | 1,071 | 6 | 69.9% | 63.9 | 39 |
| 1 Jan 2020 | 1,096 | 1 | 73.8% | 73.1 | 44 |

Means weight each government equally. Turnout here is an internal estimate across the whole sample, including countries without a competitive ballot. Only counted turnout is published to the observer. The upward drift in stability and participation warrants comparison with longer historical series. The run exercises one seed and does not establish historical accuracy for every country.
