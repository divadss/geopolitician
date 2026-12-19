# Devizové rezervy zemědělských ekonomik a produktivita vývozců surovin

Další výsledky pro Bolívii, Zimbabwe, Kuvajt, Kazachstán a dovoz zemědělských ekonomik shrnuje [navazující kalibrace](world-fields-trade.md).

## Srovnání

Navazujeme na [základní kalibraci rezerv a produktivity](world-reserves-productivity.md) v revizi `9bdac92`. Počáteční stav World 2000, historické řady, semena událostí a limity kontrol jsou stejné. Historické hodnoty slouží ke zpětné kontrole. Simulace se při rozhodování neřídí budoucí hodnotou cílového ukazatele.

Z 198 zemí v úvodním panelu řadí [EconomicPeers](../../src/WorldSim.Core/NationalReview.cs) 56 mezi zemědělské a 15 mezi vývozce surovin. Rozdělení vychází z výchozích charakteristik. Zemědělská skupina má alespoň 35 % zaměstnaných v zemědělství po vyčlenění ekonomik se samostatnou kalibrací. Skupina vývozců zahrnuje země s [modelem těžby](../../src/WorldSim.Core/ExporterProfile.cs).

- Rezervy na konci roku porovnáváme v běžných USD bez zlata s [WDI FI.RES.XGLD.CD](https://data.worldbank.org/indicator/FI.RES.XGLD.CD). Zahraniční aktiva státních fondů se do nich nezapočítává.
- Produktivitu měříme reálným HDP na zaměstnanou osobu v poměru k roku 2000 podle [WDI SL.GDP.PCAP.EM.KD](https://data.worldbank.org/indicator/SL.GDP.PCAP.EM.KD). K dispozici je 14 zemí, ve Venezuele chybí srovnatelná řada. Neporovnáváme dolarové úrovně produktivity mezi státy.
- [Výsledky po jednotlivých letech](world-agrarian-exporters-comparison.csv) obsahují velikost společného vzorku, medián absolutní chyby, medián chyby se znaménkem, 90. percentil absolutní chyby a počty zemí se zlepšením a zhoršením. Hodnoty jsou v procentech. Záporná chyba značí podhodnocení. Za změnu počítáme rozdíl absolutních chyb nad 10⁻⁸ procentního bodu. Průměr dává stejnou váhu každému roku 2001–2025. Rok 2000 je základem indexu produktivity.

## Co se změnilo

### Společné měny a dovoz mezi sklizněmi

Členové obou měnových oblastí CFA měli od otevření po celou dobu stejný národní zůstatek. Například u Kamerunu zůstal na 4,4 milionu USD. [Měnové oblasti XAF a XOF](../../data/catalogs/world-2000-profile.json) nyní každá po uzavření účtů členských zemí provedou [společné vypořádání](../../src/WorldSim.Simulation/EconomicFinance.cs).

- Cílem jsou tři měsíce běžných dovozů celé oblasti. Po uzavření prvního roku se používá průměr předchozího úplného roku. Společný nákup pokrývá nejvýše 1/36 mezery za měsíc, 5 % příjmů a dostupný tok z obchodu, transferů a přímých investic včetně konverze nejvýše 3,5 % příjmů.
- Při schodku se prodává nejvýše 1/24 zásoby nad dvěma měsíci dovozu. Nákup se rozepisuje podle dovozní potřeby členů, prodej podle podílu na existujících rezervách. Částka se zapíše jednou do změny rezerv, intervence a odpovídajícího portfoliového toku. Kurz a pravidla pro ostatní měnové oblasti se nemění.
- Zemědělské ekonomiky s vlastní měnovou politikou chrání část likvidity při poklesu pod dvouměsíční krytí dovozu. Centrální banka při plovoucím kurzu může v běžném období omezit prodeje až o 85 %. Při akutním tlaku na měnu toto omezení odpadá. Cílová rezerva může s finanční integrací vzrůst až o dva měsíce dovozu. Expozici měříme 1,5násobkem [podílu zemědělských pracovníků](uganda-2000.md) se stropem 1. Dodatečný cíl je nulový při vývozu do poloviny hodnoty dovozu a lineárně roste až do vyrovnaného obchodu. Přednost mají údaje za poslední uzavřený rok.
- Při krytí pod čtyřmi měsíci může finanční integrace rozšířit obchodní úvěr na období mezi sklizněmi. Dodatečný prostor lineárně roste do dvou měsíců krytí a pod touto hranicí už dále neroste. Maximální základ úvěru se může zvýšit z 25 % na 50 % dovozu a z 50 % na 75 % devizových příjmů. Platí nižší z obou limitů a strop ve výši schodku. Skutečné čerpání dále snižuje slabá důvěra či omezený přístup k financování. Úvěr se projeví ve finančním účtu.
- První pokus připouštěl dodatečné zajištění úvěru už na začátku simulace. V Guineji tím chyba rezerv roku 2004 překročila původní toleranci. Tuto variantu jsme vyřadili.

### Vývozci surovin

[Objem vytěžené ropy a plynu](katar-2000.md) se v regionální výrobě promítal do HDP už dříve. Po úvodních pěti letech nově rozlišujeme vliv dodavatelů a nábor pracovníků v [modelu produktivity](../../src/WorldSim.Simulation/DevelopmentModel.cs).

- Obecný růstový příspěvek 1,05 procentního bodu za rok se krátí podle váhy těžby. U vyspělých ekonomik zůstává samostatný výpočet výnosu investic. Vlastní růst těžby se nadále odvíjí od fyzických dodávek ropy a plynu.
- V ekonomikách s nízkým výchozím výkonem na pracovníka mohou domácí dodavatelé zvýšit produktivitu, pokud skutečně získají vybavení, dovednosti, energii a materiál. Příspěvek je omezen váhou činností mimo těžbu a klesá s přibližováním k trojnásobku původního výkonu na pracovníka. Před těmito omezeními je horní hranicí 7,5 procentního bodu ročně. Prostor k modernizaci klesá lineárně od 3 000 do 6 500 USD výchozího ročního výkonu na pracovníka. Podíl instalovaných investic do 10 % nepřináší dodatečný výnos a od 22 % dál nezvyšuje tento příspěvek.
- V zemích s velkým podílem zahraničních smluvních pracovníků se růst počtu pracovních míst v obslužných odvětvích nepromítá stejnou měrou do výkonu těžebních zařízení. Srovnáváme zaměstnanost za stejný měsíc předchozího roku a zohledňujeme nejvýše 5% přírůstek. Samotné propouštění nevytváří produktivní zisk.
- U zemí s více než 30 % [smluvních pracovníků](pracovni-mobilita.md) v zahraniční komunitě se po skončení historické řady [poptávka po náboru](../../src/WorldSim.Simulation/MigrationMarket.cs) odvíjí také od zaměstnanosti, volných míst, elektřiny a finančního napětí. Záporná bilance se zachovává. Skutečné příchody pořád vyžadují vhodné bydlení, průchodné hranice, volná místa v přijímacích kvótách a vystěhovalce z jiné země.

Číselné váhy, stropy a délky přizpůsobení jsou kalibrační předpoklady. Zvláště společné rezervy CFA zde představují zjednodušené rozdělení nároků na společnou zásobu. Historické národní údaje mohou záviset na jiném rozdělení a účetním vykázání.

## Výsledky

Průměry ročních mediánů absolutní procentní chyby. Poslední sloupec uvádí počet let s nižší chybou z celkových 25.

| Semeno | Ukazatel | Před | Po | Lepších let |
|---:|---|---:|---:|---:|
| 2000 | Rezervy zemědělských ekonomik | 61,44 % | 54,32 % | 25 |
| 2000 | Produktivita vývozců surovin | 27,88 % | 22,53 % | 24 |
| 42 | Rezervy zemědělských ekonomik | 62,46 % | 55,31 % | 24 |
| 42 | Produktivita vývozců surovin | 28,27 % | 21,86 % | 22 |

Vybrané roky ukazují, jak se mění počet dostupných historických řad. U produktivity vývozců zůstává ve všech letech 14 zemí.

| Semeno | Rok | Zemí s rezervami | Rezervy před | Po | Produktivita před | Po |
|---:|---:|---:|---:|---:|---:|---:|
| 2000 | 2004 | 43 | 57,15 % | 50,89 % | 2,92 % | 2,88 % |
| 2000 | 2010 | 45 | 71,72 % | 68,93 % | 17,07 % | 13,52 % |
| 2000 | 2015 | 45 | 61,53 % | 54,94 % | 31,56 % | 26,08 % |
| 2000 | 2020 | 42 | 63,76 % | 50,48 % | 46,34 % | 38,73 % |
| 2000 | 2024 | 36 | 71,52 % | 59,26 % | 54,55 % | 41,46 % |
| 2000 | 2025 | 20 | 72,65 % | 68,68 % | 58,03 % | 43,05 % |
| 42 | 2004 | 43 | 57,15 % | 51,24 % | 2,82 % | 2,84 % |
| 42 | 2024 | 36 | 70,85 % | 57,64 % | 53,10 % | 46,89 % |
| 42 | 2025 | 20 | 71,84 % | 68,11 % | 57,10 % | 44,23 % |
| 2026 | 2004 | 43 | 58,91 % | 50,67 % | 2,69 % | 2,66 % |

## Vyhodnocení a omezení

V hlavním běhu se v roce 2024 zlepšilo 29 z 36 zemědělských ekonomik a v roce 2025 celkem 16 z 20. V roce 2025 se v hlavním běhu přiblížilo referenci všech 14 vývozců s dostupnou produktivitou. Při semenu 42 se zlepšilo 17 z 20 zemědělských ekonomik a 10 ze 14 vývozců. Semena mění průběh událostí. Dva běhy nad stejným historickým obdobím nevypovídají o přesnosti předpovědi budoucích let.

- Kamerun má v roce 2024 přiděleno 1 121 milionů USD rezerv oproti původním 4,4 milionu a referenci 5 062 milionů. U Republiky Kongo kleslo podhodnocení z 95 % na 11 %. V Ugandě se nadhodnocení zvýšilo z 22 % na 25 %.
- U vývozců surovin klesla v roce 2025 absolutní chyba produktivity v Ománu z 68 % na 16 %, v Kataru z 20 % na 4 % a v Kuvajtu ze 174 % na 97 %. Stále výrazně zaostává Kazachstán, kde je modelová produktivita o 58 % nižší. Chyba počtu obyvatel vývozců se při hlavním semenu v roce 2025 snížila z 18,78 % na 11,64 %.
- U varianty se sezónní rezervou bez ohledu na vývoz vyšel průměr ročních mediánů chyby rezerv 54,28 % a 54,01 %. Dodatečná vazba na vývoz mírně zhoršila tyto hodnoty, ale snížila průměr ročních 90. percentilů z 159,07 % na 148,47 % a ze 163,74 % na 154,62 %. Proto ji ponecháváme. Oproti výchozím 125,49 % a 128,90 % zůstaly tyto krajní chyby vyšší. V Bolívii se skutečné rezervy bez zlata do roku 2024 propadly na pouhých 87 milionů USD. V simulaci tento propad nenastal. V Zimbabwe v roce 2024 nadhodnocení vzrostlo přibližně z 1 906 % na 2 277 %.
- V hlavním běhu vzrostl průměr ročních mediánů chyby dovozu zemědělských ekonomik z 32,60 % na 34,63 %. U všech zemí dohromady se za celé období zlepšil průměr ročních mediánů chyby rezerv z 53,29 % na 52,50 % a produktivity z 13,63 % na 13,26 %. V samotném roce 2025 celosvětová chyba rezerv naopak vzrostla z 57,18 % na 58,13 %.

Kontrola účtů a původní tolerance pro jednotlivé země i celý svět prošly bez posouvání limitů. Další kontrolu vyžaduje financování dlouhodobých schodků, hyperinflace a vyčerpání deviz při poklesu vývozních příjmů.

## Opakování kontroly

Zopakujte pro původní revizi `9bdac92` a pro upravený model s jiným cílovým adresářem. Použijte řady dodané s repozitářem. Ve druhém běhu změňte hodnotu proměnné `out` na `/tmp/agrarian-after`.

```bash
dotnet build src/WorldSim.Cli -c Release
out=/tmp/agrarian-before
python scripts/world-validation.py --years 26 --seed 2000 --out "$out/2000" --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --years 26 --seed 42 --out "$out/42"
python scripts/world-validation.py --years 5 --seed 2026 --out "$out/2026"
python scripts/world-validation.py --years 5 --seed 2000 --out "$out/short" --baseline docs/calibration/world-baseline-2004.csv
```

Dlouhé běhy lze zkontrolovat společně.

```bash
python scripts/world-ensemble.py --reports /tmp/agrarian-after/{2000,42}/audit.json \
  --before /tmp/agrarian-before/{2000,42}/audit.json --out /tmp/agrarian-compare
```

Pro každý ze tří scénářů spárujte ve výstupech `countries.csv` záznamy se stejnou zemí, rokem, ukazatelem a referencí. Členství ve skupině udává položka `peers` v ročním záznamu země v `audit.json`. Vynechte chybějící reference na obou stranách. Pro 90. percentil použijte `statistics.quantiles` s parametry `n=10` a `method="inclusive"`. Pro hlavní semeno jsou v CSV výsledky 2000–2004 zahrnuty jen jednou. Krátký běh slouží ke kontrole shody s prvními pěti roky dlouhého běhu.
