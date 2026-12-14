# Regionální HDP a výchozí výroba v roce 2000

World 2000 využívá [podíly regionálního HDP](../../data/catalogs/regional-output-2000.json) pro 556 regionů v 18 zemích. První český a slovenský pilot zahrnoval 22 krajů. Přibylo 79 regionů z dosavadních dávek pro Německo, Polsko a Japonsko, dalších 323 regionů z [evropských, brazilských a kanadských účtů](../../data/research/inbox/m3-opening-statistics/europe-canada-brazil-regional-output-2000/packet.json), 51 regionů USA a 81 regionů Ruska. Všechny částky se týkají běžných cen.

## Prameny a hranice

| Země | Regionů | Podklad a převod |
| --- | ---: | --- |
| Rusko | 81 | [Regionální hrubý produkt](rusko-2000.md), miliony RUB. Dagestán, Čečensko a ostrov bez účtů si ponechávají původní odhad. |
| Česko, Slovensko | 22 | [Ročenka ČSÚ, tabulka 1-5](https://csu.gov.cz/docs/107508/7cbb9e59-da10-6832-11d8-fd97ab43a9d9/13-810102.pdf?version=1.0#page=40) v milionech Kč a [Eurostat](https://ec.europa.eu/eurostat/databrowser/product/view/nama_10r_3gdp?lang=en) v milionech eur. Nová dávka doplňuje samostatnou kontrolu slovenského celku ve výši 22 368,58 milionu eur. |
| Německo | 16 | [Zemské účty VGRdL](https://www.statistikportal.de/de/veroeffentlichungen/bruttoinlandsprodukt-bruttowertschoepfung-laenderergebnisse) v milionech eur. Součet za spolkové země podle retrospektivní řady činí 2 129 659,995 milionu eur. |
| Polsko | 16 | [Eurostat](https://ec.europa.eu/eurostat/databrowser/product/view/nama_10r_2gdp?lang=en) v milionech PLN. Pro Mazovské vojvodství slouží celé PL9. Jeho části PL91 a PL92 jsou už zahrnuté. [Německá a polská dávka](../../data/research/inbox/m3-opening-statistics/deu-pol-opening-accounts-1999-2001/packet.json) obsahuje i jiné jednotky a ročníky. |
| Japonsko | 47 | [ESRI, souhrnná tabulka 1](https://www.esri.cao.go.jp/jp/sna/data/data_list/kenmin/files/contents/main_h21.html) v milionech jenů. [Oba fiskální roky](../../data/research/inbox/m3-opening-statistics/jpn-prefectural-accounts-1999-2001/packet.json) porovnáváme se součtem 47 prefektur v regionálních účtech. Městské účty se překrývají s prefekturami. |
| Rakousko, Bulharsko, Španělsko, Finsko, Chorvatsko, Litva, Rumunsko, Švédsko, Turecko | 283 | [Eurostat, ročník 2000](https://ec.europa.eu/eurostat/databrowser/product/view/nama_10r_3gdp?lang=en) v milionech eur. Rakouské spolkové země jsou na úrovni NUTS 2. Další státy vycházejí z NUTS 3. Základem jsou zpětně sestavené řady. Změny hranic uvnitř zemí mohou způsobit dílčí odchylky. |
| Brazílie | 27 | [IBGE, Brasil em números 2003](https://www.ibge.gov.br/biblioteca/visualizacao/periodicos/2/bn_2003_v11.pdf), s. 190, tabulka 10.6. Sloupec celkového HDP v milionech BRL zahrnuje 26 států a federální distrikt. Rozdíl mezi součtem regionů a národním číslem je 2 miliony BRL. |
| Kanada | 13 | [Statistics Canada, tabulka 36-10-0222-01](https://www150.statcan.gc.ca/t1/tbl1/en/tv.action?pid=3610022201), výdajová metoda v milionech CAD. Deset provincií a tři teritoria, včetně samostatných údajů pro Nunavut a Severozápadní teritoria. |

U Španělska patří [podle INE](https://www.ine.es/en/daco/daco42/codmun/cod_islas_en.htm) k Baleárám ES531, ES532 a ES533. Las Palmas slučuje ES704, ES705 a ES708. Santa Cruz de Tenerife slučuje ES703, ES706, ES707 a ES709. Město Sofie má kód BG-22, okolní oblast BG-23. Město Záhřeb má kód HR-21, okolní župa HR-01.

## Spojené státy a samostatná ostrovní území

[Záznamy BEA](../../data/research/inbox/m3-opening-statistics/usa-state-and-district-gdp-2000/packet.json) pocházejí z [ročních účtů podle států](https://www.bea.gov/data/gdp/gdp-state). V [archivu SAGDP](https://apps.bea.gov/regional/zip/SAGDP.zip) se pro rok 2000 shodují řádek 3 z tabulky SAGDP1 a řádek 1 ze SAGDP2. Hodnoty jsou v milionech tehdejších USD. V každé z osmi hospodářských oblastí BEA odpovídá součet států zveřejněnému celku v rámci zaokrouhlení.

Součet 50 států a federálního distriktu činí 10 185 036 milionů USD. Národní údaj je 10 250 952 milionů USD. Poznámka k tabulce SAGDP2 připisuje rozdíl 65 916 milionů USD federální činnosti mimo území země. Ve scénáři se zachová součet výchozí výroby těchto 51 regionů a rozdělí se podle jejich doložených podílů. Poměrné rozdělení rozdílu je odhad. Stát Washington (US-WA) má vlastní účet oddělený od Washingtonu, D.C. (US-DC).

Podle [vymezení BEA](https://www.bea.gov/help/faq/1188) jsou Portoriko, Americká Samoa, Guam, Severní Mariany, Menší odlehlé ostrovy USA a Americké Panenské ostrovy mimo tuto statistickou oblast. Jejich původní částky se zachovají a hra u nich neuvádí státní řady BEA jako zdroj regionálního HDP.

## Přepočet a ověření

Po obnovení katalogu doplní Rusko `python3 scripts/prepare-russia-2000.py`. Příkaz `node scripts/prepare-regional-output-2000.mjs` ověřuje jednotku, cenu, rok, územní pokrytí i zdroj každé řady. Součet musí po započtení případné [produkce mimo regiony](https://ec.europa.eu/eurostat/cache/metadata/en/reg_eco10_esms.htm) odpovídat kontrolnímu součtu v mezích zaokrouhlení jednotlivých řádků. V Kanadě je obdobou položka `Outside Canada` ve výši 509 milionů CAD. Regionální podíly počítáme ze součtu známých regionů. Tím se produkce bez přiřazení do regionu rozloží úměrně doloženým hodnotám.

Japonský fiskální rok začíná v dubnu. Odhad kalendářního roku 2000 používá čtvrtinu nominálního produktu fiskálního roku 1999 a tři čtvrtiny roku 2000. Předpokládáme rovnoměrnou výrobu během každého roku. Tokiu tak odpovídá 90 680 652,75 z 520 674 988 milionů jenů.

Při načtení scénáře se výchozí výroba pokrytého území rozdělí v poměru regionálních hodnot. Poslední pokrytý region převezme zbytek po výpočtu v plovoucí čárce. Národní měna a celková výchozí výroba se zachovají. Uložená hra dál používá vlastní výrobní základnu. Test `RegionalGdpSharesPreserveNationalOutputAndReachTheJanuaryAccounts` kontroluje součty, vybrané regionální podíly, zachování samostatných území a účty všech 556 pokrytých regionů po běžném lednovém kroku.
