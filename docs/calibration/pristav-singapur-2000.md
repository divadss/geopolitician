# Přístav Singapur před začátkem hry

[Roční výkaz M650381](https://data.gov.sg/datasets/d_6e7db201519a230fed9fcc2e3f6516d8/view) a [měsíční výkaz M651101](https://data.gov.sg/datasets/d_9eba4566b01827e386c9ae54c6b01629/view) vydává singapurský statistický úřad podle údajů Maritime and Port Authority of Singapore. [Zdrojová dávka](../../data/research/inbox/m3-port-capacity/singapore-mpa-cargo-containers-and-port-activity-1999-2001/packet.json) obsahuje tři roky provozu včetně jednotlivých měsíců. Hmotnost nákladu je v metrických tunách. Kontejnery v TEU, hrubá prostornost připlouvajících lodí v GT a prodej lodních paliv se vykazují odděleně.

| Rok | Celkový náklad v tunách podle ročního výkazu | Rozdíl součtu měsíců proti roku v tunách | Kontejnery v TEU za rok |
| --- | ---: | ---: | ---: |
| 1999 | 325 902 200 | 0 | 15 944 800 |
| 2000 | 325 591 000 | +200 | 17 086 900 |
| 2001 | 313 487 000 | 0 | 15 571 100 |

Pro rok 2000 dává součet měsíčních údajů 113 329 300 tun ropného a 212 261 800 tun ostatního nákladu. [Výroční zpráva MPA 2008](https://www.mpa.gov.sg/api/media/8b400397-2884-4296-bcd9-7c9432468ad9/mpa_annual_report_2008.pdf#page=12) uvádí po zaokrouhlení stejné hodnoty. Kategorie kusového a hromadného nákladu představují jiné rozdělení téhož celku. První [oznámení z 1. února 2001](https://www.mpa.gov.sg/media-centre/details/shipping-tonnage-handled-by-the-singapore-port-crosses-900-million-gross-tons) uvádí za rok 2000 o 519 000 tun více než pozdější řada. Důvod této revize zůstává otevřený.

## Zapojení do World 2000

Do atlasu `port-singapore` přebíráme celkovou hmotnost z roku 1999, posledního uzavřeného roku při startu. V březnu 2000 bylo odbaveno 1 512 400 TEU, nejvíce v tomto roce. Dosavadní odhad měsíční průchodnosti 1 562 000 TEU v rešerši leží nad tímto pozorováním. Ani jeden údaj neurčuje projektovanou kapacitu konkrétního terminálu.

Souhrnný údaj námořního přístavu je v modelu přiřazen k bráně v regionu SG-01. Herní koeficient pro přístavní obsluhu je odmocnina poměru ročního objemu v tunách k deseti milionům tun, omezená na 0,65 až 2,5. Singapur tak dosahuje horní meze 2,5. Tento odhad násobí základní průchodnost pro jídlo tvořenou počtem obyvatel regionu děleným 40 000. Při zapojení společného zásobování může vyšší požadavek sítě převážit nad tímto základem. Koeficient se nepoužívá k výpočtu místních zásob, produkce ani dovozního podílu. Výkaz zahrnuje i překládané zboží a nedokládá domácí užití.

Kontrolu ročních součtů, dvou rozkladů měsíčního nákladu a zdroje provádí `scripts/opening-transport-traffic.mjs` při sestavení atlasu. Příkaz `node scripts/prepare-work-services-2000.mjs` převede tonáž do regionálních podkladů. Test `HistoricalInfrastructureTests` ověřuje rok, zdroj, tonáž i dolní mez odhadu průchodnosti v regionu SG-01.
