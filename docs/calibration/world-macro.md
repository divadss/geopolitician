# Kalibrace dluhu, růstu a rezerv ve World 2000

Srovnání navazuje na [předchozí úpravy vývoje států](world-ensemble.md). V obou verzích startuje 198 správ se stejnými historickými vstupy. Změny využívají údaje známé v daném měsíci. Uvedené koeficienty jsou modelové odhady společné pro skupiny ekonomik. Žádná země nedostává cílovou hodnotu z konce kontrolního období.

## Rozpočty

Původní pravidlo pro nízký dluh omezovalo schodek na 2 % stávajícího dluhu ročně. Rychle rostoucí ekonomika tak mohla omezovat výdaje i při stabilním financování. Po první roční uzávěrce vláda zohledňuje, jaký schodek by při posledním tempu nominálního růstu udržel poměr dluhu k HDP. Pro zemědělské, surovinové a ostrovní ekonomiky zůstává kvůli kolísání příjmů původní opatrnější pravidlo.

- Při výpočtu růstu se započítá reálné tempo od −3 do 6,5 % a inflace od 0 do 4 %. Při poklesu nominálního produktu nevzniká nový prostor pro schodek.
- Pro kladné nominální tempo `g` a podíl dluhu na HDP `d` je stabilizační saldo `−min(d, 0.60) × g / (1 + g)`. Jeho váha v cíli je nejvýše 45 %. Váha klesá s úvěrovou tísní a při zadlužení mezi 40 a 95 % HDP. Schodek v tomto cíli omezuje 14 % příjmů a stav financování. Při prodlení nebo platební neschopnosti nemá vláda cílit na schodek.
- Po pěti letech mohou dodatečné prostředky na služby a dávky růst s příjmy a investicemi. Tento přírůstek klesá se zadlužením a při 75 % HDP mizí. Rozpočet nadále zohledňuje dostupný úvěr, splatné závazky a skutečné platby. Cílové saldo se může lišit od výsledku hospodaření.

## Devizové rezervy

Země se společnou měnou dříve mohly každá samostatně vyčerpat rezervy na obranu stejného kurzu. Například v pěti ze šesti sledovaných zemí východokaribského dolaru byly v roce 2004 rezervy téměř vyčerpané. Nyní se zůstatek vyrovná na finančním účtu. Model zatím nevede samostatnou společnou centrální banku. Národní podíly rezerv tak mohou dlouho zůstat nominálně stejné.

Při přechodu na euro lze v den převodu přesunout do portfolia nejvýše 70 % rezerv a pouze část nad 1,5 měsíce dovozu. Prodej rezerv a protisměrný pohyb v portfoliu mají stejnou hodnotu. Pokud chybí uzavřený rok dovozu, použije se aktuální měsíc.

U samostatných měn se po úvodním pětiletém období postupně zvyšuje váha dovozu za poslední uzavřený rok až na 65 % po dalších osmi letech. Krátký výpadek dovozu proto sníží cílové krytí méně. Doplnění rezerv omezují příjmy v cizí měně, přístup k financování a důvěra. U volnějších kurzů se při běžném deficitu zpomalí prodej rezerv. Pevný kurz či prudký odliv kapitálu mohou zásobu nadále vyčerpat.

## Produktivita

Po úvodním období závisí dodatečný výnos investic na zaměstnanosti, dostupnosti výrobních vstupů a energie a schopnosti osvojit si technologie. Při plném využití kapacit je výchozí roční sazba 1,4 % pro industrializující se ekonomiky a 1 % pro surovinové. U vyspělých ekonomik se od 0,8 % odečítá již započtený výnos inovací financovaných rizikovým kapitálem. Ve smíšených a ostrovních ekonomikách snižuje potřeba obnovy zařízení příspěvek k růstu až o 0,4 procentního bodu. Jde o dílčí vliv na produktivitu, samotný růst HDP závisí i na zbytku ekonomiky.

## Kontrola výsledků

Chybu měříme mediánem absolutních odchylek zemí s dostupným údajem. Menší číslo znamená lepší shodu. U růstu jde o změnu reálného HDP od roku 2000, u zadlužení o poměr dluhu k HDP. Obojí se porovnává v procentních bodech. U rezerv se porovnává relativní odchylka zásoby v USD. Srovnatelnost dluhu omezuje odlišné vymezení centrální vlády a celého veřejného sektoru. Historické údaje pro dluh končí v roce 2024.

### Pětiletá kontrola

Každá dvojice ve sloupci zachycuje předchozí a upravenou simulaci se stejnou posloupností náhodných vstupů. Změny produktivity se projeví až po tomto období.

| Chyba v roce 2004 | Semeno 2000 | Semeno 42 | Semeno 2026 |
| --- | ---: | ---: | ---: |
| Dluh (p. b.) | 13,44 → 11,61 | 13,61 → 11,28 | 13,32 → 12,43 |
| Rezervy (%) | 51,61 → 49,02 | 53,04 → 48,65 | 52,24 → 49,39 |
| Růst (p. b.) | 5,21 → 5,38 | 6,30 → 6,36 | 5,06 → 5,60 |
| Populace (%) | 0,98 → 0,97 | 0,98 → 0,96 | 0,97 → 0,96 |

Ve třech bězích se opakuje podhodnocení rezerv zemědělských ekonomik a nadhodnocení u surovinových. Dluh zůstává v úvodních letech příliš nízký v industrializujících se, ostrovních a smíšených ekonomikách. Porovnání více běhů pokrývá jen prvních pět let.

### Historická kontrola let 2000–2025

V dlouhém běhu se semenem 2000 se proti předchozí verzi snížila chyba dluhu ve 23 z 25 srovnatelných let, rezerv ve 22 z 26 a růstu v 17 z 26. Časové řady včetně počtu pozorování obsahuje [porovnání všech ročních výsledků](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-macro-comparison.csv). Záporná změna znamená nižší chybu. Při výběru varianty jsme ověřovali celé období a zachovali existující limity i kontrolu odchylek jednotlivých zemí v roce 2004. Výsledky popisují kalibrační období. Přesnost mimo něj zatím ověřená není.

| Ukazatel | Rok | Zemí s údaji | Původní chyba | Nová chyba |
| --- | ---: | ---: | ---: | ---: |
| Dluh (p. b.) | 2024 | 186 | 21,71 | 19,60 |
| Růst (p. b.) | 2024 | 190 | 53,51 | 47,78 |
| Rezervy (%) | 2024 | 159 | 68,22 | 64,38 |
| Růst (p. b.) | 2025 | 179 | 54,38 | 48,82 |
| Rezervy (%) | 2025 | 128 | 68,30 | 67,36 |
| Dovoz (%) | 2025 | 134 | 34,42 | 39,13 |
| Výroba elektřiny (%) | 2025 | 89 | 19,20 | 20,37 |
| Populace (%) | 2025 | 193 | 5,67 | 5,74 |

Světová populace v roce 2025 vzrostla o 75 920 916 osob. Bilance souhlasí se 142 444 112 narozeními, 66 522 931 běžnými úmrtími a 265 úmrtími v konfliktech. Při porovnávání jednotlivých let se mění počet dostupných historických údajů, výrazně zejména u elektřiny a rezerv.

**Zbývající odchylky.** V letech 2006–2025 se u rezerv v 2 088 srovnatelných dvojicích země a roku chyba snížila a v 993 vzrostla. U největších odchylek se výsledek zhoršil. Devadesátý percentil absolutní relativní chyby stoupl ze 108,0 % na 115,3 %. V roce 2024 české rezervy v modelu odpovídají jen 0,4 měsíce dovozu proti 7,8 měsíce v historických řadách. V USA vychází dluh na 54,0 % HDP proti 122,3 %, v Číně na 23,2 % proti 90,5 %. Kumulativní růst Ugandy je o 129,6 bodu nižší než v historii. U Palau činí rozdíl 15,2 bodu stejným směrem, pro rezervy chybí srovnání. Tyto rozdíly vyžadují další kontrolu struktury veřejných financí, měnového režimu a zahraničního obchodu.

## Reprodukce

Z kořene repozitáře spusťte následující příkazy. Historické vstupy tvoří [základní řady](world-reference.csv) a [doplněné řady](world-supplement.csv). Kontrolní soubory jsou oddělené od porovnání s bezprostředně předchozí verzí.

```sh
dotnet build src/WorldSim.Cli -c Release
python scripts/world-ensemble.py --years 5 --seeds 2000 42 2026 --out .local/macro-seeds
python scripts/world-validation.py --years 5 --out .local/macro-short --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 26 --out .local/macro-history --baseline docs/calibration/world-results-2025.csv
```
