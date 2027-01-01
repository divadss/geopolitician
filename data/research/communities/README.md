# Regionální složení obyvatelstva kolem roku 2000

Soubor [communities-regions.tsv](../../catalogs/communities-regions.tsv) obsahuje dva oddělené profily pro každý z 3 470 herních regionů. Národní kontroly v [communities-2000.tsv](../../catalogs/communities-2000.tsv) rozlišují 350 jazyků nebo jazykových skupin a 416 národních či místních identit. V obou rozděleních zbývá samostatná kategorie „ostatní“. Nové názvy čerpají z dříve nerozlišeného zbytku. Původní pojmenované podíly za výchozí území zůstávají beze změny. U dodatečných kategorií jde především o zaokrouhlené pracovní odhady pro ostrovy a menší regionální skupiny.

## Jak číst podklady

Poslední dva sloupce výstupní tabulky uvádějí podklady zvlášť pro jazyk a identitu. Kódy lze kombinovat. Udávají dostupnou oporu pro část profilu, nikoli míru jistoty všech buněk. Hráčské rozhraní je nepoužívá.

| Kód | Rozsah a význam |
|---|---|
| L | V 2 978 regionech se podařilo přiřadit aspoň jednu jazykovou oblast. |
| E, G | Ve 3 055 regionech se podařilo přiřadit aspoň jednu oblast osídlení některé skupiny. |
| W | [Místní váhy](weights.tsv) pro celkem 570 regionů. Jde o předpokládané poměry zastoupení, včetně původních regionálních vah. |
| B | Doplňková informace o vzdálenosti od oblasti s většinovým zastoupením dané skupiny. Vliv se vzdáleností klesá. |
| local | Pro jednu z obou dimenzí chybí přímé místní přiřazení. Používají se národní podíly, poloha, hustota osídlení, velikost sídla a dopravní dostupnost. Týká se 198 jazykových a 215 národnostních profilů. |
| single | Jediný region ve výchozím území. Platí souhrnné podíly. |
| remote | [20 odlehlých území](remote.txt) bez použitelného rozdělení trvalého obyvatelstva. Používají se neutrální podíly příslušné země. |

Mapové zdroje poskytly společně alespoň jednu shodu u 3 306 regionů, u 2 727 pro obě dimenze. V některých regionech existuje pouze podklad pro většinovou skupinu. V takovém případě rozdíly mezi jednotlivými menšinami zůstávají méně spolehlivé. Pro malá území s dočasným personálem nebo bez stálého obyvatelstva nelze ze samotné hustoty odvozovat národnost. Příklady poskytují [Norský polární institut pro Bouvetův ostrov](https://npolar.no/en/themes/bouvetoya/), [australský antarktický program pro Macquarie](https://www.antarctica.gov.au/antarctic-operations/stations-and-field-locations/macquarie-island/living/) a [novozélandské ministerstvo ochrany přírody](https://www.doc.govt.nz/subantarctics). Toto doplnění nemění počty obyvatel zadané v původním světě, které jsou na části těchto ostrovů nadsazené.

### Regionální tabulky

[Podklady pro 133 regionů](observations.tsv) zahrnují vybrané ukazatele ze sčítání i odvozené podíly. Pomlčka znamená absenci místního údaje. Rok 2001 je nejbližší dostupný průřez pro rekonstrukci stavu kolem roku 2000. Údaje z těchto tabulek se při běhu hry znovu nenačítají.

| Kód | Počet regionů | Význam hodnot před vyrovnáním |
|---|---:|---|
| cz01 | 14 | [ČSÚ, tabulka 15](https://csu.gov.cz/docs/107508/39cdded5-8080-e59c-0e0e-2a96bd83b295/41140315.pdf) poskytuje národnosti podle krajů. Odhad mateřštin kombinuje počty v krajích s podmíněnými podíly jazyků pro jednotlivé národnosti z [tabulky 12](https://csu.gov.cz/docs/107508/e6be9aa1-09b3-0e9f-712b-4ec6035b69d4/41140312.pdf). Nezjištěné a zbývající národnosti se ve výpočtu sdružují. |
| sk01 | 8 | [Slovenská zpráva Radě Evropy, strany 17–18](https://rm.coe.int/CoERMPublicCommonSearchServices/DisplayDCTMContent?documentId=09000016806d815e#page=17) uvádí počty podle národnosti. U jazyků slouží pouze jako výchozí geografické rozložení příbuzných skupin. Výsledné podíly se vyrovnávají podle samostatných celostátních údajů o mateřštině. |
| us00 | 51 | [US Census 2000, PHC-T-20, tabulka 5](https://www2.census.gov/programs-surveys/decennial/2000/phc/phc-t-20/tab05.pdf) popisuje jazyk doma od pěti let. [Statistical Abstract, tabulky 22 a 23](https://www2.census.gov/library/publications/2002/compendia/statab/122ed/tables/pop.pdf#page=28) poskytují územní rozložení obyvatel mexického původu a původních obyvatel včetně Aljašky. Jde o přibližné ukazatele pro herní kategorie. Původ, používání jazyka doma a osobní identita mají různé definice. |
| ca01 | 13 | [Statistics Canada, Languages in Canada, příloha](https://www150.statcan.gc.ca/n1/pub/96-326-x/96-326-x2001001-eng.pdf) uvádí anglickou a francouzskou mateřštinu. Pro [Nunavut](https://www150.statcan.gc.ca/n1/daily-quotidien/190709/dq190709b-eng.htm) se pracuje přibližně s 85 % Inuitů a 72 % obyvatel s mateřským inuktutem. Kategorie inuktitut zastupuje tuto širší skupinu a zaokrouhlená hodnota je omezena dostupným zbytkem. |
| ua01 | 27 | Rekonstrukce podílů ukrajinské a ruské národnosti a mateřštiny podle [sčítání 2001](https://2001.ukrcensus.gov.ua/d/mono_eng.pdf), [vybraných oblastních údajů](https://archive.ukrweekly.com/wp-content/uploads/The_Ukrainian_Weekly_2003-02.pdf#page=41) a [mapy mateřštiny](https://www.geocurrents.info/wp-content/uploads/2015/04/UkraineSlides.pdf#page=58). Oblastní hodnoty jsou přibližné. |
| in01 | 14 | [Tabulka 4 s údaji indických sčítání](https://pmc.ncbi.nlm.nih.gov/articles/PMC10075153/#Tab4) uvádí hlavní mateřštinu v jednotlivých státech. Ándhrapradéš a Telangána sdílejí vstup pro tehdejší společný stát. |
| an01 | 5 | [Sčítání Nizozemských Antil, strana 22](https://www.cbs.cw/_flysystem/media/tables-h-household-characteristics.pdf#page=22) poskytuje podíly osob podle jazyka domácnosti na Bonaire, Curaçau, Sint Maartenu, Sabě a Sint Eustatiu. |
| hk01 | 1 | [Hongkongské sčítání 2001, str. 52](https://www.censtatd.gov.hk/en/data/stat_report/product/B1120106/att/B11200182001XXXXB0100.pdf#page=52) uvádí 89,2 % obyvatel s kantonštinou jako běžně užívaným jazykem. |

### Geografické zdroje a zpracování

- Jazykovou vrstvu poskytli Asher a Moseley (eds.), *Atlas of the World's Languages*, 2. vydání, 2007, v digitalizaci [Glottography Consortium, v2.0](https://doi.org/10.5281/zenodo.18613195) pod licencí [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Používají se současné mapy této edice. Odvozená data spojují některé variety a převádějí plošné oblasti na regionální váhy.
- Národnostní vrstva vychází z [GeoEPR 2021](https://icr.ethz.ch/data/epr/geoepr/2021.html) s výběrem intervalů zahrnujících rok 2000. Wucherpfennig a kol. (2011), *Politically Relevant Ethnic Groups across Space and Time*, a Vogt a kol. (2015), *Integrating Data on Ethnicity, Geography, and Conflict*. Soubor upřednostňuje politicky relevantní skupiny.
- Starší doplňující podklad tvoří [GREG](https://icr.ethz.ch/data/greg/), Weidmann, Rød a Cederman (2010), *Representing Ethnic Groups in Space*, Journal of Peace Research 47(4), 491–499. Jeho starší hranice osídlení mají sníženou váhu.

[Geografický skript](../../../scripts/community-atlas.py) protíná polygony se skutečnými hranicemi hry. Pro dílčí skóre má plošný překryv v zeměpisných souřadnicích váhu 70 % a přítomnost referenčního bodu regionu 30 %. Pokud bod leží mimo polygon, používá se vnitřní bod. Výsledek neměří počet osob. [Převodník názvů](atlas-groups.tsv) spojuje varianty názvů uvnitř jazykové nebo národnostní vrstvy. Překryvy map různých skupin jsou přípustné.

[Příprava profilů](../../../scripts/prepare-communities.py) z těchto hodnot vytváří relativní váhy. Místní váhy pro konkrétní skupinu mají v daném území přednost před atlasem, regionální tabulky před oběma. Dílčí údaje zůstanou pevné, pokud podklady pokrývají méně než 85 % obyvatel výchozího území a nevyčerpají 99,5 % celkového počtu skupiny. Při úplných regionálních řadách se nejprve vyrovnají známé podíly a souhrnný zbytek. Následuje rozdělení zbytku mezi ostatní skupiny. Každá fáze střídá vyrovnání řádků a sloupců podle počtu obyvatel. Tím lze zachovat jak regionální součty, tak celostátní podíly. Výpočet čísel uchovává více desetinných míst kvůli malým skupinám, jejich skutečná přesnost je nižší.

## Opakování výpočtu

Z kořene repozitáře lze bez dalších knihoven ověřit dodanou tabulku příkazem `python3 scripts/test-communities.py`. Pro nové sestavení jsou potřeba Python, pyshp 3.2.1, Shapely 2.2.0 a čtyři soubory s podklady. Spouští se jen při přípravě dat.

```bash
mkdir -p .local/community-atlas
folder=.local/community-atlas
curl -fL https://icr.ethz.ch/data/epr/geoepr/GeoEPR-2021.zip -o "$folder/geo.zip"
curl -fL https://icr.ethz.ch/data/greg/GREG.zip -o "$folder/greg.zip"
base=https://raw.githubusercontent.com/Glottography/asher2007world/v2.0/cldf/contemporary
curl -fL "$base/languages.csv" -o "$folder/languages.csv"
curl -fL "$base/features.geojson" -o "$folder/features.geojson"
python3 scripts/community-atlas.py "$folder" > "$folder/overlap.tsv"
python3 scripts/prepare-communities.py "$folder/overlap.tsv" --check
python3 scripts/test-communities.py
```

Při změně podkladů přepočítej katalog bez přepínače `--check`. Vstupy použité pro tuto verzi lze porovnat pomocí SHA-256.

```text
68cd06686cf910e544e990cf82c83513cfb03e27cb80b36a7720484901b1c023  geo.zip
6423624f603e34d4bc52d39698ecc18d9fca9b55d3aa46c4490c6af47f7089e7  greg.zip
da3132a01453621576dc4c17e2f7345e71d9f363f0ac5ae4f56b52e8001893d8  languages.csv
84af615ffda56da1f5d754f73a6f5db4e42e46bc36dff5245bb2382724b96fa7  features.geojson
```
