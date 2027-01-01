# Seismické ohrožení ve World 2000

Pro náhodnou událost `major_quake` splňuje geografickou podmínku **1 260 z 3 470 regionů**. Zemětřesení zaznamenaná před zahájením scénáře a dobová mapa dlouhodobého ohrožení se doplňují. Použití společné množiny brání druhému losování v témže regionu.

| Podklad | Regionů |
| --- | ---: |
| Pouze předchozí otřesy podle USGS | 539 |
| Pouze vysoké ohrožení podle GSHAP | 81 |
| Oba podklady | 640 |
| Ani jedna podmínka | 2 210 |

[Katalog USGS ComCat](https://earthquake.usgs.gov/fdsnws/event/1/query?format=csv&starttime=1970-01-01&endtime=2000-01-01&minmagnitude=6.5&eventtype=earthquake) zahrnuje 1 234 otřesů s magnitudem alespoň 6,5 z let 1970–1999. Hra uvažuje epicentra do 300 km od referenčního bodu regionu. Toto kritérium splňuje 1 179 regionů.

## Dobová mapa a výběr bodu

[Giardini, Grünthal, Shedlock a Zhang (1999), The GSHAP Global Seismic Hazard Map](https://www.annalsofgeophysics.eu/index.php/annals/article/view/3784) popisují špičkové zrychlení podloží, které má 10% pravděpodobnost překročení během 50 let. [GFZ](https://www.gfz.de/en/section/seismic-hazard-and-risk-dynamics/data-products-services/gshap-map-online-service) a [doprovodná zpráva](https://static.seismo.ethz.ch/GSHAP/global/global.html) vysvětlují referenční podloží a období návratu přibližně 475 let. Tato pravděpodobnost se vztahuje k překročení konkrétní hodnoty zrychlení. Herní četnost události se z ní neodvozuje.

[Číselná síť ETH Zürich](https://static.seismo.ethz.ch/GSHAP/gshpub.zip) obsahuje v souboru `GSHPUB.DAT` celkem 3 601 × 1 491 uzlů s krokem 0,1° v obou osách. Zpráva uvádí pro výslednou grafickou mapu krok 0,0833°. Import kontroluje souřadnice přímo v číselném souboru. Začíná na 167° západní délky a končí na 193° východní délky. U 16 herních bodů západně od začátku sítě se k délce přičte 360°. Každému místu se přiřadí nejbližší uzel podle zeměpisných souřadnic. Při shodné vzdálenosti se použije vyšší souřadnice.

Pro **3 429 regionů** existuje číselný odhad, z toho v 39 uzlech výslovná nula. U zbývajících 41 uvádí síť `NaN`. Tyto oblasti se rozhodují pouze podle dřívějších otřesů. Způsobilost podle mapy vyžaduje zrychlení nad 2,4 m/s² podle [klasifikace Umweltbundesamt, obr. 3-5](https://www.umweltbundesamt.de/system/files/medien/479/publikationen/texte_146-2022_evaluation_of_the_environmental_hazard_potentials_involved_in_the_extraction_of_abiotic_primary_raw_materials_-_a_method_for_a_site-related_approach.pdf#page=41). Toto kritérium splňuje 721 bodů. Výběr tohoto prahu pro hru je odhad.

Například Wellington má v mapě 4,4871 m/s² a Hatay 5,5747 m/s². Obě oblasti doplnila mapa. V Kalifornii má bod hodnotu 1,13032 m/s² a u Azor údaj chybí, v obou případech zůstává podkladem USGS. V Tokiu se oba podklady překrývají.

## Meze a kontrola

Jediný bod může minout ohrožená sídla zvláště na ostrovech a ve velkých regionech. Hra nerozlišuje místní geologii a stav jednotlivých budov. [Společný model pohrom](disasters.md) samostatně vybírá sílu otřesu a odolnost regionu. Katalogová sazba níže se vztahuje pouze k události `major_quake`. V [katalogu událostí](../../data/catalogs/events.cs.json) zůstávají zvlášť základní roční pravděpodobnost 0,15 % a použitá herní sazba 0,027 % pro způsobilý region. Při uzávěrce se roční sazba přepočítá na měsíční. Obě sazby i rozsah následků jsou modelové.

[Zdrojová data](../../data/research/inbox/m5-seismic-exposure/gshap-1999-peak-ground-acceleration/packet.json) mají u každého bodu číslo řádku v archivním souboru. Příkaz `python scripts/prepare-seismic-hazard-2000.py` zkontroluje přiřazení a znovu vytvoří [katalog](../../data/catalogs/seismic-hazard-1999.json). Parametr `--grid cesta/gshpub.zip` ověří otisk původního archivu a zopakuje také výběr uzlů. Testy kontrolují běžnou uzávěrku a oddělený běh, ve kterém má pouze testovaná událost jistý výskyt. Ten ověřuje způsobilost i při překryvu pramenů.
