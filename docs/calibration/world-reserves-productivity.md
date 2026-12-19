# Devizové rezervy a produktivita práce ve World 2000

Na tento rozbor navazuje [kalibrace zemědělských ekonomik a vývozců surovin](world-agrarian-exporters.md).

Výchozí stav je commit `a03e523` po [regionální kalibraci](regional-economy-2000.md). Porovnání používá stejné historické reference, země, délku simulace a semeno v obou verzích. Hra při rozhodování nečte výsledky z kontrolních řad.

## Co měříme

- Devizové rezervy měříme na konci roku v milionech běžných dolarů. Ukazatel [World Bank FI.RES.XGLD.CD](https://data.worldbank.org/indicator/FI.RES.XGLD.CD) nezahrnuje zlato. Samostatně vedené investice státních fondů do tohoto stavu nepřičítáme.
- Produktivitu počítáme jako reálný HDP na zaměstnanou osobu. Změnu proti roku 2000 porovnáváme s [historickým indexem každé země](world-living.md). Rozdíly v množství práce na zaměstnanou osobu se tedy mohou promítnout do výsledku.
- [Roční srovnání](world-reserves-productivity-comparison.csv) uvádí medián absolutní procentní chyby a medián chyby se znaménkem. Záporná chyba znamená nižší výsledek simulace oproti referenci. Počty zlepšení a zhoršení porovnávají absolutní chybu za stejnou zemi v témže roce s tolerancí 10⁻⁸ procentního bodu. V obou verzích porovnáváme jen společné záznamy.

## Devizové účty

Ve [výpočtu zahraničních účtů](../../src/WorldSim.Simulation/EconomicFinance.cs) se provedený nákup zahraničních aktiv státním fondem promítá do poptávky po devizách v kurzu použitelném pro vypořádání rozpočtu. Prodej má opačné znaménko. Výnos reinvestovaný v zahraničí nevyvolá další směnu. Čistý nákup patří do portfolia a do platební bilance vstupuje jednou. Členové měnové unie nadále nemohou samostatně intervenovat.

Provozní potřeba deviz zohledňuje dovoz v posledním uzavřeném roce. Váha tohoto průměru postupně roste ze 40 % na 65 %. Před uzavřením celého roku je podkladem aktuální a předchozí měsíc. Před plným zapojením do finančních trhů lze využít část obchodního úvěru podle dostupného krytí dovozu. U nového úvěrového kanálu krytí do dvou měsíců nestačí, od 3,5 měsíce dosahuje přístup nejvýše 85 % a dále závisí na nedostatku rezerv, důvěře a dostupnosti financování. Základ úvěru nepřesáhne schodek, čtvrtinu dovozu ani polovinu devizových příjmů. Ekonomiky s vlastním modelem řízeného přílivu kapitálu tento dodatečný počáteční přístup nemají.

Po prvních pěti letech začíná cílové krytí zohledňovat i splátky dolarové jistiny v příštích dvanácti měsících. Z rozvrhu splatnosti vezmeme podíl dluhu splatný do roka a použijeme ho na dolarovou jistinu. Předpokládáme stejné rozložení splatností napříč měnami, protože účetnictví uvádí splatnost souhrnně. Váha tohoto rizika roste s finanční integrací po dobu osmi let a příspěvek má strop tři měsíce dovozu. U měnových unií tento národní požadavek nevzniká. Samotné budoucí splátky nemění příjmy ani stav rezerv.

U vyspělých ekonomik s plovoucí měnou se potřebná likvidita s rozvojem trhu odvozuje také od obratu dovozu a zahraniční poptávky po vlastní měně. V ekonomikách silně závislých na vývozu uhlovodíků s více než 30% podílem zahraničních smluvních pracovníků může po pokrytí 4,5 měsíce dovozu a rezervy na splátky směřovat až 96 % zbývajícího čistého přílivu do soukromých zahraničních portfolií. Horní mez vychází z obchodního přebytku. Tyto podíly jsou parametry modelu.

## Produktivita práce

[Simulace](../../src/WorldSim.Simulation/WorldEngine.Development.cs) i roční audit používají stejný součet zaměstnaných v průmyslu, službách a ozbrojených silách. Podrobnější odvětví jsou součástí základních účtů. Při výpočtu produktivity za dvanáct měsíců se ke stejnému období vztahuje i průměr pracovníků. Při načtení staršího stavu bez počtů pracovníků použijeme u chybějících měsíců aktuální počet. Tento přechod končí po dvanácti nových uzávěrkách.

V [prvních pěti letech](../../src/WorldSim.Simulation/DevelopmentModel.cs) již historické tempo růstu částečně zahrnuje zvyšování výkonu na pracovníka. U zemědělských a smíšených ekonomik, pro něž chybí samostatná odvětvová korekce, sledujeme po prvním roce změnu proti stejnému měsíci předchozího roku. Z tempa započítaného do trendu odečítáme 48 % přírůstku nad 1 %, nejvýše však 2,5 procentního bodu ročně a nejvýše do výše kladného výchozího tempa. Zaměstnání dalších pracovníků se stejnou produktivitou ani samotné propouštění tento odpočet nevyvolají.

Země s technologickým indexem pod 0,60 mají větší prostor k mechanizaci. Příspěvek k ročnímu tempu před dalšími omezeními dosahuje nejvýše 0,9 procentního bodu navíc. Vyžaduje dodané vybavení nad rámec náhrady opotřebení a potřeb rostoucí populace. Výnos dále závisí na dovednostech, energii, materiálu a prostoru k růstu.

Po skončení úvodní fáze může země využít zlepšování dostupného vybavení i v situaci, kdy už dosáhla původní produktivity. U nízké produktivity posouváme měřítko pro výpočet zbývajícího prostoru k růstu o 1 % výchozí hodnoty ročně, maximálně o 20 %. Mezi 4 500 a 20 500 dolary ročního výkonu na pracovníka v cenách výchozího roku tento posun lineárně mizí. Zvýšení měřítka samo nezvyšuje výrobu. Výnos vzniká podle skutečné investice, dovedností, dostupnosti vstupů a dovozního napětí.

## Prvních pět let

Každý běh začal se 198 zeměmi. Pro rok 2004 máme párové srovnání rezerv ve 168 zemích a produktivity ve 171 zemích. V tabulkách jsou mediány absolutních procentních chyb. Čím nižší hodnota, tím blíže je simulace historické řadě.

| Semeno událostí | Rezervy před | Po | Produktivita před | Po |
|---|---:|---:|---:|---:|
| 2000 | 50,52 % | 42,81 % | 5,77 % | 4,86 % |
| 42 | 49,88 % | 43,60 % | 6,08 % | 4,99 % |
| 2026 | 48,37 % | 43,21 % | 5,45 % | 4,85 % |

U semene 2000 se rezervy přiblížily referenci v 82 zemích, vzdálily v 52 a ve 34 zůstaly beze změny. U produktivity se zlepšilo 99 a zhoršilo 72 zemí. Chyba růstu reálného HDP proti roku 2000 klesla z 5,36 na 4,24 procentního bodu. Mírně vzrostly chyby nezaměstnanosti z 1,12 na 1,13 procentního bodu a vývozu z 19,20 % na 19,58 %.

### Rozdíly mezi ekonomikami

Pro každou skupinu je uveden medián ze tří běhů za rok 2004. Malé skupiny mají odlišné pokrytí v jednotlivých ukazatelích.

| Skupina | Rezervy před | Po | Produktivita před | Po |
|---|---:|---:|---:|---:|
| Vyspělé | 34,55 % | 34,55 % | 2,12 % | 2,14 % |
| Zemědělské | 59,79 % | 57,15 % | 9,06 % | 6,75 % |
| Industrializující se | 26,47 % | 26,61 % | 2,34 % | 2,52 % |
| Ostrovní | 34,87 % | 23,38 % | 2,56 % | 2,73 % |
| Smíšené | 51,45 % | 49,80 % | 7,28 % | 5,77 % |
| Vývozci surovin | 37,17 % | 19,00 % | 3,37 % | 2,82 % |

U vývozců surovin ilustruje změnu Katar. V hlavním běhu za rok 2004 měl o 534,32 % vyšší rezervy než ve skutečnosti, po změně jsou o 11,57 % nižší. Ve Vanuatu klesla absolutní chyba rezerv z 35,77 % na 17,53 %. V Česku se zlepšila produktivita z chyby 9,17 % na 5,45 %, ale podhodnocení rezerv se prohloubilo z 25,69 % na 29,93 %. U USA zůstaly rezervy asi o 68 % vyšší než historická hodnota. Zemědělské ekonomiky mají soustavně nízké rezervy v letech 2002–2004, industrializující se ekonomiky vysoké v letech 2000–2002.

## Dlouhý běh 2000–2025

Dlouhý běh používá historický režim a semeno 2000. V letech 2001–2025 klesl medián absolutní chyby rezerv ve všech 25 letech a u produktivity v 18 letech. Jde o zpětnou kontrolu nad stejným historickým obdobím, na kterém byly koeficienty laděny. Přesnost budoucího vývoje tím není ověřena.

| Období | Rezervy před | Po | Produktivita před | Po |
|---|---:|---:|---:|---:|
| Průměr ročních mediánů 2001–2025 | 56,99 % | 53,29 % | 14,32 % | 13,63 % |
| 2010 | 63,74 % | 58,18 % | 12,50 % | 12,45 % |
| 2015 | 62,66 % | 59,35 % | 16,60 % | 15,97 % |
| 2020 | 62,51 % | 58,93 % | 23,82 % | 22,26 % |
| 2024 | 65,08 % | 61,62 % | 22,02 % | 22,04 % |
| 2025 | 63,52 % | 57,18 % | 21,35 % | 21,55 % |

U varianty bez dolarových splátek a bez posunu měřítka produktivity vyšly průměry ročních mediánů na 53,81 % a 13,62 %. Po zapojení samotných splátek vyšly na 53,37 % a 13,63 %. V roce 2025 dosáhla varianta se samotnými splátkami chyby rezerv 56,94 % a produktivity 21,80 %. Zvolená varianta se splátkami i omezeným posunem měřítka měla proti samotným splátkám o něco nižší průměr u obou ukazatelů a menší podhodnocení produktivity na konci období. Rozdíly průměrů jsou malé.

### Co zůstává nepřesné

- V roce 2025 jsou rezervy dostupné pro 128 zemí. Přesnější výsledek má 67 zemí, horší 42 a stejný 19. Medián chyby se znaménkem se zhoršil z −45,25 % na −49,32 %. Ve 34 zemích je výsledek pod čtvrtinou skutečných rezerv a v osmi přesahuje dvojnásobek. Členové měnových unií nemají v modelu samostatnou intervenci a vývoj jejich přidělených rezerv vyžaduje samostatnou kontrolu.
- Pro 93 zemí s oběma referencemi a kladným dovozem v roce 2025 vychází medián krytí dovozu 4,80 měsíce oproti historickým 4,67. Krytí je dvanáctinásobek koncových rezerv dělený ročním dovozem. Medián chyby hodnoty dovozu se znaménkem je v této skupině −21,42 %. Podobné celkové krytí tak může doprovázet značná chyba v dolarové výši rezerv jednotlivých zemí.
- U produktivity se v roce 2025 zlepšilo 83 ze 165 zemí a 82 se zhoršilo. Největší potíže jsou u vývozců surovin, kde medián absolutní chyby dosahuje 58 %. Výnosy z těžby mohou prudce měnit HDP na pracovníka i při stejné úrovni vybavení. V zemědělských ekonomikách činí chyba produktivity 28,2 % a chyba rezerv 72,7 %.

### Kontroly

Pro hlavní semeno prošlo 1 790 jednotlivých kontrol z roku 2004 a původní limity pro 49 souhrnných pozorování v krátkém a 258 v dlouhém běhu. Limity zůstaly beze změny. Novější ukazatele včetně produktivity se porovnávají samostatně. V prvních pěti letech všech tří běhů klesl celkový počet výkyvů označených skriptem `world-ensemble.py` ze 478 na 439. Skript sleduje více ukazatelů a výkyv sám o sobě nemusí být chybou.

## Opakování kontroly

V obou verzích použijte shodné vstupní soubory v repozitáři a samostatný výstupní adresář. První běh uložte do `/tmp/world-before`, druhý do `/tmp/world-after`.

```bash
dotnet build src/WorldSim.Cli -c Release
out=/tmp/world-after
python scripts/world-validation.py --years 5 --seed 2000 --out "$out/2000" --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 5 --seed 42 --out "$out/42"
python scripts/world-validation.py --years 5 --seed 2026 --out "$out/2026"
python scripts/world-validation.py --years 26 --seed 2000 --out "$out/long" --baseline docs/calibration/world-results-2025.csv
```

Porovnání skupin a meziročních změn lze zopakovat po dokončení obou sad.

```bash
python scripts/world-ensemble.py --reports /tmp/world-after/{2000,42,2026}/audit.json \
  --before /tmp/world-before/{2000,42,2026}/audit.json --out /tmp/world-compare
```

Pro roční srovnání v CSV spojte soubory `countries.csv` z obou verzí podle země, roku a ukazatele. Pro semeno 2000 použijte pouze dlouhý běh, aby se prvních pět let nezapočítalo dvakrát. Ze sloupce `error` spočtěte zvlášť medián hodnot se znaménkem a medián jejich absolutních hodnot. Při průměrování ročních mediánů vynecháváme rok 2000, který má u indexu produktivity z definice nulovou chybu.
