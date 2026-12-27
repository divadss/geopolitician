# Equipment and naval operations in World 2000

The scenario starts with the revised national totals in
[equipment-2000.tsv](../../data/catalogs/equipment-2000.tsv) and the dated overrides in
[security-2000.json](../../data/catalogs/security-2000.json). Totals include scenario
estimates. The counts, class proportions, service grades, dates of diffusion, operational
rates and costs below are gameplay assumptions. They are unsuitable for inferring the
actual strength of a historical navy.

## How to read the model

* **1–8.** Each day of combat uses the ready national stock. Attack boats can be nuclear,
  conventional or coastal. A separate strategic allocation can be reported in a
  [completed nuclear decision](nuclear-policy.md) if crews and vessels are available.
  Each response requires an independent review by the government. The strategic boats
  remain excluded from attack and equipment comparisons.
  Weekly wartime patrols resolve undersea detection, attacks against ships, antisubmarine
  losses and disruption of commercial shipping. Local waters use a coarse proximity
  test between ocean ports. More distant patrols depend on endurance and replenishment.
  The effect on trade is a reduction of available handling capacity at ocean ports.
  The game does not count individual merchant ships sunk.
* **9–15.** Corvettes, frigates, destroyers and cruisers form the surface screen.
  The [fleet profile](hardware-2000.md) separates patrol craft, replenishment, mine clearance,
  landing ships and other auxiliaries.
  Mine pressure on national approaches falls during clearance and after hostilities.
  Maritime reconnaissance draws on reconnaissance aircraft. Coastal batteries and
  ship-launched missiles use the existing national anti-ship reserve.
* **16–24.** Fighter capacity comes from the national register. Generic light, medium and
  heavy decks have 16, 32 and 56 slots respectively. Decks share a maximum of one fifth of the national fighter stock.
  Propulsion, maintenance and escorts modify sortie tempo, endurance and risk. A disabled
  deck loses its flight allocation until repaired. Lost aircraft aboard a sinking
  vessel are removed from the air register. Replacement uses the naval investment
  envelope and domestic shipyard orders. At full capacity a carrier takes at least
  202 days to repair and 2,190 days to replace. Existing air group slots remain the
  only link to naval formations.
* **25–35.** Opening grades differ by service, category and industrial base.
  Countries with no dedicated profile use a capped income-based fallback with
  category adjustments. Explicit inventory grades take precedence. The opening
  cohort grade stays stable for aircraft loss accounting. Combat effectiveness
  changes through age, investment, domestic capacity, import restrictions,
  spares, training and service spending. A purchased cohort ages from delivery.
  Imports are a category share. The simulation does not track the factory of each unit.
* **36–45.** Generations, stealth, tactical and strategic range, early warning,
  refuelling, electronic escort and satellite support affect detection or mission
  outcomes. Tankers use a share of the transport pool. Air missions draw from
  common daily support limits and a replenishing precision ammunition balance.
  Defence separates interception by fighters, outer and inner air defences,
  anti-ship missile defence and the strategic ballistic layer. An explicit strategic
  missile flight still requires the scenario's incident and defence data.

## Regression checks

The tests in WorldIntegrationTests.SpecialEquipment.cs cover stock conservation,
coastal and distant patrols, US and North Korean technology differences, an
unarmed landlocked control, aviation support by year, deck losses, repair and
serialization, and the impact of a simulated Korean war on commercial ports.
Use the normal Release build and the WorldSim.Tests project. The [historical check](naval-history.md)
covers the opening revision, the escort stress test and repair times. Other
classes and loss processes still need historical validation.

## World 2000 check

With event seed 17, declare PRK against KOR on the opening day and advance 65 days
with shocks enabled. The Korean port handling reduction from interdiction alone
was 0.49% on 10 January, 3.59% on 31 January, 7.77% on 28 February and 8.29%
on 6 March 2000 (previous register and rules, 3.43% on 6 March). The South Korean clearance allowance offset the mine component
in this run. This measures a capacity restriction, independent of how much trade
uses the spare capacity.

| Opening stock | Coastal boats | Diesel-electric | Nuclear attack | Strategic | Carriers |
|---|---:|---:|---:|---:|---:|
| PRK | 60 | 20 | 0 | 0 | 0 |
| KOR | 3 | 6 | 0 | 0 | 0 |
| FRA | 0 | 2 | 6 | 4 | 1 |
| USA | 0 | 0 | 57 | 18 | 12 |
| CHN | 0 | 59 | 5 | 1 | 0 |
| RUS | 0 | 10 | 18 | 12 | 1 |

A separate deterministic test starts with occupation of Russia and a confirmed
use in the simulation. The same seed with the US submarine stock in dock produces
no sea-based response. Restoring the active fleet's post-crisis save and closing
the next month produces no second response.
