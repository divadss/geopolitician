[Výsledky po opravách a nové srovnání všech zemí](opravy-auditu.md) navazují na níže uvedený původní stav.

# World 2000 – kontrola všech 198 zemí a území

[Aktuální kalibrace a srovnání po zemích](celkova-kalibrace.md) zahrnují kontrolu na 5, 10 a 25 let.

Pětiletý běh od 1. ledna 2000 do 1. ledna 2005 uzavře 60 měsíců. První rok slouží jako základ. Růst proto vyjadřuje změnu mezi roky 2000 a 2004. Z každého běhu vezmeme poměr průměrných ročních objemů reálné produkce a poměr středních stavů populace. Střední stav aproximujeme průměrem dvou sousedních lednových stavů.

Každá země má stejnou váhu. Nejprve zprůměrujeme její výsledky z obou běhů. Od simulovaného růstu odečteme historický růst v procentních bodech. Průměrná absolutní chyba (MAE) je průměrem absolutních hodnot těchto rozdílů.

## Původní výsledky 13. prosince 2026

Výchozí stav odpovídá revizi `d36e044`. Běhy 2024 a 2027 používají stejná semena jako původní audit. K samostatné kontrole slouží semeno 2031. Hodnoty ve sloupcích s počty zemí používají stejné meze před úpravou i po ní.

| Ukazatel za rok 2004 | Původní dvojice | Upravená dvojice | Kontrolní před | Kontrolní po |
| --- | ---: | ---: | ---: | ---: |
| MAE růstu populace v p. b. | 1,212 | 0,438 | 1,212 | 0,438 |
| Odchylka populace přes 2 p. b. ze 193 | 29 | 10 | 29 | 10 |
| MAE růstu reálného HDP v p. b. | 13,147 | 11,122 | 13,078 | 11,247 |
| Odchylka HDP přes 15 p. b. ze 188 | 56 | 42 | 54 | 46 |
| Průměrný výpadek potravin přes 5 % | 51 | 24 | 51 | 22 |
| Dluh nad 100 % HDP | 24 | 24 | 25 | 23 |
| Inflace nad 15 % | 7 | 7 | 7 | 7 |
| Nedoplatky alespoň v jednom běhu | 35 | 16 | 31 | 18 |

Model lépe zachycuje přistěhovalectví do Perského zálivu. U Bahrajnu klesla absolutní odchylka růstu populace z 21,1 na 1,8 bodu. Větší poptávku však v některých přijímajících zemích nepokryje zásobování. V Bahrajnu se výpadek dostal z nuly na 10,3 %. Historické expanze Rovníkové Guineje a Čadu stále výrazně převyšují výsledky hry. Vysoký dluh, nedoplatky i nedostatek potravin jsou ukazatele pro další analýzu, jejich nulový výskyt není cílem ladění.

### Dlouhý běh

Semeno 2024 prošlo původními kontrolami hospodářství i demografie za 25 let. V roce 2024 se odchylka světového indexu HDP zmenšila z −5,47 % na −2,68 %, odchylka světové populace z −0,34 % na +0,12 % a průmyslových dodávek z −12,65 % na −7,69 %. U pěti dříve sledovaných zemí (Česko, Etiopie, Fidži, Čína a USA) se naopak průměrná absolutní relativní chyba indexu HDP přes všech 25 let zvýšila ze 7,36 % na 7,95 %. Největší zhoršení má Etiopie (18,44 % na 21,09 %).

Pro jednotlivé země dělíme simulovaný index roku 2024 historickým indexem při základně roku 2000 a odečteme jedničku. Medián absolutní relativní chyby populace činí 6,91 % u 191 zemí, u HDP 26,69 % u 181 zemí. Z tohoto srovnání vynecháváme Kanadu a Papuu-Novou Guineu kvůli osamostatnění Québecu a Bougainville v tomto běhu. Simulace se může od historie odchýlit i vývojem krizí, vlád a obchodu.

## Co se změnilo

- **Poptávka.** K mediánu růstu z let 1996–1999 přibyl údaj za rok 2000 u 187 zemí. Model odlišuje oživení po propadu od pokračující expanze. Zohledňuje počáteční inflaci při kladném růstu, domácí spotřebu, velikost populace, zadlužení a již započtené investice. Vliv mimořádného růstu nad 9 % před začátkem hry se postupně tlumí. Změnu tempa omezujeme na −8 až +12 procentních bodů v samostatném růstovém faktoru. Pro uplynulých t let se faktor umocňuje na t × (1 − t/10), kde t nepřekročí 5. Příspěvek k tempu tak vyprchá, dosažená úroveň zůstane. Na skutečnou produkci dál působí poptávka, financování a dostupné kapacity.
- **Ceny.** Kurz už zohledňuje inflační rozdíl. Náklady dovozu v cenách průmyslu a služeb proto kombinují geometrickým průměrem místní cenovou hladinu a dolarový koš po přepočtu kurzem. Dolarový koš předpokládá růst cen 2 % ročně po 30 let.
- **Migrace.** Po zúčtování běžných tras se při nedostatku míst poměrně rozdělí zbývající kapacita mezi zájemce. Obdobně se postupuje při nedostatku odcházejících. Teprve potom se vybírají blízké cíle. Přijetí nadále vyžaduje volné místo i povolení. V letech s pozorovaným kladným saldem stěhování zvyšuje populační tlak nad 1 % ročně podíl výstavby bytů. Horní mez dodatečné výstavby je 9 % ročně. Vliv klesá s neobsazeností, nedostatkem investic a výší sazeb.
- **Potraviny.** Běžný vývoz chrání 72 % předpokládané domácí spotřeby do další sklizně. Nákup do zásoby stále vyžaduje plné krytí u vývozce. Při zásobě pod jeden měsíc a nedostatečné místní produkci se může pěstování zvýšit až o dalších 7 % předchozího rozsahu. Platí celkový strop 150 % výchozího rozsahu.
- **Finance.** Základ plánovaných výdajů, úvěrového limitu i vykazovaného dluhu používá posledních 12 uzavřených měsíců. Při startu se chybějící měsíce doplní výchozím měsíčním produktem. Na staré nedoplatky lze po zohlednění hotovosti využít až polovinu zbývajícího tržního limitu. Tím vzniká úročený dluh. Účelové financování a podmíněná pomoc zůstávají oddělené.

Váhy, prahy, rychlosti reakce a stropy jsou herní odhady. Historické kalendáře porodnosti, úmrtnosti, migrace a inflace se překrývají s hodnoceným obdobím. Kontrolní semeno mění náhodné události při stejných historických vstupech. Výsledky nelze vydávat za nezávislou předpověď.

## Data

[Tabulka srovnávacích údajů](global-observations.csv) pochází z World Development Indicators, vydání z 11. listopadu 2026. Používáme [populaci](https://api.worldbank.org/v2/country/all/indicator/SP.POP.TOTL?date=2000:2024&format=json&per_page=8000) pro roky 2000, 2004 a 2024 a [reálný růst HDP](https://api.worldbank.org/v2/country/all/indicator/NY.GDP.MKTP.KD.ZG?date=2000:2024&format=json&per_page=8000) v procentech za roky 2001 až 2024. Roční růsty až do zvoleného roku se skládají násobením. Do [výchozího katalogu](../../data/catalogs/opening-calibration-2000.json) se skriptem `node scripts/opening-cycle.mjs growth.json` z [kratšího výpisu HDP](https://api.worldbank.org/v2/country/all/indicator/NY.GDP.MKTP.KD.ZG?date=2000:2004&format=json&per_page=2000) přebírá jen rok 2000. Zdrojová data mohou být později revidována.

PSX odpovídá PSE a KOS odpovídá XKX. U SRB počítáme populaci Srbska a Černé Hory, u SDN populaci obou dnešních Súdánů. U obou vynecháváme srovnání HDP. Další územní rozdíly včetně Hongkongu a Macaa u Číny a Portorika u USA nejsou vyrovnány. Chybějící údaje mají prázdné pole a do příslušného průměru nevstupují. Simulace a kontroly bilancí pokrývají i tyto země.

## Opakování kontroly

```bash
dotnet build src/WorldSim.Cli -c Release
for seed in 2024 2027 2031
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit-all data/scenarios/00-world.json 1827 "$seed" > "audit-$seed.json"
done
python3 scripts/global-calibration.py audit-2024.json audit-2027.json --csv countries.csv
python3 scripts/global-calibration.py audit-2031.json
```

Režim `audit` zachovává původní výběr pěti zemí. Režim `audit-all` rozšíří roční snímky o všechny počáteční země. Ve výsledném CSV jsou růsty a podíly vyjádřeny zlomkem, odchylky se zakončením `_pp` v procentních bodech a `arrears` je podíl běhů s nedoplatkem nad 0,000001 milionu místní měny. Četnost nedoplatků počítá zemi, pokud se objevily alespoň v jednom běhu na konci vybraného roku.

Pro zopakování dlouhého běhu se stejnou verzí dat použijte následující příkazy. Při jiném semenu nejprve ověřte změny hranic v poli `society.independent`. Volba `--exclude` vynechává jen historické srovnání růstu.

```bash
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit-all data/scenarios/00-world.json 9132 2024 > 2024.json
python3 scripts/global-calibration.py 2024.json --year 2024 --csv countries-2024.csv --exclude CAN PNG
python3 scripts/world-calibration.py --reports . --first 2024 --count 1
```

## Oddělené běhy demografie a veřejných služeb

Přepínač `--calibration` se týká ročních řad v `CountryDefinition.Historical`. Všechna nastavení zachovávají počáteční rok. Ostatní zdroje, pravidla a scénářové kalendáře se nemění. Pro stejné semeno lze porovnat čtyři varianty.

```bash
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
for mode in historical free no-migration no-vitals
do
  dotnet "$cli" audit-all data/scenarios/00-world.json 1827 2000 --calibration "$mode" > "audit-$mode.json"
done
```

| Varianta | Roční pozorování po roce 2000 |
| --- | --- |
| `historical` (výchozí) | Použije všechny dostupné řádky. |
| `free` | Vynechá všechny další řádky včetně inflace. |
| `no-migration` | Vynechá jen migrační salda. Samotné stěhování pokračuje. |
| `no-vitals` | Vynechá jen porodnost a běžnou úmrtnost. |

Porodnost a úmrtnost přecházejí na modelové faktory postupně během tří let po posledním pozorování daného ukazatele. Při chybějícím údaji migrace používá model pouze starší pozorování. Jedno nebo dvě salda zprůměruje a omezí na rozmezí −2 až +4 % výchozí populace. V prvních pěti letech klesá odhad o 6 % ročně, potom o 20 % ročně. Při třech a více dostupných letech se po tři roky použije průměr posledních tří hodnot. V dalších letech se odhad snižuje o 4 % ročně. Jde o odhad zájmu o přestěhování. Země navrhují cíle současně podle vzdálenosti a velikosti diaspor. Při převisu zájmu se volná místa rozdělí poměrně. Odhadované trasy popisují herní pohyb mezi zeměmi. Historické saldo samo neurčuje dvojice zemí.

Požadavky na zápis do škol vycházejí z velikosti přijímaného ročníku. Pro ročníky před začátkem hry se použije výchozí poptávka upravená o přesuny obyvatel. Od šestého roku se navíc projeví změny porodnosti příslušného ročníku. U škol i zdravotnictví činí modelový odhad fixního provozu 20 % reálného výchozího rozpočtu. Dostupná místa omezují také budovy a personál. Kapacitu policie a soudů ovlivňují reálné výdaje na obyvatele. Všechny uvedené koeficienty jsou herní odhady.
