# Historical naval calibration, World 2000

The [opening register](../../data/catalogs/equipment-2000.tsv) and the [fleet model](special-equipment.md)
use aggregate stocks. Commissioning, working up, refit, availability for combat and
retirement are different milestones. This pass uses commissioned hulls around
1 January 2000 with operational exclusions noted below. There is no ship identity
or historical schedule forcing later fleet totals. See the [research log](../../data/research/PROGRESS.tsv).

The [current inventory](hardware-2000.md) supersedes the older percentage assignments and uses
national role counts. The earlier campaign results below describe the calibration at the time of collection.

## Opening stock and role assignments

* The [Congressional Research Service, RL32665, historical table](https://www.congress.gov/crs_external_products/RL/PDF/RL32665/RL32665.421.pdf)
  counts 317 US battle force ships at the end of FY1999 and 318 at FY2000.
  Use 317 as an opening proxy. This changes the scope of the old game total,
  which included a much wider set of craft. Other countries still use broader
  definitions. Raw fleet sizes remain imperfect cross-country comparisons.
* US boats comprise [18 Ohio strategic boats](https://nuke.fas.org/guide/usa/slbm/ssbn-726.htm),
  [51 Los Angeles](https://en.wikipedia.org/wiki/Los_Angeles-class_submarine),
  [four Sturgeon including special use](https://en.wikipedia.org/wiki/List_of_Sturgeon-class_submarines)
  and [two Seawolf](https://en.wikipedia.org/wiki/Seawolf-class_submarine).
  The 57 nonstrategic hulls share one nuclear attack category. Later historical conversions are not scheduled.
  The surviving submarine pool is allocated by opening role shares.
* This leaves 242 US surface ships including [12 flight decks](https://en.wikipedia.org/wiki/List_of_aircraft_carriers_of_the_United_States_Navy).
  Nine used nuclear power. The model weights operational tempo and endurance by
  propulsion share. The 128 warships in the register include those 12 decks and
  [27 cruisers](https://en.wikipedia.org/wiki/Ticonderoga-class_cruiser),
  [28 Burke](https://en.wikipedia.org/wiki/List_of_Arleigh_Burke-class_destroyers)
  and [24 Spruance destroyers](https://en.wikipedia.org/wiki/Spruance-class_destroyer),
  and [37 Perry frigates](https://en.wikipedia.org/wiki/Oliver_Hazard_Perry-class_frigate).
  Surviving combatants preserve these relative weights. The other 114 hulls comprise 13 patrol, 21 replenishment,
  21 mine warfare, 38 landing and 21 other support ships as a scenario allocation.
* The [Japanese NIDS review, p. 188](https://www.nids.mod.go.jp/english/publication/east-asian/pdf/2000/east-asian_e2000_5.pdf)
  describes about 60 North Korean small submarines. Add a working stock of
  [20 Romeo boats](https://en.wikipedia.org/wiki/Romeo-class_submarine).
  Uncertainty includes overlap between inventories and unserviceable craft.
  Small boats contribute only in local waters. South Korea has
  [six Chang Bogo](https://en.wikipedia.org/wiki/Chang_Bogo-class_submarine)
  and [three Dolgorae](https://en.wikipedia.org/wiki/Dolgorae-class_submarine).
* The [French Senate, naval budget for 2000](https://www.senat.fr/rap/a99-0928/a99-09288.html)
  supports retaining two conventional boats alongside six nuclear attack
  and four strategic boats. China has [five Type 091](https://en.wikipedia.org/wiki/Type_091_submarine)
  in the attack role. The total Chinese inventory remains a scenario input.
  [Thailand's Matador availability](https://en.wikipedia.org/wiki/HTMS_Chakri_Naruebet)
  informs the opening qualification limit. Readiness and refits determine later assignments.

Additional submarine counts use service histories as proxies for availability.

| Country | Opening hulls | Basis |
|---|---:|---|
| Germany | 12 | [Type 206](https://en.wikipedia.org/wiki/Type_206_submarine) |
| Norway | 6 | [Ula](https://en.wikipedia.org/wiki/Ula-class_submarine) |
| Indonesia | 2 | [Cakra](https://www.nti.org/analysis/articles/indonesia-submarine-capabilities/) |
| Iran | 3 | [Kilo deliveries](https://www.nti.org/analysis/articles/iran-submarine-capabilities/) |
| India | 18 | [Nine Kilo, four Shishumar and five older boats](https://en.wikipedia.org/wiki/List_of_submarines_of_the_Indian_Navy) |
| South Africa | 3 | [Daphné](https://en.wikipedia.org/wiki/Daphn%C3%A9-class_submarine), readiness uncertain |
| Canada | 1 | [Oberon](https://en.wikipedia.org/wiki/Oberon-class_submarine), transition estimate |
| Croatia | 1 | Scenario allowance for Velebit as a coastal boat, serviceability uncertain |

The opening stock excludes boats in trials abroad in [Singapore](https://en.wikipedia.org/wiki/Challenger-class_submarine),
retired [Thai boats](https://en.wikipedia.org/wiki/Matchanu-class_submarine)
and later arrivals in [Bangladesh](https://en.wikipedia.org/wiki/BNS_Nabajatra),
[Myanmar](https://en.wikipedia.org/wiki/UMS_Minye_Theinkhathu) and
[Malaysia](https://www.nti.org/analysis/articles/malaysia-submarine-capabilities/).
The [operator list](https://en.wikipedia.org/wiki/List_of_submarine_operators)
is a screening source. For AGO, ARE, BEL, COD, DOM, ERI, FIN, IRQ, JOR, KWT, LBN,
LKA, MAR, MEX, NGA, OMN, PHL, SAU, SDN, TUN, URY and YEM the previous generated
counts have been set to zero as scenario assumptions pending dated evidence of
operational boats. These exclusions cover conventional military submarines and
coastal boats, leaving out diver delivery systems and civilian submersibles.

## Escort attrition

The [British order of battle](https://en.wikipedia.org/wiki/British_naval_forces_in_the_Falklands_War)
lists eight destroyers and fifteen frigates after excluding the Ascension
guardship Rhyl. Four sank (Sheffield, Coventry, Ardent, Antelope). Six sustained
moderate or major damage (Glasgow, Glamorgan, Antrim, Broadsword, Argonaut,
Plymouth). Slight or minor damage is excluded.

The controlled exercise uses 45 days from 1 May through 14 June 1982, 23 escorts
exposed from day one, unit tempo and vulnerability, and no replacements, returns,
separate air raids or disaster draws. A hit removes the ship for the rest of the
exercise. The daily probability equivalent is 1 − (13/23)^(1/45), rounded to
0.0126, with a sinking share of 4/10. The engine rounds expected counts
stochastically at group level. Test `NavalCalibrationEscortAttritionOverFortyFiveDays`
uses 4,096 seeds from 0. Means are rounded to two decimals.

| Coefficients | Sunk | Disabled |
|---|---:|---:|
| Previous, 0.018 and 0.34 | 4.37 | 8.50 |
| Revised, 0.0126 and 0.40 | 4.00 | 6.02 |
| Reference | 4 | 6 |

This is an in-sample stress test. Ships arrived at different times, and the
historical damage includes air attacks. The full game resolves air missions and
patrols separately. Applying the rate to a different engagement or adding
several simultaneous hazards can overstate losses. The test does not establish
rates for carriers, submarines, other periods or an entire war.

## Repairs

Full supply and industrial capacity give the following service times in days.
There is one routine and one major work stream per inventory row. Queue progress
is saved independently. A completed repair cannot turn into a delayed sinking.
Purchased hulls can be repaired and have no free replacement.

| Category | Routine | Major | New hull | Evidence and assumptions |
|---|---:|---:|---:|---|
| Surface | 30 | 350 | 730 | [Tripoli](https://en.wikipedia.org/wiki/USS_Tripoli_(LPH-10)) after a mine strike, [Samuel B. Roberts](https://en.wikipedia.org/wiki/USS_Samuel_B._Roberts_(FFG-58)) from strike to sea trials. [Cole](https://en.wikipedia.org/wiki/USS_Cole_(DDG-67)) illustrates a longer tail. |
| Carrier | 202 | 540 | 2,190 | [Forrestal](https://en.wikipedia.org/wiki/1967_USS_Forrestal_fire), 19 September 1967 to 8 April 1968 in yard. Longer work is a scenario assumption. |
| Submarine | 90 | 1,530 | 1,095 | Routine estimate and severe upper case based on [San Francisco](https://en.wikipedia.org/wiki/USS_San_Francisco_(SSN-711)) after grounding in 2005. |

Yard time and time from incident to trials have different boundaries. These cases
span several eras and include accidents. The nominal times, new construction,
yard costs and 20% severe share of eligible nonfatal hits are working assumptions.
Disasters put all surviving damaged hulls into major repair. Low supply extends
both queues, and competing programmes share domestic orders.

## Reduced historical campaigns

The [results](naval-history.csv) compare the previous implementation with this
pass. Reproduce the current columns with the Release CLI and
`python3 scripts/historical-campaigns.py --replicate --out /tmp/sea-history`.
Match rows with a nonempty `passes` field by case and metric in the distribution,
replication and verification CSV files. Each row compares the median of 30
runs with a reference point, interval or bound. Previous columns come from
the pre-change run using the same seeds and default production tuning.

* The optional 13th participant field estimates crew per exposed hull in the
  reduced campaign. The previous fallback of 210 remains for unknown mixes.
  The British value of 245 reflects a mix of [Type 21 frigates](https://en.wikipedia.org/wiki/Type_21_frigate)
  with 177 personnel, [Type 42 destroyers](https://en.wikipedia.org/wiki/Type_42_destroyer)
  with roughly 250, [Leanders](https://en.wikipedia.org/wiki/Leander-class_frigate)
  with 260 and larger [County destroyers](https://en.wikipedia.org/wiki/County-class_destroyer).
  The Argentine value of 310 allows for [smaller craft](https://en.wikipedia.org/wiki/Argentine_naval_forces_in_the_Falklands_War)
  alongside [older destroyers](https://en.wikipedia.org/wiki/Allen_M._Sumner-class_destroyer)
  with over 330 and a [large cruiser](https://en.wikipedia.org/wiki/ARA_General_Belgrano).
  These are approximate complements. The simulation does not prescribe which ships sink.
* The reduced model now draws naval losses independently so that a ship loss
  no longer changes random land combat and logistics draws on subsequent days.
  Actual changes to transport capacity still affect landing strength.
  A sector covers up to 600 km. When the accessible front is larger,
  local progress counts in proportion to the share covered. This adjustment
  concerns the single-sector historical exercise. World 2000 resolves sectors
  separately and continues to use its original frontage limit.
* Across nine conflicts and three batches of 30 seeds, all 105 scored medians
  meet the existing tolerances. The figures below average absolute percentage
  errors of the nine medians per batch. Deaths use military or combined deaths
  according to the source for each conflict. The 2022–24 Ukrainian duration is
  a lower bound with censoring at the end of 2024.

| Seeds | Duration before | Duration after | Deaths before | Deaths after |
|---|---:|---:|---:|---:|
| 1–30 | 16.74% | 15.27% | 15.05% | 12.43% |
| 31–60 | 16.37% | 14.93% | 15.87% | 14.03% |
| 61–90 | 16.18% | 14.54% | 13.63% | 12.07% |
| All batches | 16.43% | 14.91% | 14.85% | 12.84% |

These results include all changes to the exercise. Previously inspected
campaigns and seeds were reused, so this is regression evidence. Even within
tolerance, the Falklands medians remain long (101–102 days against 83) and
understate wounded (1,804–1,909 against 2,432). Estimated military deaths
range from 898 to 989 across batches. The reference series differ, with
1,001 in COW and [904 in IWM](https://www.iwm.org.uk/history/a-short-history-of-the-falklands-war).
