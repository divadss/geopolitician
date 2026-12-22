# Kalibrace světa od roku 2000

Porovnání vychází z verze `6046a05` a nové simulace. Obě běží v historickém režimu se semenem 2000 a používají pro vyhodnocení stejná data. Každá z 198 výchozích správ má v mediánu stejnou váhu. Chybějící údaje do něj nevstupují. Počet dostupných zemí se mezi roky liší, zejména u elektřiny a obchodu v roce 2025. Proto uvádíme i rok 2024. V historickém režimu model využívá některé pozorované veličiny, například porodnost. Takové srovnání měří shodu se známým vývojem, jeho vypovídací schopnost pro budoucnost je omezená.

## Změny v simulaci

- **Rezervy a kurz.** Při nedostatečném krytí dovozu se část devizových příjmů směňuje do rezerv. Měsíční nákup tímto kanálem omezují příjmy, důvěryhodnost, pohyb kapitálu a chybějící krytí. U otevřených finančních trhů se postupně zvyšuje dostupnost obchodního financování, které může pokrýt část schodku. Nákup má protistranu ve finančním účtu. Centrální banky při běžném tlaku šetří poslední rezervy. Při panice je mohou vyčerpat. Společná měna a vyspělé ekonomiky s vlastním režimem intervencí nemají další samostatný cíl krytí dovozu. U vázaných měn se vedle okamžité krize posuzuje i déle trvající tlak při odlivu kapitálu. Po opuštění parity může nízké krytí urychlit oslabení kurzu.
- **Veřejné finance.** Po úvodních pěti letech vláda podle salda poslední uzávěrky, dluhu, přístupu k úvěru a priorit upravuje dodatečné výdaje. Příjemci jsou domácnosti a veřejné služby. Rozpočtová pravidla dál účtují skutečnou spotřebu, transfery, obsluhu dluhu a nedoplatky. Při nedoplatcích nebo finanční tísni se příděl snižuje. Horní mez růstu kapacity veřejných služeb chrání reálný produkt při hyperinflaci. Dluh může i nadále klesnout na nulu.
- **Produkt a zaměstnanost.** Při vysokých investicích a slabém předchozím růstu se zmenšuje překryv počátečního růstu poptávky s výnosy nového kapitálu. Později s rostoucím příjmem slábne počáteční investiční impuls. V chudších ekonomikách nové pracovníky částečně zaměstnají i méně kapitálově náročná odvětví. Tento efekt je menší u vývozců surovin. Dodatečný nábor omezují recese, nedostatek energie a finanční potíže.
- **Zahraniční obchod.** Opakované dodávky umožňují rozšiřovat dosud nespecializovanou část obchodu. Záleží na velikosti trhu, investicích, izolaci, dosavadním zapojení do obchodu a dostupných dodavatelích. Dříve zohledněná liberalizace má menší dodatečný účinek.
- **Obyvatelstvo.** Po skončení dostupných pozorování se v zemích s nižší úmrtností a prostorem pro pokles porodnosti postupně zmenšuje obvyklá velikost rodiny. Po roce 2025 roste váha aktuálního počtu lidí v rodičovském věku a věkové skladby zemřelých. Kontrola každý rok ověřuje, že změna světové populace odpovídá narozeným po odečtení běžných a konfliktních úmrtí.
- **Potraviny a elektřina.** Zemědělství může při populačním tlaku postupně zvýšit výnos na využívané půdě. Rozhodují investice, dostupné vstupy, technologie a místní stres. U málo elektrifikovaných zemí dál roste spotřeba domácností a průmyslu. Přetrvávající výpadky urychlují rozšiřování sítě. Skutečná výroba zůstává omezená zdroji a kapacitou.

Koeficienty těchto mechanismů jsou modelové odhady. Kontrolní tabulky se do herního stavu nenačítají.

## Historické podklady

[Základní panel](world-reference.csv) používá World Development Indicators a Our World in Data podle [metodiky původního auditu](world-planning.md). [Doplněk](world-supplement.csv) obsahuje 5 293 pozorování. Prázdné položky zůstávají bez hodnoty. U růstu HDP se vždy porovnávají dva roky ve stejné řadě stálých cen.

| Obsah | Počet | Postup |
| --- | ---: | --- |
| Dluh v % HDP | 4 584 | [MMF WEO, GGXWDG_NGDP](https://www.imf.org/external/datamapper/api/v1/GGXWDG_NGDP) do roku 2024. Hrubý dluh veřejných institucí je širší než herní dluh vlády. |
| Populace | 96 | [OSN WPP 2024](https://population.un.org/wpp/assets/Excel%20Files/1_Indicator%20(Standard)/CSV_FILES/WPP2024_Demographic_Indicators_Medium.csv.gz), stav k 1. červenci v tisících osob, přepočtený na osoby. COK, NIU, TWN a VAT do roku 2023. SAH má jiné územní vymezení. |
| Kumulativní růst reálného HDP | 125 | [UNSD](https://unstats.un.org/unsd/amaapi/api/file/6) pro COK, DJI, PRK a KOS. Pro TWN složený růst [WEO, NGDP_RPCH](https://www.imf.org/external/datamapper/api/v1/NGDP_RPCH). Základ 2000, poslední rok 2024. |
| Inflace a nezaměstnanost | 361 a 127 | [Dříve ověřené mezery](overeni-referenci-2000.md), dále WEO [PCPIPCH](https://www.imf.org/external/datamapper/api/v1/PCPIPCH) a [LUR](https://www.imf.org/external/datamapper/api/v1/LUR) do roku 2024. Národní definice nezaměstnanosti nejsou plně srovnatelné. |

WEO i OSN u části zemí používají odhady. Údaje z projekční části WPP se do historických odchylek nezapočítávají. Pro orientaci má střední varianta WPP v polovině roku 2099 asi 10,19 miliardy lidí. Simulace používá stav na konci roku a odlišné územní vymezení.

### Reprodukce

Na běžnou kontrolu stačí verzované soubory CSV. Pro nový import doplňku je potřeba Python s openpyxl, adresář s výše odkazovanými soubory pod názvy `wpp.gz`, `un6.xlsx`, `tw.json` (NGDP_RPCH), `imf-job.json` (LUR), `imf-cpi.json` (PCPIPCH) a samostatný soubor `debt.json` (GGXWDG_NGDP). Novější revize mezinárodních řad mohou změnit výsledky.

```sh
python scripts/world-supplement.py inputs inputs/debt.json
python scripts/test-world-validation.py
dotnet build src/WorldSim.Cli -c Release
python scripts/world-validation.py --years 5 --out .local/short --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 100 --out .local/century --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --years 26 --mode free --seed 2026 --out .local/free
```

## Výsledky kontroly

Tabulky ukazují medián absolutní chyby. Nižší hodnota znamená přesnější shodu. Procentní body měří rozdíl dvou procentních údajů. Ostatní sloupce chyb jsou relativní vůči historické hodnotě.

### Rok 2025

| Ukazatel | Správ | Před | Po | Jednotka |
| --- | ---: | ---: | ---: | --- |
| Devizové rezervy | 128 | 90,14 | 71,97 | % |
| Dovoz | 134 | 48,56 | 36,63 | % |
| Vývoz | 134 | 53,05 | 46,59 | % |
| Kumulativní růst reálného HDP | 179 | 53,22 | 52,35 | p. b. |
| Populace | 193 | 7,00 | 5,60 | % |
| Výroba elektřiny | 89 | 24,40 | 22,00 | % |
| Nezaměstnanost | 173 | 3,14 | 2,47 | p. b. |
| Kurz vůči USD | 160 | 26,13 | 25,22 | % |
| Inflace | 166 | 1,78 | 1,79 | p. b. |

### Rok 2024

| Ukazatel | Správ | Před | Po | Jednotka |
| --- | ---: | ---: | ---: | --- |
| Devizové rezervy | 159 | 92,22 | 70,99 | % |
| Veřejný dluh vůči HDP | 186 | 37,45 | 21,56 | p. b. |
| Dovoz | 162 | 45,01 | 36,61 | % |
| Vývoz | 162 | 49,10 | 46,21 | % |
| Kumulativní růst reálného HDP | 190 | 47,96 | 51,46 | p. b. |
| Populace | 193 | 6,53 | 5,40 | % |
| Výroba elektřiny | 180 | 32,60 | 24,65 | % |
| Nezaměstnanost | 181 | 3,24 | 2,55 | p. b. |
| Kurz vůči USD | 164 | 29,27 | 27,12 | % |
| Inflace | 189 | 1,56 | 1,57 | p. b. |

### Rok 2004

| Ukazatel | Správ | Před | Po | Jednotka |
| --- | ---: | ---: | ---: | --- |
| Devizové rezervy | 168 | 67,27 | 55,55 | % |
| Veřejný dluh vůči HDP | 179 | 12,83 | 13,16 | p. b. |
| Dovoz | 159 | 18,61 | 19,02 | % |
| Vývoz | 159 | 20,18 | 18,58 | % |
| Kumulativní růst reálného HDP | 194 | 4,89 | 4,85 | p. b. |
| Populace | 197 | 0,99 | 0,98 | % |
| Výroba elektřiny | 187 | 9,09 | 9,13 | % |
| Nezaměstnanost | 182 | 1,11 | 1,13 | p. b. |
| Kurz vůči USD | 175 | 22,36 | 19,85 | % |
| Inflace | 190 | 1,00 | 0,97 | p. b. |

### Dlouhodobý vývoj

Roky po skončení historického panelu slouží ke kontrole stability. Údaje v každé dvojici jsou za původní a upravenou simulaci. Podíl chybějících potravin vyjadřuje neuspokojenou poptávku v objemových jednotkách. Z něj nelze přímo vyčíst podíl podvyživených lidí.

| Rok | Obyvatel v mld. | Medián dluhu v % HDP | Nedostatek potravin v % | Správ bez rezerv |
| --- | ---: | ---: | ---: | ---: |
| 2004 | 6,58 → 6,58 | 44,23 → 43,98 | 0,22 → 0,22 | 29 → 27 |
| 2025 | 8,57 → 8,31 | 19,51 → 40,11 | 0,11 → 0,07 | 25 → 20 |
| 2049 | 10,30 → 9,44 | 2,83 → 54,53 | 2,16 → 0,31 | 33 → 24 |
| 2074 | 11,39 → 9,67 | 0,00 → 62,87 | 7,56 → 2,37 | 30 → 26 |
| 2099 | 11,92 → 9,34 | 0,00 → 68,02 | 10,35 → 4,47 | 27 → 24 |

### Příklady rozdílů mezi zeměmi v roce 2025

Znaménko ukazuje směr odchylky. Kladné hodnoty znamenají, že simulace ukazatel nadhodnocuje. Pomlčka označuje chybějící srovnání.

| Země | Populace v % | Růst HDP v p. b. | Výroba elektřiny v % | Rezervy v % |
| --- | ---: | ---: | ---: | ---: |
| Česko | -3,8 → -3,8 | 104,7 → 69,7 | 15,6 → 8,0 | -69,0 → -72,9 |
| USA | 3,0 → 1,3 | 5,4 → 1,2 | 2,0 → -1,4 | 179,5 → 187,1 |
| Čína | 5,6 → 4,0 | -107,2 → -141,1 | -73,3 → -46,5 | -37,0 → -36,0 |
| Indie | 9,6 → 3,2 | -100,4 → -90,1 | -41,3 → -6,9 | 17,4 → 31,3 |
| Uganda | -2,0 → -1,5 | -208,4 → -152,5 | – | – |
| JAR | -4,1 → -6,2 | 12,0 → 14,5 | 19,9 → 19,1 | -88,9 → 2,7 |
| Fidži | 20,7 → 11,3 | 31,4 → 33,6 | – | -92,5 → -15,7 |
| Palau | 17,7 → 16,0 | -6,3 → -7,3 | – | – |
| Bahrajn | 21,6 → 18,3 | -184,5 → -180,3 | – | -99,9 → -64,1 |

### Volný běh

Při vypnutí následných historických řad a změně semene na 2026 má svět na konci roku 2025 8,49 miliardy obyvatel. Medián dluhu činí 42,75 % HDP a neuspokojená poptávka po potravinách 0,04 %. Medián absolutní chyby populace je 10,06 %. Současně se mění režim i semeno, takže z rozdílu nelze oddělit vliv náhody.

### Kde se model zhoršil

[Kontrolní tabulka](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-comparison.csv) uvádí původní i nové roční chyby se stejným pokrytím a původním výpočtem tolerance. Při kontrole oproti předchozí verzi prošly všechny jednotlivé země za rok 2004. U kurzů v roce 2019 se medián chyby zvýšil z 20,52 na 23,95 %, nad původní mez 23,07 %. Tento výsledek je ponechán jako známé zhoršení. Průměr ročních mediánů kurzů klesl z 24,05 na 22,59 % a v 17 z 26 let se výsledek zlepšil. Snímky pro další kontroly zachycují celý nový běh včetně tohoto zhoršení. Tolerance se nezměnily.

U růstu HDP se průměr ročních mediánů chyb zhoršil z 23,59 na 24,52 procentního bodu. U inflace se zvýšil z 2,26 na 2,29 procentního bodu. Česko dál roste příliš rychle a Čína i Uganda příliš pomalu. V roce 2025 zůstává nejslabším ukazatelem velikost devizových rezerv. Účetní správnost scénáře sama o sobě nezaručuje přesnost vývoje jednotlivých zemí.

### Kontroly

V první variantě dodatečných výdajů zvyšovala hyperinflace i vykázané reálné služby v Zimbabwe. V další variantě po rozpadu pevného kurzu Bahrajnu přetrvávalo každý měsíc další krizové oslabení. Model nyní tlumí krizovou přirážku podle odchylky reálného kurzu. Audit dluhopisů samostatně vypisuje odklad splátek a nesoulad jednotlivých splatností. Kontrola odkladu počítá kurzové přecenění ve stejném pořadí operací jako pokladna. V reprodukci k 1. lednu 2036 se u částky 950 milionů lišily oba postupy o jednu jednotku posledního platného místa v binárním zápisu.

Stoletý běh dokončil 1 200 uzávěrek bez porušení bilancí. Proběhl již s konečným modelem a ještě s původním pořadím výpočtu horní meze odkladu. Samostatný běh do roku 2025 s upravenou kontrolou má totožné roční výsledky a stejný soubor chyb jednotlivých zemí. Stejné výsledky prvních pěti let ověřila také krátká kontrola. V Bahrajnu byl v roce 2035 průměrný kurz 0,43 jednotky za dolar. V chybné meziverzi to bylo přes 172 milionů.

Samostatná kontrola mimořádných změn označila rok 2047 ve Venezuele. Reálný produkt meziročně klesl o 50,9 %, vývoz z 227,8 na 9,8 miliardy USD a dluh vzrostl z 29 na 59 % HDP. Roční data dokládají souběh těchto změn. Bez měsíčního rozkladu nelze potvrdit, že intenzita propadu odpovídá ekonomické příčině. Na konci století má 27 vlád nedoplatky a v posledním roce proběhlo 20 vstupů do platební neschopnosti. U četnosti opakovaných selhání je zapotřebí další kontrola.

Populace dosáhla maxima v roce 2071 při 9,68 miliardy obyvatel. V roce 2099 se narodilo 116,15 milionu lidí, běžnou příčinou zemřelo 134,88 milionu a v konfliktech 636 lidí. Celkový úbytek byl 18 731 174 obyvatel. Výsledek je přibližně 0,85 miliardy pod střední projekcí OSN. Původní běh byl přibližně 1,73 miliardy nad ní.
